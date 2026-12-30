// The providers and models T3 has loaded, reduced to what the model list needs. Accounts, arguments, paths and
// everything else about a provider stay in T3.

const listeners = new Set()
let catalog = []

export const getProviders = () => catalog

export function onProvidersChange(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function setProviders(rows) {
  const next = Array.isArray(rows) ? rows.filter(row => row?.instanceId && row.driver && row.enabled !== false).map(publicPart) : []
  if (JSON.stringify(next) === JSON.stringify(catalog)) return
  catalog = next
  for (const notify of listeners) notify()
}

function publicPart({ instanceId, driver, displayName, installed, auth, models = [], subProviders = [] }) {
  const blocked = new Set(subProviders?.filter(sub => sub.unavailableReason).map(sub => sub.name))
  return {
    instanceId, driver, displayName: displayName || instanceId, installed, auth: auth?.status,
    models: (models || []).filter(model => model?.slug).map(({ slug, name, isUnavailable, subProvider, supportsTextGeneration }) => ({
      slug, name: name || slug, unavailable: isUnavailable === true || blocked.has(subProvider), supportsTextGeneration
    }))
  }
}
