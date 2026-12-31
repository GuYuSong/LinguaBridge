// The smaller pages of the panel: originals, preview, glossary, and settings.
import { el, input, note, row, section, toolbar, warning } from './dialog.js'
import { forgetAll } from './messages.js'
import { api } from './state.js'

export class OriginalPage {
  constructor(panel) { this.panel = panel }

  render(body) {
    const { panel } = this
    const original = panel.isEnabled ? panel.recent() : null
    if (!original) {
      body.append(note(panel.isEnabled ? '当前会话还没有可查看的回复。' : '翻译已关闭，消息按原文显示。'))
      return
    }
    const { question, sent, inquiry } = original
    if (question) section(body, '原文', question)
    else if (question === null) body.append(note('没有保存这条提问的原文。'))
    if (sent) section(body, '发给 AI', sent)
    if (original.original) section(body, 'AI 回复', original.original)
    if (inquiry) section(body, 'AI 提问', inquiry)
    if (original.warning) body.append(warning((inquiry ? 'AI 提问未完全翻译。' : 'AI 回复未翻译。') + original.warning))
  }
}

export class PreviewPage {
  constructor(panel) {
    this.panel = panel
    this.sample = this.translation = ''
  }

  /** The last result no longer fits after a change of language or model. */
  forget() { this.translation = '' }

  render(body) {
    const { panel } = this
    const { myLanguage, aiLanguage, model } = panel.status
    const text = input('待翻译文本', '在这里输入测试内容', this.sample, 'textarea')
    text.dir = 'auto'
    text.maxLength = 4000
    text.rows = 5
    text.oninput = () => {
      this.sample = text.value
      this.forget()
      this.result.replaceChildren()
    }
    this.result = el('div', 'cb-result')
    if (this.translation) section(this.result, '译文', this.translation)
    const actions = toolbar(panel.button('译成' + panel.languageName(myLanguage), () => this.translate(myLanguage), 'cb-copy'),
      panel.button('译成' + panel.languageName(aiLanguage), () => this.translate(aiLanguage)))
    actions.classList.add('cb-preview-actions')
    body.append(note(panel.isExternal ? '预览会将此处的内容发送给 ' + model + '，可能产生费用。' : '预览仅使用本机模型，不会发送到会话。'),
      text, actions, this.result)
  }

  translate(target) {
    const { panel, sample } = this
    if (!sample.trim()) return panel.say('请输入预览内容。', true)
    return panel.run('正在翻译…', async () => {
      const { text } = await api({ op: 'preview', text: sample, target, pair: panel.pair, modelId: panel.status.modelId })
      this.translation = text
      this.result.replaceChildren()
      section(this.result, '译文', text)
      panel.say()
    })
  }
}

export class TermsPage {
  constructor(panel) {
    this.panel = panel
    this.drafts = new Map() // language pair -> text that is not saved yet
  }

  discardDraft() { this.drafts.delete(this.panel.status.glossaryPair) }

  render(body) {
    const { panel, drafts } = this
    const { glossary, glossaryPair } = panel.status
    const format = glossaryPair.split(':').map(code => panel.languageName(code)).join(' = ')
    const saved = Object.entries(glossary).map(([left, right]) => left + ' = ' + right).join('\n')
    const box = input('术语表', format, drafts.get(glossaryPair) ?? saved, 'textarea')
    box.rows = 9
    box.oninput = () => drafts.set(glossaryPair, box.value)
    body.append(el('strong', '', format), note('每行一对，仅用于当前两种语言，互换后仍然生效。'), box,
      toolbar(panel.button('保存术语', () => this.save(box.value, format))))
  }

  save(text, format) {
    const glossary = Object.create(null)
    for (const [index, line] of text.split('\n').entries()) {
      if (!line.trim()) continue
      const separator = line.indexOf('=')
      const left = line.slice(0, separator).trim(), right = line.slice(separator + 1).trim()
      if (separator < 1 || !left || !right || Object.hasOwn(glossary, left))
        return this.panel.say(`请检查第 ${index + 1} 行，使用「${format}」，左侧术语不能重复。`, true)
      glossary[left] = right
    }
    return this.panel.save({ glossary })
  }
}

export class MorePage {
  constructor(panel) { this.panel = panel }

  render(body) {
    const { panel } = this
    const { status } = panel
    const check = panel.button(panel.isExternal ? '发送样例并自检' : '双向自检', () => panel.run('正在测试两个翻译方向…', async () => {
      const { ms } = await api({ op: 'doctor' })
      panel.say(`自检通过 · ${(ms / 1000).toFixed(1)} 秒`)
    }), 'cb-copy')
    body.append(this.setting('翻译进度消息', 'progress'), this.setting('消息旁的文/A 图标', 'originals'),
      this.setting('加密缓存译文', 'cache', '译文在本机保留 7 天，你的原文永久保留。关闭后两者都不再保存。'), toolbar(this.clearButton()),
      this.serviceDetails(), this.orcaDetails(),
      row('翻译自检', check, panel.isExternal ? '固定样例将发送到 ' + status.model + '，可能产生费用。' : '使用两条固定样例。'))
  }

  setting(label, key, description) {
    const { panel } = this
    const isOn = !!panel.status[key]
    const node = panel.switch(label, () => panel.save({ [key]: !isOn }))
    node.setAttribute('aria-checked', String(isOn))
    return row(label, node, description)
  }

  /** A button that has to be pressed twice. */
  confirmed(label, className, confirmLabel, consequence, action) {
    let isArmed = false
    const node = this.panel.button(label, () => {
      if (isArmed) return action()
      isArmed = true
      node.textContent = confirmLabel
      this.panel.say(consequence)
    }, className)
    return node
  }

  clearButton() {
    const { panel } = this
    return this.confirmed('清空缓存', 'cb-link', '确认清空', '仅清空本机译文，你的原文和聊天记录都会保留。', () => panel.run('正在清理…', async () => {
      panel.accept(await api({ op: 'clear', confirmed: true }))
      forgetAll()
      panel.render()
      panel.say('本机译文缓存已清空。')
    }))
  }

  serviceDetails() {
    const { panel } = this
    const { status } = panel
    const idle = input('模型空闲释放秒数', '秒', String(status.idle))
    idle.type = 'number'
    idle.min = 10
    idle.max = 3600
    const connect = !status.connected
    const startup = this.confirmed(connect ? '接入自动启动' : '还原启动命令', 'cb-copy', connect ? '确认接入' : '确认还原',
      connect ? '将通过已启用的 Codex 命令启动本机服务，重启 T3 生效。' : '还原原版 Codex 命令后，T3 将不再自动启动翻译服务。',
      () => panel.run('正在保存…', async () => {
        panel.accept(await api({ op: 'startup', on: connect }))
        panel.render()
        panel.say(connect && !panel.status.autoStart ? '未找到适用的原版 Codex 命令。' : '已保存，重启 T3 生效。')
      }))
    return details('服务与启动',
      row('本机服务', panel.button('重新连接', () => panel.load(), 'cb-copy'), 'LinguaBridge ' + status.version),
      row('随 T3 启动', startup, status.autoStart ? '已接入' : '未接入'),
      row('空闲释放模型', toolbar(idle, panel.button('保存', () => this.saveIdle(Number(idle.value)), 'cb-copy')), '10 到 3600 秒'))
  }

  saveIdle(seconds) {
    if (!Number.isInteger(seconds) || seconds < 10 || seconds > 3600) return this.panel.say('请输入 10 到 3600 之间的整数。', true)
    return this.panel.save({ idle: seconds })
  }

  orcaDetails() {
    const { panel } = this
    const list = el('div')
    const node = details('Orca 接入', note('可复制到 Orca 对应工具的 Command，保留原有启动参数。'), list)
    const show = agents => list.replaceChildren(...agents.map(agent => row(agent.label, toolbar(
      panel.button('选择程序', () => configure(agent, false), 'cb-link'),
      panel.button('自动查找', () => configure(agent, true), 'cb-link'),
      panel.button('复制命令', () => copy(agent), 'cb-copy')), agent.available ? '已找到' : '未配置')))
    const configure = (agent, reset) => panel.run(reset ? '正在恢复自动查找…' : '请在打开的窗口中选择原版程序…', async () => {
      show(await api({ op: 'agent', id: agent.id, reset }))
      panel.say('已保存，新开的 Orca 会话生效。')
    })
    const copy = async agent => {
      try {
        await navigator.clipboard.writeText(agent.command)
        panel.say('已复制 ' + agent.label + ' 命令。')
      } catch { panel.say(agent.command) }
    }
    node.ontoggle = async () => {
      if (!node.open) return
      try { show(await api({ op: 'agents' })) }
      catch (error) { panel.say(error.message, true) }
    }
    return node
  }
}

function details(title, ...content) {
  const node = el('details', 'cb-expand')
  node.append(el('summary', '', title), ...content)
  return node
}
