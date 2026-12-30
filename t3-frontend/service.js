// The connection to the local translation service. It writes its port and a secret into bridge-link.json next to
// this file, which only a page from this folder can read.

const RETRY_DELAYS = [0, 100, 200, 350, 450, 600, 750, 950, 1200, 1400]
const DISCOVERY_LIMIT = 7200, WAKE_AFTER = 650, REQUEST_LIMIT = 200_000
const REQUEST = { cache: 'no-store', credentials: 'omit', redirect: 'error', referrerPolicy: 'no-referrer' }

export class Unavailable extends Error {
  constructor() { super('未连接本机翻译服务。可重新连接，或关闭翻译直接收发。') }
}

let wake, connecting

/** Tells how to start the service when it does not answer. Returns a function that takes this back. */
export function setWake(start) {
  wake = start
  return () => { if (wake === start) wake = undefined }
}

/** Sends one request. Throws Unavailable without a service, or an Error with the service's own message. */
export async function request(body, signal) {
  const timeout = AbortSignal.timeout(REQUEST_LIMIT)
  let response, result
  try {
    const { url, secret } = await connect()
    signal?.throwIfAborted()
    response = await fetch(url, {
      ...REQUEST, method: 'POST', body: JSON.stringify(body),
      headers: { 'Content-Type': 'application/json', 'X-Translation-Key': secret },
      signal: signal ? AbortSignal.any([signal, timeout]) : timeout
    })
    result = await response.json()
  } catch (error) {
    throw signal?.aborted ? error : new Unavailable()
  }
  if (!response.ok || result?.error) throw new Error(result?.error || '翻译失败')
  return result
}

// Requests that arrive at the same moment share one search.
function connect() {
  connecting ??= discover().finally(() => { connecting = undefined })
  return connecting
}

// T3 and the service start side by side. Only finding the service is retried, never a request that may have run.
async function discover() {
  const start = performance.now()
  let hasCalled = false
  for (const delay of RETRY_DELAYS) {
    if (delay) await new Promise(resolve => setTimeout(resolve, delay))
    const elapsed = performance.now() - start
    if (elapsed >= DISCOVERY_LIMIT) break
    if (!hasCalled && elapsed >= WAKE_AFTER && wake) {
      hasCalled = true
      Promise.resolve().then(wake).catch(() => {})
    }
    try { return await verify(AbortSignal.timeout(Math.min(1500, Math.ceil(DISCOVERY_LIMIT - elapsed)))) }
    catch { /* The link of an earlier session can remain for a moment while the new service starts. */ }
  }
  throw new Unavailable()
}

// Another program could have taken over the port, so the service proves that it knows the secret before it gets any text.
async function verify(signal) {
  const link = await fetch(new URL('./bridge-link.json', import.meta.url), { ...REQUEST, signal })
  if (!link.ok) throw new Unavailable()
  const { port, secret } = await link.json()
  if (!Number.isInteger(port) || port < 1024 || port > 65535 || !/^[0-9A-F]{64}$/.test(secret)) throw new Unavailable()
  const url = `http://127.0.0.1:${port}/v1/translate`
  const challenge = toHex(crypto.getRandomValues(new Uint8Array(32)))
  const response = await fetch(url, { ...REQUEST, method: 'POST', headers: { 'X-Translation-Challenge': challenge }, signal })
  const { proof } = await response.json()
  const bytes = Uint8Array.from(secret.match(/../g), pair => parseInt(pair, 16))
  const key = await crypto.subtle.importKey('raw', bytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign'])
  if (toHex(await crypto.subtle.sign('HMAC', key, new TextEncoder().encode(challenge))) !== proof) throw new Unavailable()
  return { url, secret }
}

const toHex = bytes => Array.from(new Uint8Array(bytes), byte => byte.toString(16).padStart(2, '0')).join('').toUpperCase()
