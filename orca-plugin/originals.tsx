// What the user wrote, what the AI got instead, and what it answered. A plugin cannot put a button beside an answer in Orca's chat.
// This page shows the latest turn of the open chat instead. Earlier ones can be chosen by their questions.
import {
  atom, Button, Callout, Collapsible, EmptyState, host, plugin, read, Row, Select, set, Spinner, Stack, Text, type PanelContext
} from 'orca'
import type { Originals, Status, Turn } from './protocol'
import { Section } from './section'
import { busy, page, run, say, status } from './state'

const originals = atom<Originals | null>(null)
/** The chat that is open in Orca, or was open before a terminal or a file. */
const openChat = atom<string | null>(null)
/** How many times in a row Orca has not said which chat is open. Counted up to three. */
const failures = atom(0)
/** The turn that was chosen. Without one, the page shows the latest one of the open chat. */
const chosen = atom<{ chat: string; id: string } | null>(null)
/** The translation of answers that had stayed in their original language. */
const translation = atom<{ id: string; text: string } | null>(null)

/** The chats of the open workspace, the one that was active last first. Undefined if Orca does not name them. */
async function findChats() {
  const answer = await host.call('agents.list').catch(() => null)
  return answer?.agents.flatMap(agent => agent.sessionId ? [agent.sessionId] : [])
}

let request = 0
async function loadOriginals() {
  const current = ++request, choice = read(chosen), chat = choice?.chat ?? read(openChat)
  try {
    const chats = chat ? [chat] : await findChats()
    const found = await plugin.request('originals', { ...chats && { chats }, ...choice && { id: choice.id } })
    if (current === request) set(originals, found)
  } catch (error) { if (current === request) say((error as Error).message, true) }
}

const isShown = () => !!read(status) && read(page) === 'source'

let last: string | null = null
/** Asks which chat is open. When another one has been opened, the page shows its latest turn. */
async function findOpenChat() {
  try {
    const { chat } = await plugin.request('openChat')
    if (chat && chat !== last) {
      set(openChat, chat)
      choose(null)
    }
    last = chat
    if (read(failures)) set(failures, 0)
  } catch { if (read(failures) < 3) set(failures, read(failures) + 1) }
}

/** Shows the open chat, or else the one with the latest answer. */
async function showOpenChat() {
  const before = request
  await findOpenChat()
  if (request === before) void loadOriginals()
}

let visit = 0
/** The page has been opened. Orca does not announce another chat, so the page asks for as long as it can be seen. */
export async function showOriginals({ visible, signal }: PanelContext) {
  const current = ++visit
  last = read(openChat)
  await showOpenChat()
  for (;;) {
    await new Promise(resolve => setTimeout(resolve, 500))
    if (signal.aborted || current !== visit || !isShown()) return
    if (read(visible)) await findOpenChat()
  }
}

/** An answer has arrived. */
export function followAnswers() {
  if (isShown()) void loadOriginals()
}

let workspace: string | undefined
/** Another workspace has other chats, so the page starts anew. */
export function followWorkspace(id: string | undefined) {
  const isOther = !!workspace && id !== workspace // Orca also names the first one.
  workspace = id
  if (!isOther) return
  last = null
  set(openChat, null)
  set(chosen, null)
  if (isShown()) void showOpenChat()
}

function choose(next: { chat: string; id: string } | null) {
  set(chosen, next)
  void loadOriginals()
}

const translateAgain = (chat: string, id: string) => run('正在翻译…', async () => {
  const { text } = await plugin.request('translate', { chat, id }, { timeoutMs: 120_000 })
  set(translation, { id, text })
})

function nameOf({ time, question }: Turn) {
  const date = new Date(time), isToday = date.toDateString() === new Date().toDateString()
  const when = date.toLocaleString('zh-CN', { ...!isToday && { month: 'numeric', day: 'numeric' }, hour: '2-digit', minute: '2-digit' })
  return `${when} · ${question === null ? 'AI 自行继续' : question || '（没有文字）'}`
}

export function OriginalsPage({ current }: { current: Status }) {
  const found = read(originals)
  if (!found) return <Spinner label="正在读取原文…"/>
  const { chat, latest, turns, shown } = found
  if (!chat || !shown) return <EmptyState title="还没有可查看的聊天" description={current.originals
    ? '收到新回复后，这里会显示你的原文、发给 AI 的内容和 AI 的回复。' : '已关闭「保留原文」，可在「更多」中开启。'}/>
  const retranslated = read(translation)
  return (
    <Stack gap="md">
      <Stack gap="sm">
        {read(failures) === 3 && <Text size="sm" muted>暂时无法识别 Orca 中打开的会话，不会自动切换。</Text>}
        <Select label="聊天" value={shown.id} onChange={id => choose(id === latest ? null : { chat, id })}
          options={turns.map(turn => ({ value: turn.id, label: nameOf(turn) }))}/>
        {read(chosen) && <Row justify="end"><Button variant="ghost" size="xs" onPress={() => choose(null)}>回到最新聊天</Button></Row>}
      </Stack>
      {shown.warning && (
        <Callout tone="warning" title="AI 回复未翻译">
          <Text>{shown.warning}</Text>
          <Button size="xs" disabled={!!read(busy)} onPress={() => translateAgain(chat, shown.id)}>重新翻译</Button>
        </Callout>
      )}
      {retranslated?.id === shown.id && <Section title="AI 回复的译文" text={retranslated.text}/>}
      {shown.question && <Section title="原文" text={shown.question}/>}
      {shown.sent && <Section title="发给 AI" text={shown.sent}/>}
      <Section title="AI 回复" text={shown.received}/>
      {shown.earlier && <Collapsible key={shown.id} title="本轮更早的消息"><Section title="更早的回复" text={shown.earlier}/></Collapsible>}
    </Stack>
  )
}
