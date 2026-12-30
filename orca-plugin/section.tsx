// A text exactly as it is, with a button that copies it.
import { atom, Button, CodeView, Heading, plugin, read, Row, set, Stack, Text } from 'orca'
import { say } from './state'

/** Orca does not draw longer texts. Copying always takes the whole text. */
const MAX_SHOWN = 40_000

const copied = atom('')

/** The panel itself is not allowed to use the clipboard, so the program does it. */
export async function copy(text: string, name: string) {
  try {
    await plugin.request('copy', { text })
    set(copied, name)
    setTimeout(() => { if (read(copied) === name) set(copied, '') }, 1800)
  } catch (error) { say((error as Error).message, true) }
}

export const CopyButton = ({ text, name, label = '复制' }: { text: string; name: string; label?: string }) => (
  <Button variant="ghost" size="xs" icon="copy" onPress={() => copy(text, name)}>{read(copied) === name ? '已复制' : label}</Button>
)

export function Section({ title, text }: { title: string; text: string }) {
  const isLong = text.length > MAX_SHOWN
  return (
    <Stack gap="xs">
      <Row justify="between">
        <Heading level={3}>{title}</Heading>
        <CopyButton text={text} name={title}/>
      </Row>
      <CodeView code={isLong ? text.slice(0, MAX_SHOWN) : text} wrap maxHeight="lg"/>
      {isLong && <Text size="xs" muted>内容较长，这里只显示开头，复制可得到全文。</Text>}
    </Stack>
  )
}
