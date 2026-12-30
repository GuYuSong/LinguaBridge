// Choosing the model that translates. The model that programs is chosen in Orca and never changes here.
import {
  atom, Box, Button, Callout, Heading, Input, List, ListItem, plugin, read, Row, Select, set, Stack, Text
} from 'orca'
import type { Model, Status } from './protocol'
import { busy, say, work } from './state'

const ALL = 'all'
/** Orca would not store more than 256 KiB. */
const MAX_REMEMBERED = 200_000

export const isAddingModel = atom(false)
/** The models of the providers in Orca, once it has answered. */
const catalog = atom<Model[] | null>(null)
/** Its last answer. After a start, Orca asks every provider again, which takes half a minute. */
const lastCatalog = atom<Model[]>('catalog', [], { persist: 'plugin' })
/** The models of the providers in T3. */
const t3Catalog = atom<Model[]>([])
/** The models that Grok Build has listed when it was connected. */
const grokCatalog = atom<Model[]>([])
const catalogNote = atom('')
/** The model that is about to be chosen, or empty. */
const selected = atom('')
const query = atom('')
/** The provider the list is limited to. */
const provider = atom(ALL)
const form = atom({ url: '', model: '', keyEnv: 'LINGUABRIDGE_API_KEY' })

let search = 0
export async function loadCatalog() {
  void plugin.request('catalog', { source: 't3' }).then(found => set(t3Catalog, found), () => {}) // Without T3, there are none.
  void plugin.request('catalog', { source: 'client' }).then(found => set(grokCatalog, found), () => {})
  const current = ++search
  set(catalogNote, '正在读取 Orca 模型…')
  let found: Model[] | undefined
  try { found = await plugin.request('catalog', { source: 'orca' }, { timeoutMs: 100_000 }) }
  catch { /* The models of this computer can still be used. */ }
  if (current !== search) return
  if (found) {
    set(catalog, found)
    if (JSON.stringify(found).length < MAX_REMEMBERED) set(lastCatalog, found)
  }
  set(catalogNote, !found ? '无法读取 Orca 模型，请稍后刷新。' : found.length ? '' : 'Orca 暂未返回供应商模型。')
}

/** Whether both are the same model of the same account. Orca and T3 can each have it in their list. */
const isSame = (one: Model, other?: Model) => one.id === other?.id || !!one.account && one.account === other?.account

const currentModel = ({ models, modelId }: Status) => models.find(model => model.id === modelId)

/**
 * All models to choose from. Of those in Grok Build and T3, these are the ones that Orca does not have itself. The current
 * one stays listed even if its provider no longer offers it.
 */
function allModels(status: Status) {
  const all = [...status.models.filter(model => !model.source), ...read(catalog) ?? read(lastCatalog)]
  for (const list of [read(grokCatalog), read(t3Catalog)])
    all.push(...list.filter(model => model.ready && !all.some(other => other.ready && isSame(model, other))))
  const current = currentModel(status)
  if (current?.source && !all.some(model => isSame(model, current)))
    all.push({ ...current, ready: false, reason: current.reason ?? (current.source === 't3' ? '来自 T3' : '当前列表未提供此模型') })
  return all
}

type Group = { id: string; label: string; models: Model[] }

/** The models by provider, reduced to those that match the search. Two instances of one provider are listed separately. */
function groupsOf(models: Model[]): Group[] {
  const term = read(query).trim().toLowerCase()
  const groups = new Map<string, Group & { name: string; instance: string | null }>()
  for (const model of models) {
    const name = model.provider ? model.provider + (model.source === 't3' ? '（T3）' : '') : model.backend === 'local' ? '本机' : '自定义接口'
    const id = model.instance ? model.source + '|' + model.instance : name
    const group = groups.get(id) ?? { id, name, instance: model.instance, label: name, models: [] }
    groups.set(id, group)
    if (!term || [model.slug, model.label, name, model.instance, model.driver].join(' ').toLowerCase().includes(term)) group.models.push(model)
  }
  const all = [...groups.values()]
  for (const group of all) if (all.some(other => other !== group && other.name === group.name)) group.label += ' · ' + group.instance
  return all
}

export function ModelsPage({ current }: { current: Status }) {
  if (read(isAddingModel)) return <AddModel/>
  const isBusy = !!read(busy), models = allModels(current), groups = groupsOf(models)
  const only = groups.some(group => group.id === read(provider)) ? read(provider) : ALL
  const shown = groups.filter(group => group.models.length && (only === ALL || only === group.id))
  return (
    <Stack gap="sm">
      <Row justify="between" align="end">
        <Box>
          <Text size="xs" muted>当前翻译模型</Text>
          <Text>{current.model}</Text>
        </Box>
        <Button variant="ghost" size="xs" icon="add" disabled={isBusy} onPress={() => openForm(true)}>添加模型</Button>
      </Row>
      <Input label="搜索翻译模型" labelHidden type="search" placeholder="搜索供应商或模型" value={read(query)} onChange={text => set(query, text)}/>
      <Select label="按供应商筛选" labelHidden value={only} onChange={filterBy}
        options={[{ value: ALL, label: '全部供应商' }, ...groups.map(group => ({ value: group.id, label: group.label }))]}/>
      <Box scroll="y" maxHeight={360} gap="sm">
        {shown.map(group => <ModelGroup key={group.id} group={group} current={current}/>)}
        {!shown.length && <Text size="sm" muted>未找到匹配的模型。</Text>}
      </Box>
      {read(catalogNote) && <Text size="xs" muted>{read(catalogNote)}</Text>}
      <Decision current={current} chosen={models.find(model => model.id === read(selected))}/>
    </Stack>
  )
}

/** The search starts anew, so that a provider never seems to be empty. */
function filterBy(id: string) {
  set(provider, id)
  set(query, '')
}

function ModelGroup({ group, current }: { group: Group; current: Status }) {
  const nameOf = (model: Model) => model.name ?? model.label
  const isCurrent = (model: Model) => isSame(model, currentModel(current))
  const hint = (model: Model) => {
    if (!model.ready) return model.reason ?? '待配置'
    if (model.id === read(selected) && !isCurrent(model)) return '待切换'
    return group.models.some(other => other.id !== model.id && nameOf(other) === nameOf(model)) ? model.slug ?? undefined : undefined
  }
  return (
    <Box gap="xs">
      <Heading level={3}>{`${group.label} · ${group.models.length}`}</Heading>
      <List label={group.label}>
        {group.models.map(model => (
          <ListItem key={model.id} title={nameOf(model)} description={hint(model)} icon={isCurrent(model) ? 'check' : undefined}
            current={read(selected) ? model.id === read(selected) : isCurrent(model)} disabled={!model.ready || !!read(busy)} onPress={() => select(model.id)}/>
        ))}
      </List>
    </Box>
  )
}

function select(id: string) {
  set(selected, id)
  say()
}

function Decision({ current, chosen }: { current: Status; chosen: Model | undefined }) {
  if (!chosen || isSame(chosen, currentModel(current)))
    return (
      <Text size="sm" muted>
        {current.mode === 'off' ? '翻译已关闭，原样收发。' : current.ready ? '仅切换翻译模型，编程模型保持不变。' : '当前模型不可用，请重新选择。'}
      </Text>
    )
  const isExternal = chosen.backend !== 'local', isBusy = !!read(busy)
  const apply = async () => {
    const hasSwitched = await work({ op: 'model', id: chosen.id, allowApi: isExternal, ...chosen.source && { source: chosen.source } })
    if (hasSwitched) resetSearch()
  }
  return (
    <Stack gap="sm">
      {isExternal
        ? <Callout tone="warning"><Text>{`固定测试样例和后续待翻译的正文会发送给 ${chosen.label}，可能产生费用。`}</Text></Callout>
        : <Text size="sm" muted>{`将用两条固定样例测试 ${chosen.label}。`}</Text>}
      <Row justify="end">
        <Button variant="ghost" disabled={isBusy} onPress={() => select('')}>取消</Button>
        <Button variant="solid" tone="accent" disabled={isBusy || !chosen.ready} onPress={apply}>{isExternal ? '允许发送并测试切换' : '测试并切换'}</Button>
      </Row>
    </Stack>
  )
}

function resetSearch() {
  set(selected, '')
  set(query, '')
  set(provider, ALL)
}

function openForm(isOpen: boolean) {
  set(isAddingModel, isOpen)
  say()
}

function AddModel() {
  const isBusy = !!read(busy), values = read(form)
  const field = (name: keyof typeof values) => ({ value: values[name], disabled: isBusy, onChange: (text: string) => set(form, { ...read(form), [name]: text }) })
  const add = async (job: Parameters<typeof work>[0]) => {
    if (!await work(job)) return
    set(isAddingModel, false)
    resetSearch()
  }
  /** The client of Grok Build has a sign-in of its own. If that is missing, LinguaBridge.exe opens the browser for it. */
  const connectGrok = async () => {
    if (!await work({ op: 'connect' })) return
    const found = await plugin.request('catalog', { source: 'client' }).catch(() => [])
    set(grokCatalog, found)
    set(isAddingModel, false)
    resetSearch()
    if (found.length) set(provider, found[0].source + '|' + found[0].instance)
  }
  return (
    <Stack gap="md">
      <Row justify="between">
        <Text weight="medium">添加翻译模型</Text>
        <Button variant="ghost" size="xs" disabled={isBusy} onPress={() => openForm(false)}>返回</Button>
      </Row>
      <Stack gap="xs">
        <Button icon="file" disabled={isBusy} onPress={() => add({ op: 'local-model' })}>选择 GGUF 文件</Button>
        <Text size="xs" muted>本机模型。仅选择可信的模型文件。</Text>
      </Stack>
      <Stack gap="xs">
        <Button disabled={isBusy} onPress={connectGrok}>连接 Grok Build</Button>
        <Text size="xs" muted>使用命令行客户端 cursor-agent。它需要单独登录一次，不能沿用桌面版或 T3 的登录。</Text>
      </Stack>
      <Stack gap="sm">
        <Text weight="medium">兼容 OpenAI 的接口</Text>
        <Input label="接口地址" placeholder="https://…/v1/chat/completions" {...field('url')}/>
        <Input label="模型 ID" {...field('model')}/>
        <Input label="密钥环境变量名" {...field('keyEnv')}/>
        <Text size="xs" muted>填写 LINGUABRIDGE_ 开头的环境变量名，请勿粘贴密钥。本机无密钥接口可留空。添加仅影响翻译，不会在 Orca 中创建供应商。</Text>
        <Button variant="solid" tone="accent" disabled={isBusy}
          onPress={() => add({ op: 'api-model', url: values.url.trim(), model: values.model.trim(), keyEnv: values.keyEnv.trim() })}>确认接口并测试</Button>
      </Stack>
    </Stack>
  )
}
