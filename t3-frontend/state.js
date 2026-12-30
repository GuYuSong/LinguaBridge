// Whether translation is on, and what the service has last reported. The composer button, the panel and every
// message on screen follow this state.
import { Unavailable, request } from './service.js'

const MODE_KEY = 'linguabridge.translation.v2'
// "paused" means: turned off here while the service could not be told. It is told as soon as it answers again.
const PAUSED = 'paused'

const listeners = new Set()
let isPaused = readMode() === PAUSED
let isOff = isPaused || readMode() === 'off'
// undefined before the first answer, null while the service cannot be reached
let status
// changes when translation is turned on or off, and when results so far no longer count
let epoch = 0

export const getStatus = () => status
export const getEpoch = () => epoch
export const isTurnedOff = () => isOff
export const isActive = () => !isOff && status?.mode === 'zh'

/** Calls the function after every change. Returns a function that ends the subscription. */
export function subscribe(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function invalidate() { epoch++ }

/** Like request, but also shows everywhere when the service is gone. */
export async function api(body, signal) {
  try { return await request(body, signal) }
  catch (error) {
    if (error instanceof Unavailable) updateStatus(null)
    throw error
  }
}

export function updateStatus(value) {
  if (value) {
    if (isPaused && value.mode !== 'off') value = { ...value, mode: 'off', paused: true }
    if (isOff !== (value.mode === 'off')) epoch++
    isOff = value.mode === 'off'
    if (!isPaused) saveMode(value.mode)
  }
  status = value || (isOff ? { mode: 'off', disconnected: true } : null)
  for (const notify of listeners) notify()
  return status
}

/** Turning translation off takes effect at once, even without a service or during a request. */
export async function changeMode(enable) {
  if (!enable) pause(status)
  try {
    const value = await api({ op: 'mode', mode: enable ? 'zh' : 'off' })
    isPaused = false
    return updateStatus(value)
  } catch (error) {
    if (enable) throw error
    return pause({ disconnected: true })
  }
}

function pause(value) {
  isPaused = true
  saveMode(PAUSED)
  return updateStatus({ ...value, mode: 'off', paused: true })
}

export async function refresh() {
  const started = epoch
  const value = await api({ op: 'status' })
  if (started !== epoch) return status
  if (isPaused && value.mode !== 'off') return changeMode(false)
  isPaused = false
  return updateStatus(value)
}

/** Called when the window gets the focus again: Orca or the console menu may have changed something. */
export function refreshUnlessPaused() {
  if (!isPaused) refresh().catch(() => {})
}

// Another T3 window has turned translation on or off.
globalThis.window?.addEventListener('storage', event => {
  if (event.key !== MODE_KEY) return
  isPaused = event.newValue === PAUSED
  if (isPaused || event.newValue === 'off') updateStatus({ ...status, mode: 'off' })
  else if (event.newValue === 'zh') refresh().catch(() => {})
})

function readMode() {
  try { return localStorage.getItem(MODE_KEY) }
  catch { return null }
}
function saveMode(mode) {
  try { localStorage.setItem(MODE_KEY, mode) }
  catch { /* The choice then only lasts as long as this window. */ }
}
