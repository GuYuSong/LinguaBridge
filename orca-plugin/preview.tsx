// Translating a sample, without sending anything to a chat.
import { atom, Button, plugin, read, Row, set, Stack, Text, Textarea } from 'orca'
import type { Status } from './protocol'
import { Section } from './section'
import { busy, isExternal, languageName, pairOf, run, say } from './state'

const sample = atom('')
/** The last result. It no longer counts after a change of text, language or model. */
const result = atom({ text: '', of: '' })

const contextOf = (current: Status) => JSON.stringify([read(sample), pairOf(current), current.modelId])

function translate(current: Status, target: string) {
  const text = read(sample), of = contextOf(current)
  if (!text.trim()) return say('请输入预览内容。', true)
  return run('正在翻译…', async () => {
    const translated = await plugin.request('preview', { text, target, pair: pairOf(current), modelId: current.modelId }, { timeoutMs: 120_000 })
    set(result, { text: translated.text, of })
  })
}

export function PreviewPage({ current }: { current: Status }) {
  const { myLanguage, aiLanguage, model } = current, { text, of } = read(result)
  const button = (code: string) => <Button disabled={!!read(busy)} onPress={() => translate(current, code)}>{'译成' + languageName(current, code)}</Button>
  return (
    <Stack gap="sm">
      <Text size="sm" muted>{isExternal(current) ? `预览会将此处的内容发送给 ${model}，可能产生费用。` : '预览仅使用本机模型，不会发送到会话。'}</Text>
      <Textarea label="待翻译文本" labelHidden placeholder="在这里输入测试内容" rows={5} maxLength={4000} value={read(sample)} onChange={text => set(sample, text)}/>
      <Row wrap>
        {button(myLanguage)}
        {button(aiLanguage)}
      </Row>
      {text && of === contextOf(current) && <Section title="译文" text={text}/>}
    </Stack>
  )
}
