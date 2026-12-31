// The part that T3's own interface calls. The program inserts these calls into a copy of T3's files, see
// FrontendPatches.cs. T3 passes its React, components and icons along, so nothing here is loaded a second time.
import { api, getEpoch, getStatus, isActive, isTurnedOff, refreshUnlessPaused, subscribe } from './state.js'
import { setWake } from './service.js'
import { parseLegacy } from './legacy.js'
import { asWritten, describe, isQuestion, isRecent, isUnread, latestOriginal, loadWordings, messageKey, questionOf, showOriginal, start, suggestionId, translate, translateReply, viewOf } from './messages.js'
import { readable, shownEntry, textOf, translated, typedAnswers } from './inquiries.js'
import { setProviders } from './providers.js'
import { openPanel } from './panel.js'

export { asWritten, link, send, unreadHistory } from './messages.js'
export { answer } from './inquiries.js'

const TRANSLATING = '正在翻译…'
const RETRY_AFTER = 15_000

/**
 * "cage" or "claude" for the two providers that get a logo instead of initials, otherwise null.
 * T3's icon only knows the driver and the display name. Other instances of the same driver keep T3's own look.
 */
export function providerLogo({ driverKind, displayName }) {
  const name = displayName?.trim().toLowerCase()
  return driverKind === 'claudeAgent' && (name === 'cage' || name === 'claude') ? name : null
}

const useStatus = React => React.useSyncExternalStore(subscribe, getStatus)

function useView(React, item, message) {
  const view = viewOf(item, message)
  const listen = React.useCallback(listener => {
    view.listeners.add(listener)
    return () => view.listeners.delete(listener)
  }, [view])
  return [view, React.useSyncExternalStore(listen, () => view.data)]
}

/** Loads what the user wrote in these messages, if this window does not know it yet, and then draws them again. */
function useWordings(React, entries) {
  useStatus(React)
  const [, redraw] = React.useReducer(count => count + 1, 0)
  const unread = entries.filter(isUnread)
  React.useEffect(() => {
    if (!unread.length) return
    let isMounted = true
    loadWordings(unread).then(() => { if (isMounted) redraw() })
    return () => { isMounted = false }
  }, [unread.map(({ item, message }) => messageKey(item, message)).join(), getEpoch()])
}

/** The row of a user message, with the text the user wrote instead of what was sent. */
export function useUser(React, row) {
  const { message } = row
  const item = row.projectedItem?.item
  useWordings(React, [{ item, message }])
  const written = asWritten(item, message)
  return React.useMemo(() => written === message ? row : { ...row, message: written }, [row, written.text])
}

/** The messages that wait in T3's queue, as the user wrote them. T3 also puts this text into the composer to edit it. */
export function useQueue(React, threadId, waiting) {
  const entries = waiting.map(({ run, messageId, text }) => ({ item: { type: 'user_message', threadId, runId: run.id }, message: { id: messageId, text } }))
  useWordings(React, entries)
  return waiting.map((entry, position) => ({ ...entry, text: asWritten(entries[position].item, entries[position].message).text }))
}

/** The text of an answer to show. While T3 is still receiving it, this grows with every finished piece. */
export function useReply(React, row, text) {
  const { message } = row
  const item = row.projectedItem?.item
  const [view, data] = useView(React, item, message)
  useStatus(React)
  const enabled = isActive(), epoch = getEpoch()
  const { asked, isNew, prompt, isProgress } = describe(item, message)
  const final = !message.streaming
  const legacy = React.useMemo(() => enabled && !prompt ? parseLegacy(text) : null, [enabled, text, prompt])
  const isExpected = prompt?.enabled && (!isProgress || prompt.progress)
  const isCurrent = data?.source === text && data.final === final
  // What has failed will hardly work with the next word, and every attempt sends the whole answer again. The complete
  // answer always gets another one.
  const hasFailed = !final && !!data?.warning && text.startsWith(data.source)
  React.useEffect(() => {
    if (!enabled || legacy || !text || !item?.threadId || item.type !== 'assistant_message' || prompt && !prompt.enabled
      || isCurrent && !data.warning) return
    // Unfinished answers: only with a translation to come, and from the first pause on.
    if (!final && (!isExpected || !/[\n.!?。！？؟।]/.test(text))) return
    const ask = () => translateReply(view, { thread: item.threadId, id: message.id, run: item.runId, asked, isNew, progress: isProgress, final, text })
    if (final || !view.lastAsked || Date.now() - view.lastAsked > (hasFailed ? RETRY_AFTER : 850)) {
      view.lastAsked = Date.now()
      ask()
      return
    }
    if (hasFailed) return
    const timer = setTimeout(ask, 650)
    return () => clearTimeout(timer)
  }, [view, JSON.stringify(asked.map(({ id }) => id)), text, final, isProgress, legacy, enabled, isExpected, epoch])
  if (!enabled) return text
  if (legacy) return shown(legacy)
  if (isCurrent) return shown(data)
  if (!isExpected || !text || hasFailed) return text
  return data?.source && text.startsWith(data.source) && data.display ? data.display : TRANSLATING
}

const shown = data => data.display || (data.final === false ? TRANSLATING : data.original)

/** T3's copy button, which then copies the text that is on screen. */
export function Copy({ react: React, message, item, component, ...props }) {
  const [, data] = useView(React, item, message)
  useStatus(React)
  let display
  if (isActive())
    display = data?.source === message.text ? data.display
      : !describe(item, message).prompt && message.text ? parseLegacy(message.text)?.display : null
  return React.createElement(component, { ...props, message: display ? { ...message, text: display } : message })
}

/** The 文/A symbol below an answer, which opens the original. */
export function Original({ react: React, Button, Tooltip, Icon, message, item }) {
  const [, data] = useView(React, item, message)
  const status = useStatus(React)
  const enabled = isActive()
  const text = message.text || ''
  const { prompt, isProgress, sent: known } = describe(item, message)
  const sent = enabled && !isProgress ? known : ''
  const legacy = React.useMemo(() => enabled && !prompt ? parseLegacy(text) : null, [enabled, text, prompt])
  const original = legacy || (data?.source === text ? { ...data, sent: data.sent ?? sent } : { show: prompt?.show ?? true, original: text, sent })
  const key = messageKey(item, message)
  const isReady = enabled && !message.streaming && !!text.trim() && item?.type === 'assistant_message' && !!item.threadId
  React.useEffect(() => {
    if (isReady) return showOriginal(key, { ...original, thread: item.threadId })
  }, [key, isReady, data, legacy, sent, text])
  if (!isReady || status.originals === false || !original.show) return null
  return symbol(React, { Button, Tooltip, Icon }, 'ghost-muted', () => original)
}

/** The same symbol below a question. It opens what the user wrote and what was sent. */
export function Sent({ react: React, Button, Tooltip, Icon, message, item }) {
  const status = useStatus(React)
  if (!isActive() || status.originals === false || !isQuestion(item) || !message.text?.trim()) return null
  return symbol(React, { Button, Tooltip, Icon }, 'ghost', () => questionOf(item, message))
}

function symbol(React, { Button, Tooltip, Icon }, variant, original) {
  const button = React.createElement(Button, {
    type: 'button', size: 'xs', variant, 'aria-label': '原文', 'aria-haspopup': 'dialog',
    onClick: event => {
      event.stopPropagation()
      openPanel(() => isTurnedOff() ? null : original(), 'source')
    }
  })
  return React.createElement(Tooltip, { render: button, label: '原文' }, React.createElement(Icon, { className: 'size-3', 'aria-hidden': true }))
}

// ---- questions that the AI asks the user

/**
 * These questions as they are to be shown, or undefined while there is no translation. An open one is always
 * translated, but its row in the chat is not, if that would send an old text to another service.
 */
function useInquiry(React, thread, id, questions, when) {
  const [view, data] = useView(React, { threadId: thread }, { id })
  useStatus(React)
  const enabled = isActive() && !!thread
  const text = React.useMemo(() => textOf(questions), [questions])
  const isCurrent = data?.source === text && !!data.display
  view.questions = questions
  React.useEffect(() => {
    if (!enabled || isCurrent && !data.warning || view.isBusy && !when.open) return
    translate(view, { op: 'inquiry', thread, id, text, final: true, ...when })
  }, [view, text, enabled, getEpoch()])
  return React.useMemo(() => !enabled ? questions : isCurrent ? translated(questions, data.display) : undefined, [questions, enabled, isCurrent, data])
}

/** The card above the composer. */
export function Inquiry({ react: React, component, prompt, onToggleOption, ...props }) {
  const { questions } = prompt
  const known = useInquiry(React, props.threadRef?.threadId, prompt.requestId, questions, { open: true })
  const shown = React.useMemo(() => ({
    ...prompt, questions: known ?? questions.map(question => ({ ...question, header: question.header + ' · ' + TRANSLATING }))
  }), [prompt, known])
  // One click on an option sends it, so it must not count in the moment when the translation has just moved the options.
  const moved = React.useRef(0)
  React.useLayoutEffect(() => known ? undefined : () => { moved.current = Date.now() }, [known])
  const choose = React.useCallback((...choice) => Date.now() - moved.current > 300 && onToggleOption(...choice), [onToggleOption])
  return React.createElement(component, { ...props, prompt: shown, onToggleOption: choose })
}

/** The row in the chat. */
export function InquiryRow({ react: React, component, ...props }) {
  const { workEntry: entry } = props, { structuredPayload: item } = entry
  const known = useInquiry(React, item.threadId, item.requestId, item.questions, { recent: isRecent(entry) })
  const typed = typedAnswers(item)
  useWordings(React, typed)
  const answers = JSON.stringify(typed.map(({ item, message, question, rest }) => [question, asWritten(item, message).text + rest]))
  const shown = React.useMemo(() => shownEntry(entry, known ?? item.questions, Object.fromEntries(JSON.parse(answers))), [entry, known, answers])
  return React.createElement(component, { ...props, workEntry: shown })
}

/** The 文/A symbol in the title of the card, which opens the words of the AI. */
export function InquiryOriginal({ react: React, Button, Icon, thread, id }) {
  const [view, data] = useView(React, { threadId: thread }, { id })
  const status = useStatus(React)
  if (!isActive() || status.originals === false || !view.questions) return null
  const open = event => {
    event.preventDefault()
    event.stopPropagation()
    openPanel(() => isTurnedOff() ? null : { inquiry: readable(view.questions), warning: data?.warning }, 'source')
  }
  // The whole title is a button already, which cannot contain another one.
  return React.createElement(Button, {
    render: React.createElement('span', { role: 'button', tabIndex: 0 }), 'aria-label': '原文', title: '原文', 'aria-haspopup': 'dialog',
    onClick: open, onKeyDown: event => { if (event.key === 'Enter' || event.key === ' ') open(event) }
  }, React.createElement(Icon, { className: 'size-3', 'aria-hidden': true }))
}

// ---- the next prompt that T3 suggests in the empty composer

/**
 * T3's suggestion as the user would write it, which is also what Tab puts into the composer. T3 shows its usual hint
 * until there is a translation. A suggestion that cannot be translated stays as it is.
 */
export function useSuggestion(React, thread, { suggestion: text, dismiss }) {
  const id = suggestionId()
  const [view, data] = useView(React, { threadId: thread }, { id })
  useStatus(React)
  const enabled = isActive() && !!thread && !!text
  const isCurrent = data?.source === text
  React.useEffect(() => {
    if (enabled && (!isCurrent || data.warning)) translate(view, { op: 'suggestion', thread, id, text, final: true })
  }, [view, text, enabled, getEpoch()])
  return { suggestion: !enabled ? text : isCurrent ? data.display : null, dismiss }
}

// ---- the 文/A button in the composer

let openThread

export function Settings({ react: React, Icon, primary, local, thread, useAction, useValue, server }) {
  const status = useStatus(React)
  const check = useAction(server.refreshProviders, { reportFailure: false, reportDefect: false })
  const providers = useValue(server.providersValueAtom(primary))
  const settings = useValue(server.settingsValueAtom(primary))
  const launcher = local && primary && Array.isArray(providers) ? findLauncher(providers, settings, status) : undefined

  // Checking a provider makes T3 run its command, and our launcher then starts the service.
  React.useEffect(() => {
    if (launcher && location.protocol === 't3code:') return setWake(() => check({ environmentId: primary, input: { instanceId: launcher } }))
  }, [primary, launcher, check])
  React.useEffect(() => {
    openThread = thread
    setProviders(local ? providers : [])
  }, [providers, thread, local])
  React.useEffect(() => {
    start()
    let last = Date.now()
    const onFocus = () => {
      if (Date.now() - last < 1000 || document.querySelector('dialog.cb-sheet')) return
      last = Date.now()
      refreshUnlessPaused()
    }
    // The translation model needs seconds to get ready, about as long as it takes to write a question.
    let prepared = 0
    const onInput = ({ target }) => {
      if (!isActive() || Date.now() - prepared < 60_000 || target.closest?.('.cb-sheet')) return
      prepared = Date.now()
      api({ op: 'prepare' }).catch(() => {})
    }
    window.addEventListener('focus', onFocus)
    window.addEventListener('input', onInput)
    return () => {
      window.removeEventListener('focus', onFocus)
      window.removeEventListener('input', onInput)
    }
  }, [])

  const label = '翻译设置 · LinguaBridge（译桥）' + summary(status)
  const look = isTurnedOff() ? ' cb-off' : status === null || status?.ready === false ? ' cb-attention' : ''
  return React.createElement('button', {
    type: 'button', 'aria-label': label, title: label, 'aria-haspopup': 'dialog', className: 'cb-settings' + look,
    onClick: event => {
      event.preventDefault()
      event.stopPropagation()
      openPanel(() => isTurnedOff() || thread == null || openThread !== thread ? null : latestOriginal(thread), 'models')
    }
  }, React.createElement(Icon, { className: 'size-4', 'aria-hidden': true }))
}

function findLauncher(providers, settings, status) {
  return providers.find(({ instanceId, driver, enabled }) => {
    const command = settings?.providerInstances?.[instanceId]?.config?.binaryPath
    return driver === 'codex' && enabled !== false
      && (/[\\/]LinguaBridge\.T3(\.exe)?$/i.test(command || '') || instanceId === status?.instanceId || !command && instanceId === 'codex')
  })?.instanceId
}

function summary(status) {
  if (isTurnedOff()) return ' · 已关闭'
  if (!status?.model) return status === null ? ' · 未连接' : ''
  const [mine, ai] = [status.myLanguage, status.aiLanguage].map(code => status.languages?.find(language => language.code === code)?.name)
  return (mine && ai ? ` · ${mine} ⇄ ${ai}` : '') + ' · ' + status.model
}
