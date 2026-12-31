// Runs in a Node process of its own beside Orca. It lets the installed LinguaBridge do what the panel wants, and
// tells the panel and the status bar when something changes. It does not read or change Orca's chats.
import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { existsSync, readFileSync, watch, type FSWatcher } from 'node:fs'
import { connect } from 'node:net'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { setTimeout as pause } from 'node:timers/promises'
import type { OrcaWorkerApi } from 'orca/worker'
import type { Job, JobResult, Page, Status } from './protocol'

const isMac = process.platform === 'darwin'
const localAppData = process.env.LOCALAPPDATA || join(homedir(), 'AppData', 'Local')
const home = isMac ? join(homedir(), '.linguabridge') : join(localAppData, 'LinguaBridge')
const program = join(home, 'bin', isMac ? 'LinguaBridge' : 'LinguaBridge.exe')
const orcaCommand = isMac
  ? process.env.ORCA_CLI_COMMAND || '/Applications/Orca.app/Contents/Resources/bin/orca'
  : join(localAppData, 'Programs', 'Orca', 'resources', 'bin', 'orca.exe')
/** Written by the running Orca, for its command line tool. */
const orcaConnection = join(process.env.ORCA_USER_DATA_PATH ?? '', 'orca-runtime.json')

const PANEL = ['plugin', 'open', 'local.lingua-bridge', '--panel', 'translate', '--environment', 'local', '--json']
/** Requests of the panel that LinguaBridge answers directly. */
const PASSED_ON = ['mode', 'languages', 'settings', 'clear', 'startup', 'catalog', 'doctor', 'preview', 'agents', 'originals', 'translate', 'copy'] as const

/** Runs one bridge command and returns what it prints. */
function bridge<Result>(command: string[], input = '', signal?: AbortSignal) {
  return new Promise<Result>((resolve, reject) => {
    const child = spawn(program, ['bridge', ...command], {
      cwd: home, windowsHide: true, signal, env: { ...process.env, LINGUABRIDGE_HOME: home }
    })
    const output: Buffer[] = [], errors: Buffer[] = []
    child.stdout.on('data', chunk => output.push(chunk))
    child.stderr.on('data', chunk => errors.push(chunk))
    child.stdin.on('error', () => {}) // The program may end without reading its input.
    child.on('error', error => reject(new Error(`无法启动 LinguaBridge（${(error as NodeJS.ErrnoException).code}）。请确认安装位置：${program}`)))
    child.on('close', code => {
      if (code === 0) resolve(JSON.parse(Buffer.concat(output).toString('utf8')))
      else reject(new Error(Buffer.concat(errors).toString('utf8').trim().replace('[LinguaBridge] ', '').slice(0, 300) || '操作已取消'))
    })
    child.stdin.end(input, 'utf8')
  })
}

const ask = <Result>(request: object, signal?: AbortSignal) => bridge<Result>(['request'], JSON.stringify(request), signal)

/** Shows the panel in Orca's sidebar. */
function openPanel() {
  return new Promise<void>((resolve, reject) => {
    const child = spawn(orcaCommand, PANEL, { cwd: home, windowsHide: true, stdio: 'ignore', timeout: 20_000 })
    child.once('error', reject)
    child.once('close', code => code === 0 ? resolve() : reject(new Error('请在 Orca 侧栏打开「文/A」')))
  })
}

/**
 * Asks Orca over the local connection of its command line tool, because it does not tell plugins which tab is open.
 * This is only used for questions. Should Orca change it one day, the page 原文 shows the chat with the latest answer.
 */
async function askOrca<Answer>(method: string, params: object | null = null): Promise<Answer> {
  const { transports, authToken } = JSON.parse(readFileSync(orcaConnection, 'utf8'))
  const socket = connect(transports.find((transport: { kind: string }) => transport.kind === (isMac ? 'unix' : 'named-pipe')).endpoint)
  socket.setTimeout(5000, () => socket.destroy(new Error('Orca 没有回答')))
  socket.write(JSON.stringify({ id: randomUUID(), authToken, method, params }) + '\n')
  let rest = ''
  for await (const chunk of socket.setEncoding('utf8')) {
    const lines = (rest + chunk).split('\n')
    rest = lines.pop()!
    for (const line of lines.filter(Boolean)) {
      const answer = JSON.parse(line)
      if ('_keepalive' in answer) continue // Orca is busy.
      if (!answer.ok) throw new Error(answer.error.message)
      return answer.result
    }
  }
  throw new Error('Orca 没有回答')
}

type OrcaWindows = { windows: { focused: boolean; view: { activeWorkspace: { workspaceKey: string } | null } }[] }
type OrcaTabs = { snapshots: { worktree: string; activeTabId: string | null; tabs: { id: string; type: string; sessionId?: string }[] }[] }

/** The open tab, if it is a chat, by the name that only Orca has for it. */
async function findOpenTab() {
  const [{ windows }, { snapshots }] = await Promise.all([askOrca<OrcaWindows>('window.list'), askOrca<OrcaTabs>('session.tabs.listAll')])
  const { view } = windows.find(window => window.focused && window.view.activeWorkspace) ?? windows[0]
  const workspace = snapshots.find(snapshot => snapshot.worktree === view.activeWorkspace?.workspaceKey)
  const tab = workspace?.tabs.find(tab => tab.id === workspace.activeTabId)
  return tab?.type === 'agent-session' && tab.sessionId || null
}

/** Asked for a chat by the name its tool has for it, Orca answers with its own. */
async function orcaNameOf(chat: string) {
  const answer = await askOrca<{ orcaSessionId: string }>('agent.show', { id: chat }).catch(error => error as Error)
  return answer instanceof Error ? answer.message.match(/orca_session_id:([\w-]+)/)?.[1] : answer.orcaSessionId
}

/** Several events at almost the same moment lead to one call. */
function soon(delay: number, action: () => unknown) {
  let timer: NodeJS.Timeout | undefined
  return () => {
    clearTimeout(timer)
    timer = setTimeout(action, delay)
  }
}

let watcher: FSWatcher | undefined
function stopWatching() {
  watcher?.close()
  watcher = undefined
}

/** Orca calls this before it stops the worker. */
export const deactivate = stopWatching

export default function activate(orca: OrcaWorkerApi) {
  // ---- the status bar

  function showInStatusBar(status: Status | null, isStuck = false) {
    const isOff = status?.mode === 'off', isReady = status?.ready && !isStuck
    const name = (code: string) => status?.languages.find(language => language.code === code)?.name ?? code
    const state = !status ? '未连接，请检查安装' : isOff ? '已关闭'
      : `${name(status.myLanguage)} ⇄ ${name(status.aiLanguage)} · ${status.model}${isReady ? '' : ' · 未就绪'}`
    const update = (item: { id: string; tone?: 'neutral' | 'success' | 'warning'; tooltip?: string; visible?: boolean }) =>
      orca.host.call('statusBar.update', item).catch(() => {})
    void update({ id: 'translation', tone: isOff ? 'neutral' : isReady ? 'success' : 'warning', tooltip: `翻译设置 · ${state}`.slice(0, 256) })
    void update({ id: 'originals', visible: status?.originals === true })
  }

  const readStatus = (signal?: AbortSignal) => ask<Status>({ op: 'status' }, signal)

  // ---- changes, no matter who makes them

  /** T3, the console menu and this panel all write the same files, and every chat adds its answers to `originals`. */
  function watchHome() {
    if (watcher || !existsSync(program)) return
    const settingsChanged = soon(150, async () => {
      const status = await readStatus().catch(() => null) // Half edited settings. The next change comes here again.
      if (!status) return
      showInStatusBar(status)
      orca.panels.post('changed', status)
    })
    const answered = soon(250, () => orca.panels.post('answered', null))
    watcher = watch(home, { recursive: true }, (_, name) => {
      if (name === 'settings.json' || name === 'languages.json') settingsChanged()
      else if (name && /^originals[\\/].+\.(answers|unsaved)$/.test(name)) answered()
    })
    watcher.on('error', stopWatching)
  }

  // ---- the panel

  let requested: { page: Page; at: number } | undefined
  /** Opens the panel, at a certain page if there is one. A panel that is open already hears of it at once. */
  async function open(page?: Page) {
    requested = page && { page, at: Date.now() }
    if (page) orca.panels.post('show', page)
    await openPanel()
  }

  let job: { op: Job['op']; result: Promise<JobResult> } | undefined

  orca.commands.register('translation.open', () => open())
  orca.commands.register('translation.originals', () => open('source'))

  orca.panels.handle('open', async (_, { signal }) => {
    watchHome()
    const page = requested && Date.now() - requested.at < 15_000 ? requested.page : null
    requested = undefined
    const status = existsSync(program) ? await readStatus(signal) : null
    showInStatusBar(status)
    return { status, program, page, job: job?.op ?? null }
  })
  for (const op of PASSED_ON) orca.panels.handle(op, (input: object | undefined, { signal }) => ask({ op, ...input }, signal))

  const orcaNames = new Map<string, string>()
  orca.panels.handle('openChat', async () => {
    const tab = await findOpenTab()
    if (!tab) return { chat: null }
    const { agents } = await orca.host.call('agents.list')
    for (const { sessionId } of agents) {
      if (!sessionId) continue
      const name = orcaNames.get(sessionId) ?? await orcaNameOf(sessionId)
      if (name) orcaNames.set(sessionId, name)
      if (name === tab) return { chat: sessionId }
    }
    return { chat: tab } // A new chat has no other name before its first message, and no answers either.
  })

  orca.panels.handle('start', request => {
    if (job) throw new Error('请先完成正在进行的操作')
    const result = ask<Status & JobResult['agents']>(request).then(
      (answer): JobResult => request.op === 'connect' ? { isConnected: true } : Array.isArray(answer) ? { agents: answer } : { status: answer },
      error => ({ error: error.message }))
    job = { op: request.op, result }
    return null
  })
  orca.panels.handle('wait', async () => {
    const current = job
    if (!current) return { error: '操作已中断，请重试。' } // This worker was started again in the meantime.
    // Orca gives up after two minutes, so the panel asks again before that.
    const result = await Promise.race([current.result, pause(100_000, null, { ref: false })])
    if (result && job === current) job = undefined
    return result
  })

  /** Starts the translation services ahead of the first message. */
  async function wake() {
    watchHome()
    const services = await bridge<{ backend: string; engine: boolean }>(['autostart']).catch(() => null)
    showInStatusBar(await readStatus().catch(() => null), services?.backend === 'local' && !services.engine)
  }

  // Orca starts this worker together with itself, because of its entries in the status bar.
  void wake()
}
