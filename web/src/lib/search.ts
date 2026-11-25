import { kindLabel, statusLabel } from './status'
import type { ResourceStatus } from './types'

/** Sin tildes ni mayúsculas ("calderon" encuentra "Calderón"). */
export const normalize = (s: string) =>
  s
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .trim()

/** En qué campo se busca (el selector "Buscar por"). */
export type SearchField = 'all' | 'id' | 'name' | 'host' | 'server'

export const SEARCH_FIELDS: { value: SearchField; label: string; hint: string; placeholder: string }[] = [
  { value: 'all', label: 'Todo', hint: 'ID, nombre, IP, puerto o URL', placeholder: 'Escribe ID, nombre o IP' },
  { value: 'id', label: 'ID', hint: 'El número del recurso (#12)', placeholder: 'Ej. 12' },
  { value: 'name', label: 'Nombre', hint: 'Nombre del servidor, sitio o base', placeholder: 'Ej. SRV-APP-01' },
  { value: 'host', label: 'IP o dirección', hint: 'IP, nombre de equipo o dominio', placeholder: 'Ej. 10.0.0' },
  { value: 'server', label: 'Servidor', hint: 'Un servidor y todo lo que aloja', placeholder: 'Ej. SRV-APP-01' },
]

export const isSearchField = (v: string | null): v is SearchField => SEARCH_FIELDS.some((f) => f.value === v)

/** Texto en el que se busca con "Todo": nombre, IP, servidor, puertos, URL… */
export function searchableText(r: ResourceStatus): string {
  return normalize(
    [r.name, r.host, r.parentName, r.group, r.dependsOnName, r.onCallNote, kindLabel[r.kind], statusLabel(r), ...r.probes.flatMap((p) => [p.label, p.url, p.port?.toString()])]
      .filter(Boolean)
      .join(' '),
  )
}

/** "#12" o "12" → 12. */
const idOf = (word: string) => (/^#?\d+$/.test(word) ? Number(word.replace('#', '')) : null)

/** Busca en un solo campo. */
function matchesField(r: ResourceStatus, words: string[], field: Exclude<SearchField, 'all'>): boolean {
  if (field === 'id') {
    // "1" muestra el 1 y los que empiezan por 1 (10, 11…); el exacto sale primero.
    const digits = words.join('').replace(/#/g, '')
    return /^\d+$/.test(digits) && String(r.id).startsWith(digits)
  }
  const value = field === 'name' ? r.name : field === 'host' ? r.host : r.kind === 'Server' ? r.name : (r.parentName ?? '')
  const text = normalize(value)
  return words.every((w) => text.includes(w))
}

/**
 * Cada palabra tiene que aparecer (en cualquier orden).
 * Con "Todo": "#12" busca solo el ID 12; "12" encuentra el ID 12 y también una IP o puerto que contenga 12.
 */
export function matchesText(r: ResourceStatus, q: string, field: SearchField = 'all'): boolean {
  const words = normalize(q).split(/\s+/).filter(Boolean)
  if (!words.length) return true
  if (field !== 'all') return matchesField(r, words, field)
  const text = searchableText(r)
  return words.every((w) => {
    if (w.startsWith('#')) return idOf(w) === r.id
    return idOf(w) === r.id || text.includes(w)
  })
}

/** Orden de resultados: ID exacto, luego nombre que empieza igual, luego nombre que contiene, luego el resto. */
export function rankResource(r: ResourceStatus, q: string): number {
  const term = normalize(q)
  if (idOf(term) === r.id) return 0
  const name = normalize(r.name)
  if (name.startsWith(term)) return 1
  if (name.includes(term)) return 2
  if (normalize(r.host).startsWith(term)) return 3
  return 4
}

/** Recursos que coinciden, ordenados por relevancia. */
export function searchResources(resources: ResourceStatus[], q: string, limit = 8, field: SearchField = 'all'): ResourceStatus[] {
  if (!q.trim()) return []
  return resources
    .filter((r) => matchesText(r, q, field))
    // Por ID: en orden numérico (el exacto queda primero solo); en lo demás, por relevancia.
    .sort((a, b) => (field === 'id' ? a.id - b.id : rankResource(a, q) - rankResource(b, q) || a.id - b.id))
    .slice(0, limit)
}
