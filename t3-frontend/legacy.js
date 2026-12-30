// The first versions translated inside the Codex command and wrote the originals into the answer as folded blocks.
// Chats from that time still contain them. Only complete blocks in exactly that format are recognized.

const FENCED = String.raw`(\x60{3,})text\n([\s\S]*?)\n`
const both = new RegExp(String.raw`\n\n<details(?: open)?>\n<summary>⇄ 原文</summary>\n\n(?:\*\*发出的英文\*\*\n\n${FENCED}\1\n\n)?\*\*原文\*\*\n\n${FENCED}\3\n\n</details>$`)
const sentOnly = new RegExp(String.raw`^<details(?: open)?>\n<summary>发送给 Codex 的英文</summary>\n\n${FENCED}\1\n\n</details>\n\n`)
const receivedOnly = new RegExp(String.raw`\n\n<details(?: open)?>\n<summary>回复英文原文</summary>\n\n${FENCED}\1\n\n</details>$`)

/** Takes such an answer apart, or returns null for any other text. */
export function parseLegacy(text) {
  if (!text?.includes('<summary>')) return null
  const match = both.exec(text)
  if (match) return { display: text.slice(0, match.index), sent: match[2], original: match[4], show: true }
  const sent = sentOnly.exec(text)
  const answer = sent ? text.slice(sent[0].length) : text
  const received = receivedOnly.exec(answer)
  if (!sent && !received) return null
  const display = received ? answer.slice(0, received.index) : answer
  return { display, sent: sent?.[2], original: received?.[2] ?? display, show: true }
}
