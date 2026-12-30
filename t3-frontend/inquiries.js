// Inquiries: questions that the AI asks the user, usually with options to choose from. T3 shows them in a card above the
// composer, and later as a row in the chat. Only the texts on screen change. The AI gets its own words for an option.
import { isTurnedOff } from './state.js'
import { send, viewOf } from './messages.js'

/** What T3 sends when this option is chosen. */
const valueOf = ({ value, label }) => value ?? label.trim()

/** All texts for the service, in one list for each question. The previews of options are code or drawings. */
export const textOf = questions => JSON.stringify(questions.map(({ header, question, options }) =>
  [header, question, ...options.flatMap(({ label, description }) => [label, description])]))

/** The questions with the texts that the service has returned. */
export function translated(questions, display) {
  const texts = JSON.parse(display)
  return questions.map((question, position) => {
    const [header, text, ...rest] = texts[position]
    const options = question.options.map((option, i) => {
      const label = rest[2 * i]
      return { ...option, value: valueOf(option), label, description: option.description === option.label ? label : rest[2 * i + 1] }
    })
    return { ...question, header, question: text, options }
  })
}

/** The questions as plain text, with the options numbered as on the card. */
export const readable = questions => questions.map(({ header, question, options }) => [header, question, ...options.map(({ label, description }, i) =>
  `${i + 1}. ${label}${description && description !== label ? '\n' + description : ''}`)].join('\n\n')).join('\n\n')

const isTyped = ({ options }, answer) => typeof answer === 'string' && !!answer.trim() && !options.some(option => valueOf(option) === answer)

/** An answer that the user has typed is stored like a prompt. Questions can have their whole text as ID, so their position counts. */
const messageOf = (thread, request, position, text) => ({ item: { type: 'user_message', threadId: thread }, message: { id: request + ':' + position, text } })

/** Translates the typed answers that T3 is about to send. An error keeps all of them from being sent, and the card stays open. */
export async function answer(input, signal) {
  const { threadId, requestId } = input, view = viewOf({ threadId }, { id: requestId })
  if (isTurnedOff() || !view.questions) return input
  const answers = { ...input.answers }, typed = []
  for (const [position, question] of view.questions.entries()) {
    if (!isTyped(question, answers[question.id])) continue
    const { id, text } = messageOf(threadId, requestId, position, answers[question.id]).message
    const { message } = await send({ threadId, message: { messageId: id, text } }, signal)
    answers[question.id] = message.text
    typed.push({ id, text: message.text })
  }
  view.typed = typed
  return { ...input, answers }
}

/** The typed answers of a request in the chat, as messages. T3 can have added the names of attached files below them. */
export const typedAnswers = ({ threadId, requestId, questions, questionAnswer }) => !questionAnswer ? [] : questions.flatMap((question, position) => {
  const given = questionAnswer.answers[question.id]
  if (!isTyped(question, given)) return []
  const [text] = given.split(/\n\n(?=Attached \w+ ")/)
  return { ...messageOf(threadId, requestId, position, text), question: question.id, rest: given.slice(text.length) }
})

/** The entry of a request in the chat with translated questions and with the answers as they were written. */
export function shownEntry(entry, questions, answers) {
  const item = { ...entry.structuredPayload, questions }, { questionAnswer } = entry
  const shown = { ...entry, structuredPayload: item, projectedItem: entry.projectedItem && { ...entry.projectedItem, item } }
  if (questionAnswer) shown.questionAnswer = {
    ...questionAnswer,
    questionTextById: { ...questionAnswer.questionTextById, ...Object.fromEntries(questions.map(({ id, question }) => [id, question])) },
    answers: { ...questionAnswer.answers, ...answers }
  }
  return shown
}
