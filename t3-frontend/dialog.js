// Building blocks for the dialogs. Text from chats, models and the service is only ever set as text, never as HTML.

export function el(tag, className, text) {
  const node = document.createElement(tag)
  if (className) node.className = className
  if (text !== undefined) node.textContent = text
  return node
}

export function button(label, className, onClick) {
  const node = el('button', className, label)
  node.type = 'button'
  node.onclick = onClick
  return node
}

export const note = text => el('p', 'cb-muted', text)
export const warning = text => el('p', 'cb-warning', text)

export function input(label, placeholder, value = '', tag = 'input') {
  const box = el(tag, 'cb-input')
  box.placeholder = placeholder
  box.setAttribute('aria-label', label)
  box.value = value
  box.spellcheck = false
  box.autocomplete = 'off'
  return box
}

export function group(className, label) {
  const node = el('div', className)
  node.setAttribute('role', 'group')
  node.setAttribute('aria-label', label)
  return node
}

export function toolbar(...controls) {
  const line = el('div', 'cb-toolbar')
  line.append(...controls)
  return line
}

/** A line with a title on the left and a control on the right. */
export function row(title, control, description) {
  const line = el('div', 'cb-line')
  const label = el('div', 'cb-field')
  label.append(el('span', '', title))
  if (description) label.append(note(description))
  line.append(label, control)
  return line
}

/** A short message above the composer that disappears by itself. */
export function notice(message) {
  const node = el('div', 'cb-notice', message)
  node.setAttribute('role', 'alert')
  document.body.append(node)
  setTimeout(() => node.remove(), 6500)
}

/** An empty dialog with a close button. A click beside it closes it as well. */
export function sheet(label) {
  const dialog = el('dialog', 'cb-sheet')
  dialog.setAttribute('aria-label', label)
  const close = button('×', 'cb-close', () => dialog.close())
  close.setAttribute('aria-label', '关闭')
  dialog.append(close)
  dialog.addEventListener('close', () => dialog.remove(), { once: true })
  dialog.addEventListener('click', event => {
    if (event.target !== dialog) return
    const { left, right, top, bottom } = dialog.getBoundingClientRect()
    if (event.clientX < left || event.clientX > right || event.clientY < top || event.clientY > bottom) dialog.close()
  })
  document.body.append(dialog)
  return dialog
}

/** Shows a text exactly as it is, with a button that copies it. */
export function section(parent, title, content) {
  const block = el('section', 'cb-section')
  const heading = el('div', 'cb-heading')
  const copy = button('复制', 'cb-copy', async () => {
    try {
      await navigator.clipboard.writeText(content)
      copy.textContent = '已复制'
    } catch { copy.textContent = '请手动复制' }
    setTimeout(() => { copy.textContent = '复制' }, 1800)
  })
  copy.setAttribute('aria-label', '复制' + title)
  heading.append(el('h2', '', title), copy)
  const text = el('pre', 'cb-text', content)
  text.dir = 'auto'
  text.tabIndex = 0
  block.append(heading, text)
  parent.append(block)
}
