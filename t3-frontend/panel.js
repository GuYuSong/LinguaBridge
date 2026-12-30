// The 文/A panel: one dialog for the button in the composer and for the symbols below the messages.
import { button, el, note, sheet, toolbar } from './dialog.js'
import { LanguageBar } from './panel-languages.js'
import { ModelsPage } from './panel-models.js'
import { MorePage, OriginalPage, PreviewPage, TermsPage } from './panel-pages.js'
import { onProvidersChange } from './providers.js'
import { api, changeMode, getStatus, refresh, updateStatus } from './state.js'

const PAGES = [['models', '模型', ModelsPage], ['source', '原文', OriginalPage], ['preview', '预览', PreviewPage],
  ['terms', '术语', TermsPage], ['more', '更多', MorePage]]

/** Opens the panel. recent() returns the original to show on the page 原文, or null. */
export function openPanel(recent, page) { new Panel(recent, page).open() }

class Panel {
  constructor(recent, page) {
    this.recent = recent
    this.page = page
    this.status = getStatus()
    this.isBusy = false

    this.dialog = sheet(page === 'source' ? '原文' : '翻译设置')
    this.stateLabel = el('span', 'cb-state')
    this.toggle = this.switch('启用翻译', () => this.toggleTranslation())
    this.languages = new LanguageBar(this)
    this.tabs = el('nav', 'cb-tabs')
    this.tabs.setAttribute('aria-label', '翻译功能')
    this.body = el('div', 'cb-body')
    this.message = el('div', 'cb-status')
    this.message.setAttribute('role', 'status')
    this.pages = {}
    for (const [key, label, Page] of PAGES) {
      this.pages[key] = new Page(this)
      const tab = this.button(label, () => this.show(key), 'cb-tab')
      tab.dataset.page = key
      this.tabs.append(tab)
    }
    const header = el('div', 'cb-top')
    header.append(el('h2', 'cb-title', 'LinguaBridge（译桥）'), this.stateLabel, this.toggle)
    this.dialog.append(header, this.languages.node, this.tabs, this.body, this.message)
  }

  open() {
    const { models } = this.pages
    const unsubscribe = onProvidersChange(() => models.loadCatalog())
    this.dialog.addEventListener('close', () => {
      models.cancelCatalog()
      unsubscribe()
    }, { once: true })
    // Escape first leaves the language list.
    this.dialog.addEventListener('cancel', event => {
      if (!this.languages.isOpen) return
      event.preventDefault()
      if (!this.isBusy) this.languages.close()
    })
    this.render()
    this.dialog.showModal()
    if (this.page === 'source' && this.isOnline) models.loadCatalog()
    else this.load()
  }

  // ---- state

  get isEnabled() { return this.status?.mode === 'zh' }
  get isOnline() { return !!this.status && !this.status.disconnected }
  get pair() { return this.status.myLanguage + ':' + this.status.aiLanguage }
  get isExternal() { return this.status.models.find(model => model.id === this.status.modelId)?.backend !== 'local' }

  languageName(code) { return this.status?.languages?.find(language => language.code === code)?.name || code }

  use(status) {
    this.status = status
    this.pages.models.selected = status?.modelId
  }

  /** Takes over the status that the service returns after every change. */
  accept(status) {
    this.use(updateStatus(status))
    this.renderHeader()
  }

  load() {
    return this.run('正在读取本机设置…', async () => {
      try { this.use(await refresh()) }
      catch (error) {
        this.status = getStatus()
        this.render()
        throw error
      }
      this.say()
      this.render()
      await this.pages.models.loadCatalog()
    })
  }

  save(changes) {
    return this.run('正在保存…', async () => {
      this.accept(await api({ op: 'settings', changes, ...changes.glossary && { pair: this.pair } }))
      if (changes.glossary) this.pages.terms.discardDraft()
      this.render()
      this.say('已保存。')
    })
  }

  toggleTranslation() {
    const turnOn = this.status?.mode === 'off'
    return this.run(turnOn ? '正在连接本机服务…' : '正在关闭…', async () => {
      this.use(await changeMode(turnOn))
      this.languages.isOpen = false
      if (!turnOn) {
        this.page = 'models'
        this.pages.models.isAdding = false
        this.pages.preview.forget()
      }
      this.render()
      this.say(this.status.paused ? '已在本机关闭，恢复连接后会同步到 Orca。' : turnOn ? '翻译已开启。' : '翻译已关闭，消息将原样收发。')
      if (turnOn) this.pages.models.loadCatalog()
    })
  }

  // ---- actions

  /** Runs one action at a time. Meanwhile the panel is locked, and the status line tells what is going on. */
  async run(progress, action) {
    if (this.isBusy) return
    this.lock(true)
    this.say(progress)
    try { await action() }
    catch (error) { this.say(error.message || '操作未完成', true) }
    finally { this.lock(false) }
  }

  lock(isBusy) {
    this.isBusy = isBusy
    if (isBusy) this.dialog.setAttribute('aria-busy', 'true')
    else this.dialog.removeAttribute('aria-busy')
    this.body.inert = this.tabs.inert = this.languages.node.inert = this.toggle.disabled = isBusy
  }

  say(text = '', isError = false) {
    this.message.classList.toggle('cb-err', isError)
    this.message.textContent = text
  }

  /** A button that does nothing while an action is running. */
  button(label, action, className = 'cb-button') {
    return button(label, className, event => {
      event.preventDefault()
      if (!this.isBusy) action()
    })
  }

  switch(label, action) {
    const node = this.button('', action, 'cb-switch')
    node.setAttribute('role', 'switch')
    node.setAttribute('aria-label', label)
    return node
  }

  // ---- display

  show(page) {
    this.page = page
    this.pages.models.isAdding = false
    this.say()
    this.render()
  }

  renderHeader() {
    const isOn = this.status?.mode !== 'off'
    this.toggle.setAttribute('aria-checked', String(isOn))
    this.stateLabel.textContent = !isOn ? '已关闭' : this.isOnline ? '已开启' : '未连接'
    for (const tab of this.tabs.children) tab.setAttribute('aria-pressed', String(tab.dataset.page === this.page))
    this.dialog.classList.toggle('cb-reading', this.page === 'source')
  }

  render() {
    this.renderHeader()
    this.languages.render()
    this.tabs.hidden = this.languages.isOpen
    this.body.replaceChildren()
    this.body.scrollTop = 0
    if (this.languages.isOpen) this.languages.renderList(this.body)
    else if (this.page === 'source' || this.isOnline) this.pages[this.page].render(this.body)
    else
      this.body.append(note(this.status?.mode === 'off' ? '已关闭翻译，原样收发。' : '翻译服务尚未连接。可关闭翻译直接收发。'),
        toolbar(this.button('重新连接', () => this.load())))
  }
}
