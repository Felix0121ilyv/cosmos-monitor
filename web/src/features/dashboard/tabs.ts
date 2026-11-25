import { needsAttention } from '../../lib/status'
import type { ResourceStatus } from '../../lib/types'

export type Tab = 'all' | 'problems' | 'servers' | 'sites' | 'databases'

export const TABS: { key: Tab; label: string }[] = [
  { key: 'all', label: 'Todos' },
  { key: 'problems', label: 'Con problemas' },
  { key: 'servers', label: 'Servidores' },
  { key: 'sites', label: 'Sitios web' },
  { key: 'databases', label: 'Bases de datos' },
]

export function matchesTab(r: ResourceStatus, tab: Tab): boolean {
  switch (tab) {
    case 'problems':
      return needsAttention(r)
    case 'servers':
      return r.kind === 'Server'
    case 'sites':
      return r.kind === 'Website'
    case 'databases':
      return r.kind === 'Database'
    default:
      return true
  }
}

export interface Group {
  server: ResourceStatus | null
  children: ResourceStatus[]
}

/** Servidores (primero los que tienen problemas) con lo que alojan; al final, lo que no tiene servidor. */
export function buildGroups(resources: ResourceStatus[]): Group[] {
  const servers = resources.filter((r) => r.kind === 'Server')
  const serverIds = new Set(servers.map((s) => s.id))
  const rank = (r: ResourceStatus) => (r.status === 'Down' ? 0 : needsAttention(r) ? 1 : r.isActive ? 2 : 3)

  const groups: Group[] = servers
    .map((s) => ({ server: s as ResourceStatus | null, children: resources.filter((c) => c.parentId === s.id).sort((a, b) => a.name.localeCompare(b.name, 'es')) }))
    .sort((a, b) => Math.min(rank(a.server!), ...a.children.map(rank)) - Math.min(rank(b.server!), ...b.children.map(rank)) || a.server!.name.localeCompare(b.server!.name, 'es'))

  const orphans = resources.filter((r) => r.kind !== 'Server' && (r.parentId == null || !serverIds.has(r.parentId)))
  if (orphans.length) groups.push({ server: null, children: orphans.sort((a, b) => a.name.localeCompare(b.name, 'es')) })
  return groups
}
