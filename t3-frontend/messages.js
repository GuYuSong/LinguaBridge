// The messages of T3's chats: which prompt an answer belongs to, and what each one looks like translated.
// T3's own data is never changed. Its history, reply context and tool calls keep what was really sent and received.
import { notice } from './dialog.js'
import { api, getEpoch, getStatus, invalidate, isActive, isTurnedOff, refresh, subscribe, updateStatus } from './state.js'

const prompts = new Map() // message key -> the prompt as the service returned it
const wordings = new Map() // message key -> what was sent and what the user wrote, for prompts this window has not sent. null: not known
const runs = new Map()    // run key -> its prompts in order, each with its message ID and the text that was sent
const replies = new Map() // thread -> message keys of its answers, in order
const views = new Map()   // message key -> the state of one answer, of one request with questions of the AI, or of one suggestion
const onScreen = new Map() // message key -> originals of the answers T3 is showing right now
const DAY = 86_400_000
const ANSWER = 'async-answer:' // T3 lists the answer to questions of the AI as a message with this and the ID of the request

const keyOf = (thread, id) => JSON.stringify([thread, id])
const runKey = item => keyOf(item?.threadId, item?.runId)
export const messageKey = (item, message) => keyOf(item?.threadId, message.id)

// Adds an entry as the newest one. A full map drops its oldest entry that nothing on screen depends on.
function remember(map, key, value, limit = 512) {
  map.delete(key)
  map.set(key, value)
  if (map.size > limit)
    for (const [oldest, entry] of map)
      if (!entry.listeners?.size && !entry.isBusy) {
        map.delete(oldest)
        break
      }
  return value
}

// ---- prompts

let firstStatus
/** Asks for the status when T3 has started. The first prompt waits for the answer. */
export function start() {
  firstStatus = refresh()
  firstStatus.catch(() => {})
}

/**
 * Translates a prompt that T3 is about to send and returns the changed copy. With edit, it is a prompt that
 * already waits in T3's queue. An error keeps the prompt from being sent, and T3 keeps the draft.
 */
export async function send(input, signal, edit = false) {
  if (isTurnedOff()) return input
  const message = edit ? input : input.message
  const thread = input.threadId
  const id = edit ? input.edit?.messageId || input.runId : message?.messageId
  if (!thread || !id || typeof message?.text !== 'string' || !isWrittenByUser(input, message)) return input
  const started = getEpoch()
  const isOutdated = () => isTurnedOff() || started !== getEpoch()
  let answer
  try {
    if (getStatus() === undefined) await (firstStatus || refresh())
    if (isOutdated()) return input
    answer = await api({ op: 'send', thread, id, text: message.text, suggestion: suggestionBehind(thread, message.text) }, signal)
  } catch (error) {
    if (isTurnedOff()) return input
    if (!signal?.aborted) notice('消息未发送 · ' + error.message)
    throw error
  }
  signal?.throwIfAborted()
  if (isOutdated()) return input
  if (!answer?.enabled) {
    if (answer?.enabled === false) updateStatus({ ...getStatus(), mode: 'off' }) // turned off in Orca or the menu
    return input
  }
  if (typeof answer.text !== 'string' || message.text.trim() && !answer.text.trim()) throw new Error('翻译结果为空，消息未发送。')
  remember(prompts, keyOf(thread, id), { ...answer, id })
  if (edit && input.runId) remember(runs, runKey(input), [{ id, text: answer.text }])
  if (answer.text === message.text) return input
  return edit ? { ...input, text: answer.text } : { ...input, message: { ...message, text: answer.text } }
}

/** Stands in for a message ID. T3 suggests one next prompt in a chat at a time, and it follows the user's language. */
export const suggestionId = () => 'suggestion:' + getStatus()?.myLanguage

/**
 * What the AI has written, if this text is the translation of its suggestion. It then gets that instead of another
 * translation. A suggestion that the translation has not changed is in the user's language already, like any prompt.
 */
function suggestionBehind(thread, text) {
  const { original, display } = views.get(keyOf(thread, suggestionId()))?.data || {}
  return display !== original && display?.trim() === text.trim() ? original : undefined
}

// Scheduled tasks, other agents, plans and structured requests also pass through the function that sends a prompt.
function isWrittenByUser(input, message) {
  return !message.idleCompaction && !message.senderThreadId && !message.scheduledTaskId && !input.outputSchema
    && !input.guestMessageId && !input.notification && !input.sourceProposedPlan
    && (!input.creationSource || ['web', 'desktop', 'user'].includes(input.creationSource))
}

/** Learns from T3's complete list of messages which prompts and answers belong together. T3 itself only draws a part of it. */
export function link(items) {
  if (!Array.isArray(items)) return
  const promptsOfRun = new Map(), repliesOfThread = new Map()
  const listIn = (map, key) => map.get(key) || map.set(key, []).get(key)
  for (const { item } of items.filter(row => row?.item?.threadId)) {
    if (item.type === 'assistant_message') listIn(repliesOfThread, item.threadId).push(keyOf(item.threadId, item.messageId || item.id))
    if (item.type !== 'user_message' || !item.messageId || !item.runId || item.senderThreadId || item.scheduledTaskId
      || item.status === 'cancelled') continue
    if (item.messageId.startsWith(ANSWER)) {
      // Only what the user has typed was a prompt. The options are the AI's own words.
      const typed = views.get(keyOf(item.threadId, item.messageId.slice(ANSWER.length)))?.typed
      if (typed) listIn(promptsOfRun, runKey(item)).push(...typed)
      continue
    }
    // T3 can give an edited prompt a new message ID. Its translation is stored under the run.
    const previous = runs.get(runKey(item))?.at(-1)?.id
    const edited = previous && prompts.get(keyOf(item.threadId, previous))
    const isSame = edited && edited.text === item.text && edited.id === item.runId
    const id = isSame ? previous : item.messageId
    const asked = listIn(promptsOfRun, runKey(item))
    if (!asked.some(prompt => prompt.id === id)) asked.push({ id, text: item.text })
  }
  for (const [key, asked] of promptsOfRun) remember(runs, key, asked)
  for (const [thread, keys] of repliesOfThread) remember(replies, thread, keys, 32)
}

/**
 * What is known about an answer without asking the service. Old answers only appear as they were saved. One that has
 * arrived within a day can still be translated, even if this window or the service has not seen its prompt.
 */
export function describe(item, message) {
  const asked = runs.get(runKey(item)) || [], isNew = isRecent(message)
  return {
    asked, isNew,
    prompt: prompts.get(keyOf(item?.threadId, asked.at(-1)?.id)) || (isNew && !asked.length ? withoutPrompt() : undefined),
    isProgress: item?.phase === 'commentary' || item?.delivery === 'async',
    sent: asked.map(({ id }) => prompts.get(keyOf(item?.threadId, id))?.text).filter(Boolean).join('\n\n')
  }
}

export const isRecent = ({ createdAt }) => Date.now() - Date.parse(createdAt) < DAY

/** The AI also goes on by itself, for example when a command in the background has ended. Then the current settings count. */
function withoutPrompt() {
  const { progress, originals: show } = getStatus() || {}
  return { enabled: true, progress, show }
}

// ---- the user's own words. T3 stores a prompt as it was sent.

/** Whether the user has written this message. Scheduled tasks and other agents write some as well. */
export const isQuestion = item => item?.type === 'user_message' && !!item.threadId && !item.senderThreadId && !item.scheduledTaskId

function wordingOf(item, message) {
  const key = messageKey(item, message)
  // A prompt that was edited in the queue can be stored under its run.
  return [prompts.get(key), prompts.get(runKey(item)), wordings.get(key)].find(known => known?.text === message.text)
}

/** The message as the user wrote it, if this window knows that. Its sentText is then what the AI has received. */
export function asWritten(item, message) {
  const written = isActive() ? wordingOf(item, message)?.display ?? message.text : message.text
  return written === message.text ? message : { ...message, text: written, sentText: message.text }
}

/** What the user wrote in a question, or null if nobody knows any more, and what the AI has received. */
export function questionOf(item, message) {
  const sent = message.sentText ?? message.text
  return { question: wordingOf(item, { ...message, text: sent })?.display ?? null, sent }
}

/** Whether only the service can know what the user wrote. */
export const isUnread = ({ item, message }) => isActive() && isQuestion(item) && !!message.id && !!message.text && !wordingOf(item, message)

/** Asks the service for it. A message without an answer stays unread. */
export async function loadWordings(entries) {
  const started = getEpoch()
  await Promise.allSettled(entries.map(async ({ item, message: { id, text } }) => {
    const { display, enabled } = await api({ op: 'user', thread: item.threadId, id, text })
    if (enabled !== false && started === getEpoch()) wordings.set(keyOf(item.threadId, id), { text, display })
  }))
}

const tried = new Set() // IDs of the messages that ↑ in the composer has asked for

/**
 * ↑ in the composer goes back through all messages of a chat, also those that were never on screen. Returns a function
 * that loads them, or null when ↑ can start. Every message is only tried once, so that ↑ never waits in vain again.
 */
export function unreadHistory(rows) {
  const unread = rows.filter(row => row.message && !tried.has(row.message.id))
    .map(({ message, projectedItem }) => ({ item: projectedItem?.item, message })).filter(isUnread)
  if (!unread.length) return null
  return () => {
    for (const { message } of unread) tried.add(message.id)
    return loadWordings(unread)
  }
}

// ---- answers

export function viewOf(item, message) {
  const key = messageKey(item, message)
  return views.get(key) || remember(views, key, { listeners: new Set(), data: null, isBusy: false, next: null }, 256)
}

function publish(view, data) {
  view.data = data
  for (const notify of view.listeners) notify()
}

/** Asks for the translation of an answer. */
export function translateReply(view, { thread, id, run, asked, isNew, text, final, progress }) {
  const request = { op: 'reply', thread, id, prompts: asked.map(prompt => prompt.id), text, final, progress }
  if (isNew) Object.assign(request, { recent: true, run, question: final ? asked.at(-1)?.text : undefined })
  return translate(view, request)
}

/** Asks for a translation. While one request is running, only the latest text waits. */
export async function translate(view, next) {
  view.next = next
  if (view.isBusy) return
  view.isBusy = true
  try {
    while (view.next && !isTurnedOff()) {
      const request = view.next, { text, final } = request
      view.next = null
      const started = getEpoch()
      const controller = view.controller = new AbortController()
      let data = { original: text, source: text, final }
      try { data = { ...await api(request, controller.signal), ...data } }
      catch (error) { data = { ...data, display: text, show: true, warning: error.message } }
      if (isTurnedOff() || started !== getEpoch() || controller.signal.aborted) continue
      const isStillUseful = !view.next || !final && !view.next.final && view.next.text.startsWith(text)
      if (isStillUseful) publish(view, data)
    }
  } finally { view.isBusy = false }
}

// Turning translation off also ends what is still running.
subscribe(() => {
  if (!isTurnedOff()) return
  for (const view of views.values()) stop(view)
  onScreen.clear()
})

function stop(view) {
  view.next = null
  view.controller?.abort()
}

/** Forgets the translations of all answers after the cache was cleared. What the user wrote stays. */
export function forgetAll() {
  invalidate()
  onScreen.clear()
  for (const view of views.values()) {
    stop(view)
    publish(view, null)
  }
}

// ---- originals, for the panel

export function showOriginal(key, original) {
  onScreen.set(key, original)
  return () => { if (onScreen.get(key) === original) onScreen.delete(key) }
}

/** The original of the latest answer in a chat that is on screen. */
export function latestOriginal(thread) {
  const key = replies.get(thread)?.findLast(key => onScreen.has(key))
  // An answer can be on screen before T3 has listed it.
  return onScreen.get(key) || [...onScreen.values()].findLast(original => original.thread === thread) || null
}
