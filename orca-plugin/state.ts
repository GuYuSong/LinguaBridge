// What the pages have in common: the status of the program, and the one action that is running.
import { atom, plugin, read, set } from 'orca'
import type { Agent, Job, JobResult, Page, Status } from './protocol'

export const status = atom<Status | null>(null)
/** Where the program should be, if it is not installed. */
export const missingProgram = atom('')
export const agents = atom<Agent[]>([])
/** Orca closes the panel when another one is chosen in the sidebar, so the page is remembered. */
export const page = atom<Page>('page', 'models', { persist: 'plugin' })

/** What is being done, or empty. */
export const busy = atom('')
export const message = atom({ text: '', isError: false })

export const say = (text = '', isError = false) => set(message, { text, isError })

const FAILURES: Record<string, string> = {
  timeout: '等待时间过长，请重试。',
  unavailable: '翻译插件尚未就绪，请稍后重试。'
}

/** Runs one action at a time. Meanwhile the panel is locked and tells what is going on. */
export async function run(progress: string, action: () => Promise<unknown>) {
  if (read(busy)) return
  set(busy, progress)
  say()
  try { await action() }
  catch (error) {
    const { code = '', message = '操作未完成' } = error as Error & { code?: string }
    say(FAILURES[code] ?? message, true)
  }
  finally { set(busy, '') }
}

// ---- jobs

const PROGRESS: Record<Job['op'], string> = {
  'model': '正在测试所选语言的双向翻译…',
  'api-model': '请确认接口，随后测试双向翻译…',
  'local-model': '请选择本机模型，随后进行双向自检…',
  'connect': '正在连接 Grok Build。尚未登录时会打开浏览器，请在 3 分钟内完成登录…',
  'agent': '请在打开的窗口中选择原版程序…'
}

/** Runs a job and returns whether it has succeeded. */
export async function work(job: Job) {
  let hasSucceeded = false
  await run(PROGRESS[job.op], async () => {
    await plugin.request('start', job)
    await finish(job.op)
    hasSucceeded = true
  })
  return hasSucceeded
}

/** Waits for the job that is running. */
async function finish(op: Job['op']) {
  let result: JobResult | null = null
  while (!result) result = await plugin.request('wait', undefined, { timeoutMs: 120_000 })
  if (result.error) throw new Error(result.error)
  if (result.agents) set(agents, result.agents)
  if (result.status) set(status, result.status)
  if (result.isConnected) say('已连接 Grok Build，请选择翻译模型。')
  if (result.agents || result.status) say(op === 'agent' ? '已保存，新开的 Orca 会话生效。' : `已切换到 ${read(status)?.model}。`)
}

// ---- the status

/** Reads everything again. A job that was started before the panel was closed is taken up again. */
export async function load() {
  let running: Job['op'] | null = null
  await run('正在读取本机设置…', async () => {
    const opened = await plugin.request('open')
    set(status, opened.status)
    set(missingProgram, opened.status ? '' : opened.program)
    if (opened.page) set(page, opened.page)
    running = opened.job
  })
  if (running) await run(PROGRESS[running], () => finish(running!))
}

export const pairOf = (current: Status) => current.myLanguage + ':' + current.aiLanguage
export const languageName = (current: Status, code: string) => current.languages.find(language => language.code === code)?.name ?? code

/** Whether text leaves this computer to be translated. */
export const isExternal = (current: Status) => current.models.find(model => model.id === current.modelId)?.backend !== 'local'
