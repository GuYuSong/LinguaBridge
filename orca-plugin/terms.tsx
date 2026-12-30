// The glossary of the two chosen languages.
import { atom, Button, plugin, read, Row, set, Stack, Text, Textarea } from 'orca'
import type { Status } from './protocol'
import { busy, languageName, pairOf, run, say, status } from './state'

/** Text that is not saved yet, by language pair. It also survives a look at another panel. */
const drafts = atom<Record<string, string>>('terms', {}, { persist: 'plugin' })

function setDraft(pair: string, text: string | null) {
  const { [pair]: _, ...others } = read(drafts)
  set(drafts, text === null ? others : { ...others, [pair]: text })
}

function save(current: Status, text: string, format: string) {
  const glossary: Record<string, string> = Object.create(null)
  for (const [index, line] of text.split('\n').entries()) {
    if (!line.trim()) continue
    const separator = line.indexOf('=')
    const left = line.slice(0, separator).trim(), right = line.slice(separator + 1).trim()
    if (separator < 1 || !left || !right || Object.hasOwn(glossary, left))
      return say(`请检查第 ${index + 1} 行，使用「${format}」，左侧术语不能重复。`, true)
    glossary[left] = right
  }
  return run('正在保存…', async () => {
    set(status, await plugin.request('settings', { changes: { glossary }, pair: pairOf(current) }))
    setDraft(current.glossaryPair, null)
    say('已保存。')
  })
}

export function TermsPage({ current }: { current: Status }) {
  const { glossary, glossaryPair } = current, isBusy = !!read(busy)
  const format = glossaryPair.split(':').map(code => languageName(current, code)).join(' = ')
  const draft = read(drafts)[glossaryPair]
  const text = draft ?? Object.entries(glossary).map(([left, right]) => left + ' = ' + right).join('\n')
  return (
    <Stack gap="sm">
      <Textarea label={format} rows={10} value={text} onChange={text => setDraft(glossaryPair, text)}/>
      <Text size="sm" muted>每行一对，仅用于当前两种语言，互换后仍然生效。</Text>
      <Row>
        <Button disabled={isBusy} onPress={() => save(current, text, format)}>保存术语</Button>
        {draft !== undefined && <Button variant="ghost" disabled={isBusy} onPress={() => setDraft(glossaryPair, null)}>撤销编辑</Button>}
      </Row>
    </Stack>
  )
}
