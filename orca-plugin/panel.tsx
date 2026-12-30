// The 文/A panel in Orca's sidebar. It has the pages of the panel in T3 and asks the same program for everything.
import {
  Badge, Callout, CodeView, Heading, IconButton, on, plugin, read, Row, set, Spinner, Stack, Switch, Tab, Tabs, Text, type PanelContext
} from 'orca'
import { closeLanguages, isChoosingLanguage, LanguageBar, LanguageList } from './languages'
import { isAddingModel, loadCatalog, ModelsPage } from './models'
import { MorePage } from './more'
import { followAnswers, followWorkspace, OriginalsPage, showOriginals } from './originals'
import { PreviewPage } from './preview'
import type { Page, Status } from './protocol'
import { busy, load, message, missingProgram, page, run, say, status } from './state'
import { TermsPage } from './terms'

const PAGES = [
  { page: 'models', label: '模型', Content: ModelsPage }, { page: 'source', label: '原文', Content: OriginalsPage },
  { page: 'preview', label: '预览', Content: PreviewPage }, { page: 'terms', label: '术语', Content: TermsPage },
  { page: 'more', label: '更多', Content: MorePage }
] as const

let context: PanelContext

export function setup(current: PanelContext) {
  context = current
  context.subscriptions.push(
    plugin.on('changed', next => set(status, next)),
    plugin.on('show', next => {
      closeLanguages()
      show(next)
    }),
    plugin.on('answered', followAnswers), on('workspace.changed', ({ context: workspace }) => followWorkspace(workspace?.workspaceId)))
  void reload()
}

async function reload() {
  await load()
  if (read(status)) loadPage(read(page))
}

function show(next: Page) {
  set(page, next)
  set(isAddingModel, false)
  say()
  loadPage(next)
}

function loadPage(next: Page) {
  if (next === 'models') void loadCatalog()
  if (next === 'source') void showOriginals(context)
}

const toggleTranslation = (turnOn: boolean) => run(turnOn ? '正在开启…' : '正在关闭…', async () => {
  set(status, await plugin.request('mode', { mode: turnOn ? 'zh' : 'off' }))
  say(turnOn ? '翻译已开启。' : '翻译已关闭，消息将原样收发。')
})

export default function Panel() {
  const current = read(status), isBusy = !!read(busy)
  return (
    <Stack gap="md">
      <Row justify="between">
        <Heading level={2}>LinguaBridge（译桥）</Heading>
        <Row gap="xs">
          {current && <State current={current}/>}
          <IconButton label="重新读取" icon="refresh" variant="ghost" size="xs" disabled={isBusy} onPress={reload}/>
        </Row>
      </Row>
      {current && <Switch label="启用翻译" checked={current.mode !== 'off'} disabled={isBusy} onChange={toggleTranslation}/>}
      <Message/>
      {read(missingProgram) && <InstallHint program={read(missingProgram)}/>}
      {current && <Content current={current}/>}
    </Stack>
  )
}

function State({ current }: { current: Status }) {
  if (current.mode === 'off') return <Badge>已关闭</Badge>
  return current.ready ? <Badge tone="success">已开启</Badge> : <Badge tone="warning">未就绪</Badge>
}

function Message() {
  const { text, isError } = read(message)
  if (read(busy)) return <Spinner label={read(busy)}/>
  if (!text) return null
  return isError ? <Callout tone="danger"><Text>{text}</Text></Callout> : <Text size="sm">{text}</Text>
}

function InstallHint({ program }: { program: string }) {
  return (
    <Stack gap="sm">
      <Callout tone="warning" title="请先安装本机翻译程序"><Text>运行「安装或更新.cmd」后，点击右上角的刷新按钮。</Text></Callout>
      <Text size="sm" muted>程序位置</Text>
      <CodeView code={program} wrap/>
    </Stack>
  )
}

function Content({ current }: { current: Status }) {
  if (read(isChoosingLanguage)) return <LanguageList current={current}/>
  const shown = read(page)
  return (
    <Stack gap="md">
      {shown !== 'source' && !read(isAddingModel) && <LanguageBar current={current}/>}
      <Tabs label="翻译功能" value={shown} onChange={next => show(next as Page)}>
        {PAGES.map(({ page, label, Content }) => (
          <Tab key={page} value={page} label={label}>{page === shown && <Content current={current}/>}</Tab>
        ))}
      </Tabs>
    </Stack>
  )
}
