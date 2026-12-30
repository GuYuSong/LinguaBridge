// The two languages at the top of the panel, and the list to choose them from.
import { atom, Box, Button, derived, Input, List, ListItem, plugin, read, Row, set, Stack, Text } from 'orca'
import type { Status } from './protocol'
import { busy, languageName, pairOf, run, say, status } from './state'

type Side = 'myLanguage' | 'aiLanguage'

const HINTS: Record<Side, { caption: string; title: string; list: string }> = {
  myLanguage: { caption: '我的语言', title: '输入使用的语言，也是回复显示的语言', list: '选择输入和阅读回复的语言' },
  aiLanguage: { caption: '发给 AI', title: '提问将翻译成这种语言后再发送', list: '选择发送给 AI 的语言' }
}

/** The side whose list is open. */
const openSide = atom<Side | null>(null)
const query = atom('')
export const isChoosingLanguage = derived(() => read(openSide) !== null)
export const closeLanguages = () => set(openSide, null)

function openList(side: Side) {
  set(query, '')
  say()
  set(openSide, side)
}

const choose = (current: Status, mine: string, ai: string) => mine === current.myLanguage && ai === current.aiLanguage
  ? closeLanguages()
  : run('正在保存语言…', async () => {
    const next = await plugin.request('languages', { pair: pairOf(current), myLanguage: mine, aiLanguage: ai })
    set(status, next)
    closeLanguages()
    say(next.mode === 'off'
      ? '语言已保存。翻译仍处于关闭状态。'
      : `下条消息发给 AI 时使用${languageName(next, ai)}，回复显示为${languageName(next, mine)}。`)
  })

const swap = (current: Status) => choose(current, current.aiLanguage, current.myLanguage)

export function LanguageBar({ current }: { current: Status }) {
  const { languages, myLanguage, aiLanguage, modelId } = current
  const unreliable = languages.filter(({ code, isUnreliable }) => isUnreliable && (code === myLanguage || code === aiLanguage))
  return (
    <Stack gap="xs">
      <Row gap="xs" align="end">
        <SideButton side="myLanguage" current={current}/>
        <Button variant="ghost" tooltip="互换语言" disabled={!!read(busy)} onPress={() => swap(current)}>⇄</Button>
        <SideButton side="aiLanguage" current={current}/>
      </Row>
      {modelId === 'default' && unreliable.length > 0 && (
        <Text size="xs" tone="warning">{`本机模型翻译${unreliable.map(({ name }) => name).join('、')}时可能偏离原意，建议先预览或切换模型。`}</Text>
      )}
    </Stack>
  )
}

function SideButton({ side, current }: { side: Side; current: Status }) {
  const { caption, title } = HINTS[side]
  return (
    <Box grow>
      <Text size="xs" muted>{caption}</Text>
      <Button tooltip={title} disabled={!!read(busy)} onPress={() => openList(side)}>{languageName(current, current[side])}</Button>
    </Box>
  )
}

export function LanguageList({ current }: { current: Status }) {
  const side = read(openSide) ?? 'myLanguage'
  const chosen = current[side], other = side === 'myLanguage' ? current.aiLanguage : current.myLanguage
  const select = (code: string) => code === other ? swap(current)
    : side === 'myLanguage' ? choose(current, code, current.aiLanguage) : choose(current, current.myLanguage, code)
  const matches = find(current, read(query)), isBusy = !!read(busy)
  return (
    <Stack gap="sm">
      <Row justify="between">
        <Text weight="medium">{HINTS[side].list}</Text>
        <Button variant="ghost" size="xs" disabled={isBusy} onPress={closeLanguages}>返回</Button>
      </Row>
      <Input label="搜索语言" labelHidden type="search" placeholder="搜索语言、原名或代码" value={read(query)} disabled={isBusy}
        onChange={text => set(query, text)} onSubmit={() => matches.length && select(matches[0]!.code)}/>
      <Box scroll="y" maxHeight={420}>
        <List label={HINTS[side].list}>
          {matches.map(({ code, name, native }) => (
            <ListItem key={code} title={name} description={[code !== 'zh' && native !== name && native, code, code === other && '互换'].filter(Boolean).join(' · ')}
              icon={code === chosen ? 'check' : undefined} current={code === chosen} disabled={isBusy} onPress={() => select(code)}/>
          ))}
        </List>
      </Box>
      <Row justify="between">
        <Text size="xs" muted>{matches.length ? `${matches.length} 种语言` : '没有匹配的语言，试试其他名称或语言代码。'}</Text>
        {pairOf(current) !== 'zh:en' && <Button variant="ghost" size="xs" disabled={isBusy} onPress={() => choose(current, 'zh', 'en')}>恢复中英默认</Button>}
      </Row>
    </Stack>
  )
}

// ---- searching

type Entry = { code: string; name: string; native: string; keywords: string }
let index: Entry[] | undefined

/** The languages that can be found by these words, one that is named by its code first. */
function find(current: Status, text: string) {
  index ??= current.languages.map(({ code, name, tag = code, aliases }) => {
    const native = displayName(tag)
    return { code, name, native, keywords: fold([name, code, native, displayName(tag, 'en'), aliases].join(' ')) }
  })
  const term = fold(text)
  const matches = index.filter(language => language.keywords.includes(term))
  return term ? matches.sort((a, b) => Number(b.code.toLowerCase() === term) - Number(a.code.toLowerCase() === term)) : matches
}

function displayName(tag: string, inLanguage = tag) {
  try { return new Intl.DisplayNames([inLanguage], { type: 'language', fallback: 'none' }).of(tag) ?? '' }
  catch { return '' }
}

/** Makes a search ignore case and accents. */
const fold = (text: string) => text.normalize('NFKD').replace(/\p{M}/gu, '').toLowerCase().trim()
