// The two languages at the top of the panel, and the list to choose them from.
import { el, group, input, note, warning } from './dialog.js'
import { api } from './state.js'

const HINTS = {
  myLanguage: { caption: '我的语言', title: '输入使用的语言，也是回复显示的语言', list: '选择输入和阅读回复的语言' },
  aiLanguage: { caption: '发给 AI', title: '提问将翻译成这种语言后再发送', list: '选择发送给 AI 的语言' }
}

export class LanguageBar {
  constructor(panel) {
    this.panel = panel
    this.node = group('cb-route', '翻译语言')
    this.side = null // the side whose list is open
  }

  get isOpen() { return this.side !== null }
  set isOpen(value) { if (!value) this.side = null }

  // ---- the bar

  render() {
    const { panel, node } = this
    node.hidden = !panel.isOnline || !panel.status.languages?.length || panel.page === 'source' || panel.pages.models.isAdding
    node.replaceChildren()
    if (node.hidden) {
      this.side = null
      return
    }
    node.append(this.sideButton('myLanguage'), this.swapButton(), this.sideButton('aiLanguage'))
    const { languages, myLanguage, aiLanguage, modelId } = panel.status
    const unreliable = languages.filter(({ code, isUnreliable }) => isUnreliable && (code === myLanguage || code === aiLanguage))
    if (!this.isOpen && modelId === 'default' && unreliable.length)
      node.append(warning('本机模型翻译' + unreliable.map(({ name }) => name).join('、') + '时可能偏离原意，建议先预览或切换模型。'))
  }

  sideButton(side) {
    const { caption, title } = HINTS[side]
    const name = this.panel.languageName(this.panel.status[side])
    const node = this.panel.button('', () => {
      if (this.side === side) return this.close()
      this.side = side
      this.panel.say()
      this.panel.render()
    }, 'cb-side')
    node.dataset.side = side
    node.setAttribute('aria-label', caption + '，当前为' + name)
    node.setAttribute('aria-expanded', String(this.side === side))
    node.title = name + ' · ' + title
    node.append(el('span', 'cb-side-caption', caption), el('span', 'cb-language-name', name), el('span', 'cb-chevron'))
    return node
  }

  swapButton() {
    const node = this.panel.button('', () => this.swap(), 'cb-swap')
    node.dataset.side = 'swap'
    node.title = '互换语言'
    node.setAttribute('aria-label', '互换语言')
    const icon = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
    icon.setAttribute('viewBox', '0 0 24 24')
    icon.setAttribute('aria-hidden', 'true')
    const path = document.createElementNS(icon.namespaceURI, 'path')
    path.setAttribute('d', 'M3 7h17l-4-4M21 17H4l4 4')
    icon.append(path)
    node.append(icon)
    return node
  }

  close() {
    const { side } = this
    this.side = null
    this.panel.say()
    this.panel.render()
    this.focus(side)
  }

  focus(side) {
    requestAnimationFrame(() => this.node.querySelector(`[data-side="${side}"]`)?.focus({ preventScroll: true }))
  }

  swap() { return this.choose(this.panel.status.aiLanguage, this.panel.status.myLanguage) }

  choose(mine, ai) {
    const { panel } = this
    if (mine === panel.status.myLanguage && ai === panel.status.aiLanguage) return this.close()
    return panel.run('正在保存语言…', async () => {
      const side = this.side || 'swap'
      panel.accept(await api({ op: 'languages', pair: panel.pair, myLanguage: mine, aiLanguage: ai }))
      panel.pages.preview.forget()
      this.side = null
      panel.render()
      panel.say(panel.isEnabled
        ? `下条消息发给 AI 时使用${panel.languageName(ai)}，回复显示为${panel.languageName(mine)}。`
        : '语言已保存。翻译仍处于关闭状态。')
      this.focus(side)
    })
  }

  // ---- the list

  renderList(body) {
    const { panel, side } = this
    const { myLanguage, aiLanguage } = panel.status
    const hint = HINTS[side].list
    const current = panel.status[side], other = side === 'myLanguage' ? aiLanguage : myLanguage
    const select = code => code === other ? this.swap() : side === 'myLanguage' ? this.choose(code, aiLanguage) : this.choose(myLanguage, code)

    const head = el('div', 'cb-choice-head')
    head.append(el('strong', '', hint), panel.button('返回', () => this.close(), 'cb-link'))
    const search = input('搜索语言', '搜索语言、原名或代码')
    search.type = 'search'
    const list = group('cb-languages', hint)
    const foot = el('div', 'cb-choice-foot')
    const count = note('')
    foot.append(count)
    if (panel.pair !== 'zh:en') foot.append(panel.button('恢复中英默认', () => this.choose('zh', 'en'), 'cb-link'))
    body.append(head, search, list, foot)

    const filter = () => {
      const term = fold(search.value)
      const matches = this.index().filter(language => language.keywords.includes(term))
      if (term) matches.sort((a, b) => (b.code.toLowerCase() === term) - (a.code.toLowerCase() === term))
      list.replaceChildren(...matches.map(language => this.choice(language, current, other, select)))
      if (!matches.length) list.append(note('没有匹配的语言，试试其他名称或语言代码。'))
      count.textContent = matches.length + ' 种语言'
      list.scrollTop = 0
    }
    search.oninput = filter
    search.onkeydown = event => {
      if (event.isComposing || !['ArrowDown', 'Enter', 'Escape'].includes(event.key)) return
      event.preventDefault()
      if (event.key === 'Escape') this.close()
      else if (event.key === 'Enter') list.querySelector('button')?.click()
      else list.querySelector('button')?.focus()
    }
    list.onkeydown = event => {
      if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return
      event.preventDefault()
      const choice = event.target.closest('button')
      if (event.key === 'ArrowUp') (choice?.previousElementSibling || search).focus()
      else choice?.nextElementSibling?.focus()
    }
    filter()
    search.focus({ preventScroll: true })
  }

  choice({ code, name, native }, current, other, select) {
    const node = this.panel.button('', () => select(code), 'cb-choice')
    node.dataset.code = code
    node.setAttribute('aria-pressed', String(code === current))
    const local = el('span', 'cb-native', native !== name && code !== 'zh' ? native : '')
    local.dir = 'auto'
    node.append(el('span', 'cb-choice-name', name), local, el('span', 'cb-code', code))
    if (code === current) node.append(el('span', 'cb-tick', '✓'))
    if (code === other) {
      node.title = '互换两种语言'
      node.append(el('span', 'cb-exchange', '互换'))
    }
    return node
  }

  /** Every language with its own name and all the words it can be found by. */
  index() {
    return this.languageIndex ??= this.panel.status.languages.map(({ code, name, tag = code, aliases }) => {
      const native = displayName(tag), english = displayName(tag, 'en')
      return { code, name, native, keywords: fold([name, code, native, english, aliases].join(' ')) }
    })
  }
}

function displayName(tag, inLanguage = tag) {
  try { return new Intl.DisplayNames([inLanguage], { type: 'language', fallback: 'none' }).of(tag) || '' }
  catch { return '' } // T3 can ship a browser with fewer languages.
}

/** Makes a search ignore case and accents. */
const fold = text => text.normalize('NFKD').replace(/\p{M}/gu, '').toLowerCase().trim()
