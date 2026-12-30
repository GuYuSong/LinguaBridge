// What the panel asks of the worker. Everything but `open`, `start`, `wait` and `openChat` goes on to LinguaBridge.exe,
// which answers T3's panel in the same way. The fields are those of src/Panel/PanelRequests.cs and OrcaRequests.cs.

export type Page = 'models' | 'source' | 'preview' | 'terms' | 'more'

export type Language = {
  code: string
  name: string
  /** The standard tag, if it differs from the code. */
  tag?: string
  aliases?: string
  isUnreliable?: boolean
}

export type Model = {
  id: string
  label: string
  backend: 'local' | 'openai' | 'host'
  ready: boolean
  reason: string | null
  // Only set for a model that belongs to a provider in Orca or T3, or that Grok Build has listed itself.
  source: 'orca' | 't3' | 'client' | null
  instance: string | null
  driver: string | null
  provider: string | null
  name: string | null
  slug: string | null
  /** The same for a model that Orca and T3 both offer with the same account. */
  account: string | null
}

export type Status = {
  version: string
  mode: 'zh' | 'off'
  modelId: string
  model: string
  ready: boolean
  models: Model[]
  myLanguage: string
  aiLanguage: string
  languages: Language[]
  /** The terms of the two languages, in the order of `glossaryPair`. */
  glossary: Record<string, string>
  glossaryPair: string
  progress: boolean
  originals: boolean
  cache: boolean
  /** Seconds until an unused model is unloaded. */
  idle: number
  /** Whether T3 starts the translation service with one of its commands. Null without T3. */
  connected: boolean | null
  autoStart: boolean | null
}

/** A chat tool, and the command that lets it translate in Orca. */
export type Agent = { id: string; label: string; command: string; available: boolean }

/** The beginning of a question, which names everything the AI has said to it. Without one, the AI has gone on by itself. */
export type Turn = { id: string; time: number; question: string | null }

export type Originals = {
  /** The chat that is shown, and its latest turn. */
  chat: string | null
  latest: string | null
  /** Its turns, the latest first. Of a long chat these are only the ones around the turn that is shown. */
  turns: Turn[]
  /** The requested turn, or else the latest one. `received` is the last answer, and `earlier` is what came before it. */
  shown: { id: string; question: string | null; sent: string; received: string; earlier: string; warning: string | null } | null
}

/** What can take longer than Orca waits for an answer: a person picks a file or signs in, or a model is tested. */
export type Job =
  | { op: 'model'; id: string; allowApi: boolean; source?: 'orca' | 't3' | 'client' }
  | { op: 'connect' }
  | { op: 'local-model' }
  | { op: 'api-model'; url: string; model: string; keyEnv: string }
  | { op: 'agent'; id: string; reset: boolean }

export type JobResult = { error?: string; status?: Status; agents?: Agent[]; isConnected?: true }

declare module 'orca' {
  interface PluginRequests {
    /** The first request of a panel. `program` is where LinguaBridge.exe should be when it is missing. */
    open: { output: { status: Status | null; program: string; page: Page | null; job: Job['op'] | null } }
    /** Begins a job. It goes on while the panel is closed. */
    start: { input: Job }
    /** Waits for the job. Null means that it is still running. */
    wait: { output: JobResult | null }

    mode: { input: { mode: Status['mode'] }; output: Status }
    languages: { input: { pair: string; myLanguage: string; aiLanguage: string }; output: Status }
    settings: { input: { changes: Partial<Pick<Status, 'progress' | 'originals' | 'cache' | 'idle' | 'glossary'>>; pair?: string }; output: Status }
    clear: { input: { confirmed: true }; output: Status }
    startup: { input: { on: boolean }; output: Status }
    catalog: { input: { source: 'orca' | 't3' | 'client' }; output: Model[] }
    doctor: { output: { ms: number } }
    preview: { input: { text: string; target: string; pair: string; modelId: string }; output: { text: string } }
    agents: { output: Agent[] }
    /** Shows the first of these chats that has answers. Without names, it is the chat that was used last. */
    originals: { input: { chats?: string[]; id?: string }; output: Originals }
    /** The chat whose tab is open in Orca. Null when that is something else, for example a terminal. */
    openChat: { output: { chat: string | null } }
    /** Translates the answers of a turn again that have stayed in their original language. */
    translate: { input: { chat: string; id: string }; output: { text: string } }
    copy: { input: { text: string }; output: object }
  }
  interface PluginPanelEvents {
    /** The settings have been changed, here or in T3 or in the console menu. */
    changed: Status
    /** An answer has arrived in one of the chats. */
    answered: null
    /** The panel has been opened for this page. */
    show: Page
  }
}
