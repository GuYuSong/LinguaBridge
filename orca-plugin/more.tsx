// Settings that are rarely changed, the check of the model, and the commands for Orca's own settings.
import {
  atom, Badge, Box, Button, Checkbox, CodeView, Collapsible, Input, plugin, read, Row, set, Stack, Text, type OrcaNode
} from 'orca'
import type { Agent, Status } from './protocol'
import { CopyButton } from './section'
import { agents, busy, isExternal, load, run, say, status, work } from './state'

const save = (changes: Partial<Pick<Status, 'progress' | 'originals' | 'cache' | 'idle'>>) => run('正在保存…', async () => {
  set(status, await plugin.request('settings', { changes }))
  say('已保存。')
})

const checkModel = () => run('正在测试两个翻译方向…', async () => {
  const { ms } = await plugin.request('doctor', undefined, { timeoutMs: 120_000 })
  say(`自检通过 · ${(ms / 1000).toFixed(1)} 秒`)
})

const clearCache = () => run('正在清理…', async () => {
  set(status, await plugin.request('clear', { confirmed: true }))
  say('本机译文缓存已清空。')
})

const setStartup = (on: boolean) => run('正在保存…', async () => {
  const next = await plugin.request('startup', { on })
  set(status, next)
  say(on && !next.autoStart ? '未找到适用的原版 Codex 命令。' : '已保存，重启 T3 生效。')
})

export function MorePage({ current }: { current: Status }) {
  const isBusy = !!read(busy), { progress, originals, cache } = current
  return (
    <Stack gap="md">
      <Checkbox label="翻译进度消息" checked={progress} disabled={isBusy} onChange={progress => save({ progress })}/>
      <Checkbox label="保留原文" description="用于「原文」页和状态栏的「原文」按钮。与 T3 消息旁的文/A 图标共用此开关。" checked={originals}
        disabled={isBusy} onChange={originals => save({ originals })}/>
      <Checkbox label="加密缓存译文" description="译文在本机保留 7 天，原文永久保留。关闭后不再保存译文，新的原文只保留到会话进程结束。" checked={cache}
        disabled={isBusy} onChange={cache => save({ cache })}/>
      <ConfirmButton id="clear" label="清空缓存" confirmLabel="确认清空" consequence="仅清空本机译文，原文和聊天记录都会保留。" action={clearCache}/>
      <Line title="翻译自检" description={isExternal(current) ? `固定样例将发送到 ${current.model}，可能产生费用。` : '使用两条固定样例。'}>
        <Button disabled={isBusy} onPress={checkModel}>{isExternal(current) ? '发送样例并自检' : '双向自检'}</Button>
      </Line>
      <Collapsible title="服务与启动"><Service current={current}/></Collapsible>
      <Collapsible title="接入编程工具" onChange={isOpen => { if (isOpen) void loadAgents() }}><Agents/></Collapsible>
    </Stack>
  )
}

/** A line with a title on the left and a control on the right. */
function Line({ title, description, children }: { title: string; description?: string; children: OrcaNode }) {
  return (
    <Row justify="between" gap="md">
      <Box shrink>
        <Text>{title}</Text>
        {description && <Text size="xs" muted>{description}</Text>}
      </Box>
      <Box shrink={false}>{children}</Box>
    </Row>
  )
}

/** The button that was pressed once and asks again. */
const armed = atom('')

type ConfirmProps = { id: string; label: string; confirmLabel: string; consequence: string; action: () => unknown }
function ConfirmButton({ id, label, confirmLabel, consequence, action }: ConfirmProps) {
  const isArmed = read(armed) === id
  const press = () => {
    set(armed, isArmed ? '' : id)
    if (isArmed) return action()
    say(consequence)
  }
  return <Button tone={isArmed ? 'warning' : 'neutral'} disabled={!!read(busy)} onPress={press}>{isArmed ? confirmLabel : label}</Button>
}

// ---- service

const idle = atom<string | null>(null)

function saveIdle(text: string) {
  const seconds = Number(text)
  if (!Number.isInteger(seconds) || seconds < 10 || seconds > 3600) return say('请输入 10 到 3600 之间的整数。', true)
  return save({ idle: seconds }).then(() => set(idle, null))
}

function Service({ current }: { current: Status }) {
  const isBusy = !!read(busy), { connected, autoStart, version } = current
  const seconds = read(idle) ?? String(current.idle)
  return (
    <Stack gap="md">
      <Line title="翻译程序" description={'LinguaBridge ' + version}><Button disabled={isBusy} onPress={load}>重新读取</Button></Line>
      <Line title="随 Orca 启动" description="启用此插件后，翻译服务会随 Orca 自动启动。"><Badge tone="success">已接入</Badge></Line>
      {connected !== null && (
        <Line title="随 T3 启动" description={autoStart ? '已接入' : '未接入'}>
          {connected
            ? <ConfirmButton id="startup" label="还原启动命令" confirmLabel="确认还原" consequence="还原原版 Codex 命令后，T3 将不再自动启动翻译服务。" action={() => setStartup(false)}/>
            : <ConfirmButton id="startup" label="接入自动启动" confirmLabel="确认接入" consequence="将通过已启用的 Codex 命令启动本机服务，重启 T3 生效。" action={() => setStartup(true)}/>}
        </Line>
      )}
      <Row align="end">
        <Input label="空闲多少秒后释放模型（10 到 3600）" value={seconds} disabled={isBusy} onChange={text => set(idle, text)} onSubmit={saveIdle}/>
        <Button disabled={isBusy} onPress={() => saveIdle(seconds)}>保存</Button>
      </Row>
    </Stack>
  )
}

// ---- the commands to enter in Orca's settings

async function loadAgents() {
  try { set(agents, await plugin.request('agents')) }
  catch (error) { say((error as Error).message, true) }
}

function Agents() {
  return (
    <Stack gap="sm">
      <Text size="sm" muted>在 Orca 的「设置 → Agents」中，将对应工具的 Command 设为下面的命令，保留原有启动参数，然后新建 Chat。</Text>
      {read(agents).map(agent => <AgentCard key={agent.id} agent={agent}/>)}
    </Stack>
  )
}

function AgentCard({ agent }: { agent: Agent }) {
  const isBusy = !!read(busy)
  const configure = (reset: boolean) => work({ op: 'agent', id: agent.id, reset })
  return (
    <Box border radius="md" padding="sm" gap="xs">
      <Row justify="between">
        <Text weight="medium">{agent.label}</Text>
        <Badge tone={agent.available ? 'success' : 'warning'}>{agent.available ? '已找到' : '未配置'}</Badge>
      </Row>
      {agent.id === 'cage' && <Text size="xs" muted>只用于 Cage 独立的 Claude 兼容配置，仍通过 claude-cage.exe 启动。</Text>}
      <CodeView code={agent.command} wrap/>
      <Row wrap gap="xs">
        <CopyButton text={agent.command} name={agent.command} label="复制命令"/>
        <Button variant="ghost" size="xs" disabled={isBusy} onPress={() => configure(false)}>选择程序</Button>
        <Button variant="ghost" size="xs" disabled={isBusy} onPress={() => configure(true)}>自动查找</Button>
      </Row>
    </Box>
  )
}
