// Choosing the model that translates. The model that programs is chosen in T3 and never changes here.
import { el, group, input, note, row, toolbar, warning } from './dialog.js'
import { getProviders } from './providers.js'
import { api } from './state.js'

/** Whether both are the same model of the same account. T3 and Orca can each have it in their list. */
const isSame = (one, other) => one.id === other?.id || !!one.account && one.account === other?.account

export class ModelsPage {
  constructor(panel) {
    this.panel = panel
    this.selected = panel.status?.modelId
    this.isAdding = false
    this.catalog = [] // models of the providers in T3
    this.orca = [] // models that Orca has listed last
    this.grok = [] // models that Grok Build has listed when it was connected
    this.request = 0
    this.query = ''
    this.source = '' // the provider the list is limited to
  }

  // ---- models of the providers in T3 and Orca

  async loadCatalog() {
    const { panel } = this
    const request = ++this.request
    if (!panel.isOnline) return
    const providers = getProviders()
    try {
      const lists = await Promise.all([providers.length ? api({ op: 'catalog', providers }) : [],
        api({ op: 'catalog', source: 'orca', stored: true }), api({ op: 'catalog', source: 'client' })])
      if (request !== this.request || !panel.dialog.isConnected) return
      ;[this.catalog, this.orca, this.grok] = lists
      if (panel.page === 'models' && !this.isAdding && !panel.languages.isOpen) this.update()
    } catch (error) {
      if (panel.page === 'models' && request === this.request) panel.say(error.message, true)
    }
  }

  cancelCatalog() { this.request++ }

  /** Orca asks every client for its models, so this only happens when the user wants it. */
  askOrca() {
    return this.panel.run('正在读取 Orca 的模型，可能需要半分钟…', async () => {
      this.orca = await api({ op: 'catalog', source: 'orca' })
      this.panel.render()
      this.panel.say('已读取 Orca 的模型。')
    })
  }

  /** The client of Grok Build has a sign-in of its own. If that is missing, the service opens the browser for it. */
  connectGrok() {
    return this.panel.run('正在连接 Grok Build。尚未登录时会打开浏览器，请在 3 分钟内完成登录…', async () => {
      this.grok = await api({ op: 'connect' })
      this.isAdding = false
      this.query = ''
      this.source = this.grok[0].source + '|' + this.grok[0].instance
      this.panel.render()
      this.panel.say('已连接 Grok Build，请选择翻译模型。')
    })
  }

  get current() { return this.panel.status.models.find(model => model.id === this.panel.status.modelId) }

  /**
   * All models to choose from. Of those in Grok Build and Orca, these are the ones that T3 does not have itself. The
   * current one stays listed even if its provider no longer offers it.
   */
  models() {
    const { current } = this
    const all = [...this.panel.status.models.filter(model => !model.source), ...this.catalog]
    for (const list of [this.grok, this.orca])
      all.push(...list.filter(model => model.ready && !all.some(other => other.ready && isSame(model, other))))
    if (current?.source && !all.some(model => isSame(model, current)))
      all.push({ ...current, ready: false, reason: current.reason || (current.source === 'orca' ? '来自 Orca' : '当前列表未提供此模型') })
    return all
  }

  /** The models by provider, reduced to those that match the search. Two instances of one provider are listed separately. */
  groups(models) {
    const term = this.query.trim().toLowerCase()
    const groups = new Map()
    for (const model of models) {
      const name = model.provider ? model.provider + (model.source === 'orca' ? '（Orca）' : '') : model.backend === 'local' ? '本机' : '自定义接口'
      const id = model.instance ? model.source + '|' + model.instance : name
      if (!groups.has(id)) groups.set(id, { id, name, instance: model.instance, models: [] })
      if (!term || [model.slug, model.label, name, model.instance, model.driver].join(' ').toLowerCase().includes(term))
        groups.get(id).models.push(model)
    }
    const all = [...groups.values()]
    for (const entry of all)
      entry.label = entry.name + (all.filter(other => other.name === entry.name).length > 1 ? ' · ' + entry.instance : '')
    return all
  }

  // ---- display

  render(body) {
    if (this.isAdding) return this.renderAdd(body)
    const { panel } = this
    const current = el('div', 'cb-field')
    current.append(note('当前翻译模型'), el('span', '', panel.status.model))
    const summary = el('div', 'cb-summary')
    summary.append(current, panel.button('添加模型', () => this.toggleAdd(true), 'cb-link'))
    this.search = input('搜索翻译模型', '搜索供应商或模型', this.query)
    this.search.type = 'search'
    this.search.oninput = () => {
      this.query = this.search.value
      this.update(true)
    }
    this.filters = group('cb-filters', '按供应商筛选')
    this.list = group('cb-models', '翻译模型')
    this.decision = el('div', 'cb-decision')
    body.append(summary, this.search, this.filters, this.list, this.decision)
    this.update()
  }

  toggleAdd(isAdding) {
    this.isAdding = isAdding
    this.panel.render()
    this.panel.say()
  }

  /** Draws the list again. It keeps its scroll position unless other models are shown. */
  update(isOtherList = false) {
    if (!this.list?.isConnected || !this.panel.status?.models) return
    const scrollTop = isOtherList ? 0 : this.list.scrollTop
    const models = this.models(), groups = this.groups(models)
    if (!groups.some(entry => entry.id === this.source)) this.source = ''
    this.filters.replaceChildren(this.filter('', '全部'), ...groups.map(entry => this.filter(entry.id, entry.label)))
    if (this.panel.status.hasOrca) this.filters.append(this.panel.button(this.orca.length ? '刷新 Orca 的模型' : '读取 Orca 的模型', () => this.askOrca(), 'cb-link'))
    this.list.replaceChildren(...groups.filter(entry => entry.models.length && (!this.source || this.source === entry.id)).flatMap(entry => {
      const title = el('div', 'cb-group')
      title.append(el('span', '', entry.label), el('span', '', String(entry.models.length)))
      return [title, ...entry.models.map(model => this.option(model, entry.models))]
    }))
    if (!this.list.childElementCount) this.list.append(note('未找到匹配的模型。'))
    this.list.scrollTop = scrollTop
    this.renderDecision(models.find(model => model.id === this.selected))
  }

  filter(id, label) {
    const node = this.panel.button(label, () => {
      this.source = id
      this.query = this.search.value = ''
      this.update(true)
      this.filters.querySelector('[aria-pressed=true]')?.focus({ preventScroll: true })
    }, 'cb-filter')
    node.title = label
    node.setAttribute('aria-pressed', String(this.source === id))
    return node
  }

  option(model, siblings) {
    const isCurrent = isSame(model, this.current)
    const isSelected = model.id === this.selected || isCurrent && this.selected === this.panel.status.modelId
    const node = this.panel.button('', () => {
      this.select(model.id)
      this.list.querySelector('[aria-pressed="true"]')?.focus({ preventScroll: true })
    }, 'cb-model')
    node.dataset.id = model.id
    node.disabled = !model.ready
    node.title = [model.provider, model.slug, model.reason].filter(Boolean).join(' · ')
    node.setAttribute('aria-pressed', String(isSelected))
    const caption = el('div', 'cb-caption')
    const name = model.name || model.label
    caption.append(el('span', '', name))
    if (!model.ready) caption.append(note(model.reason || '待配置'))
    else if (siblings.some(other => other.id !== model.id && other.name === name)) caption.append(note(model.slug))
    node.append(caption)
    if (isCurrent) {
      node.setAttribute('aria-current', 'true')
      node.append(el('span', 'cb-tick', '✓'))
    } else if (isSelected) node.append(el('span', 'cb-pending', '待切换'))
    return node
  }

  select(id) {
    this.selected = id
    this.panel.say()
    this.update()
  }

  renderDecision(chosen) {
    const { panel, decision } = this
    decision.replaceChildren()
    if (!chosen || isSame(chosen, this.current)) {
      decision.append(note(!panel.isEnabled ? '翻译已关闭，原样收发。'
        : panel.status.ready ? '仅切换翻译模型，编程模型保持不变。' : '当前模型不可用，请重新选择。'))
      return
    }
    const isExternal = chosen.backend !== 'local'
    const apply = panel.button(isExternal ? '允许发送并测试切换' : '测试并切换', () => this.activate({
      op: 'model', id: chosen.id, allowApi: isExternal, ...chosen.source && (chosen.source === 't3' ? { providers: getProviders() } : { source: chosen.source })
    }))
    apply.disabled = !chosen.ready
    decision.append(
      isExternal ? warning('固定测试样例和后续待翻译的正文会发送给 ' + chosen.label + '，可能产生费用。') : note('将用两条固定样例测试 ' + chosen.label + '。'),
      toolbar(panel.button('取消', () => this.select(panel.status.modelId), 'cb-link'), apply))
  }

  renderAdd(body) {
    const { panel } = this
    const url = input('接口地址', 'https://…/v1/chat/completions')
    const model = input('模型 ID', '模型 ID')
    const key = input('密钥环境变量名', '密钥环境变量名', 'LINGUABRIDGE_API_KEY')
    const form = el('div', 'cb-stack')
    form.append(el('h2', '', '兼容 OpenAI 的接口'), url, model, key,
      note('填写 LINGUABRIDGE_ 开头的环境变量名，请勿粘贴密钥。本机无密钥接口可留空。'),
      note('添加仅影响翻译，不会在 T3 中创建供应商。'),
      toolbar(panel.button('确认接口并测试', () => this.activate({
        op: 'api-model', url: url.value.trim(), model: model.value.trim(), keyEnv: key.value.trim()
      }))))
    body.append(row('添加翻译模型', panel.button('返回', () => this.toggleAdd(false), 'cb-link')),
      row('本机模型', panel.button('选择 GGUF 文件', () => this.activate({ op: 'local-model' }), 'cb-copy'), '仅选择可信的模型文件。'),
      row('Grok Build', panel.button('连接', () => this.connectGrok(), 'cb-copy'),
        '使用命令行客户端 cursor-agent。它需要单独登录一次，不能沿用桌面版或 T3 的登录。'), form)
  }

  /** The service tests the model in both directions and only then switches to it. */
  activate(command) {
    const { panel } = this
    return panel.run(command.op === 'local-model' ? '请选择本机模型，随后进行双向自检…' : '正在测试所选语言的双向翻译…', async () => {
      panel.accept(await api(command))
      panel.pages.preview.forget()
      this.isAdding = false
      this.query = this.source = ''
      panel.render()
      panel.say('已切换到 ' + panel.status.model + '。')
    })
  }
}
