import * as Dialog from '@radix-ui/react-dialog'
import { useQuery } from '@tanstack/react-query'
import { CornerDownLeft, Download, History, LayoutDashboard, ListTree, Search, Settings, Siren, type LucideIcon } from 'lucide-react'
import { useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate } from 'react-router'
import { KindIcon } from '../components/brand'
import { StatusDot, cx } from '../components/ui'
import { api } from '../lib/api'
import { normalize, searchResources } from '../lib/search'
import { kindLabel, nodeColor, statusLabel } from '../lib/status'
import type { Kind, ResourceStatus } from '../lib/types'
import { useAuth } from './auth'

interface Item {
  id: string
  group: string
  label: string
  detail?: string
  to: string
  icon?: LucideIcon
  resource?: ResourceStatus
}

const PAGES: { label: string; to: string; icon: LucideIcon; admin?: boolean; words: string }[] = [
  { label: 'Panel general', to: '/', icon: LayoutDashboard, words: 'inicio dashboard estado' },
  { label: 'Alertas', to: '/alertas', icon: Siren, words: 'campana avisos' },
  { label: 'Historial', to: '/historial', icon: History, words: 'incidentes caidas bitacora auditoria fallas breves' },
  { label: 'Inventario', to: '/inventario', icon: ListTree, admin: true, words: 'agregar editar recursos' },
  { label: 'Importar y comparar', to: '/importar', icon: Download, admin: true, words: 'monitoreosis' },
  { label: 'Ajustes', to: '/ajustes', icon: Settings, words: 'cuenta usuarios contrasena' },
]

const GROUP_OF: Record<Kind, string> = { Server: 'Servidores', Website: 'Sitios web', Database: 'Bases de datos' }
const PER_GROUP = 6

/** Abre el buscador con Ctrl + K (o ⌘ + K, o "/" fuera de un campo de texto). */
export function useCommandPaletteShortcut(open: () => void) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const typing = e.target instanceof HTMLElement && (e.target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName))
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        open()
      } else if (e.key === '/' && !typing && !e.ctrlKey && !e.metaKey && !e.altKey) {
        e.preventDefault()
        open()
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open])
}

/** Buscador rápido: resultados al instante y Enter para abrir el diagnóstico. */
export function CommandPalette({ open, onOpenChange }: { open: boolean; onOpenChange: (open: boolean) => void }) {
  const { isAdmin } = useAuth()
  const navigate = useNavigate()
  const [q, setQ] = useState('')
  const [active, setActive] = useState(0)
  const listRef = useRef<HTMLUListElement>(null)
  const { data } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard, enabled: open, staleTime: 15_000 })

  useEffect(() => {
    if (open) {
      setQ('')
      setActive(0)
    }
  }, [open])

  const items = useMemo<Item[]>(() => {
    const resources = data?.resources ?? []
    const term = q.trim()
    const out: Item[] = []

    // Recursos: primero el ID exacto, luego por nombre, IP, puerto, URL…
    const matches = term ? searchResources(resources, term, 100) : resources.filter((r) => r.status === 'Down' || r.diagnosis?.level === 'Warning')
    for (const kind of ['Server', 'Website', 'Database'] as Kind[]) {
      const found = matches.filter((r) => r.kind === kind).slice(0, PER_GROUP)
      for (const r of found) {
        out.push({ id: `r${r.id}`, group: term ? GROUP_OF[kind] : 'Necesitan atención', label: r.name, detail: r.host, to: `/recursos/${r.id}`, resource: r })
      }
    }

    const pages = PAGES.filter((p) => (!p.admin || isAdmin) && (!term || normalize(`${p.label} ${p.words}`).includes(normalize(term))))
    for (const p of pages) out.push({ id: `p${p.to}`, group: 'Páginas', label: p.label, to: p.to, icon: p.icon })

    if (term) out.push({ id: 'all', group: 'Panel general', label: `Ver todos los resultados de "${term}"`, to: `/?q=${encodeURIComponent(term)}`, icon: Search })
    return out
  }, [data, q, isAdmin])

  useEffect(() => setActive(0), [q])
  useEffect(() => {
    listRef.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)?.scrollIntoView({ block: 'nearest' })
  }, [active])

  const go = (item: Item | undefined) => {
    if (!item) return
    onOpenChange(false)
    navigate(item.to)
  }

  const onKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      setActive((i) => Math.min(items.length - 1, i + 1))
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      setActive((i) => Math.max(0, i - 1))
    } else if (e.key === 'Enter') {
      e.preventDefault()
      go(items[active])
    }
  }

  let lastGroup = ''
  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-[rgba(10,37,64,0.45)]" />
        <Dialog.Content
          aria-describedby={undefined}
          className="fixed top-[10vh] left-1/2 z-50 flex max-h-[75dvh] w-[calc(100vw-24px)] max-w-[600px] -translate-x-1/2 flex-col overflow-hidden rounded-[10px] border border-line bg-raised shadow-pop focus:outline-none"
          onKeyDown={onKeyDown}
        >
          <Dialog.Title className="sr-only">Buscar</Dialog.Title>
          <div className="flex items-center gap-2 border-b border-line px-4">
            <Search className="size-4 shrink-0 text-faint" aria-hidden />
            <input
              autoFocus
              value={q}
              onChange={(e) => setQ(e.target.value)}
              placeholder="Buscar por ID, nombre, IP, puerto o página…"
              aria-label="Buscar"
              role="combobox"
              aria-expanded
              aria-controls="paleta-resultados"
              aria-activedescendant={items[active] ? `paleta-${items[active].id}` : undefined}
              className="h-12 min-w-0 flex-1 border-0 bg-transparent text-[14px] text-text outline-none placeholder:text-faint"
            />
            <kbd className="rounded border border-line px-1.5 text-[11px] text-faint">Esc</kbd>
          </div>

          {items.length ? (
            <ul ref={listRef} id="paleta-resultados" role="listbox" className="flex-1 overflow-y-auto py-1.5">
              {items.map((item, i) => {
                const header = item.group !== lastGroup ? item.group : null
                lastGroup = item.group
                const r = item.resource
                const Icon = item.icon
                return (
                  <li key={item.id} role="presentation">
                    {header && <p className="px-4 pt-2.5 pb-1 text-[11.5px] font-semibold text-faint">{header}</p>}
                    <div
                      id={`paleta-${item.id}`}
                      role="option"
                      aria-selected={i === active}
                      data-index={i}
                      onMouseMove={() => setActive(i)}
                      onClick={() => go(item)}
                      className={cx('mx-1.5 flex cursor-pointer items-center gap-3 rounded-md px-2.5 py-2', i === active && 'bg-accent-soft')}
                    >
                      <span className="grid size-7 shrink-0 place-items-center rounded-md bg-sunken text-muted">
                        {r ? <KindIcon kind={r.kind} className="size-3.5" /> : Icon ? <Icon className="size-3.5" aria-hidden /> : null}
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className={cx('block truncate text-[13px] font-medium', i === active && 'text-accent')}>
                          {r && <span className="mr-1.5 text-[11.5px] font-normal text-faint type-data">#{r.id}</span>}
                          {item.label}
                        </span>
                        {r && (
                          <span className="block truncate text-[11.5px] text-faint">
                            {kindLabel[r.kind]}, <span className="type-data">{item.detail}</span>
                            {r.parentName ? `, en ${r.parentName}` : ''}
                          </span>
                        )}
                      </span>
                      {r && (
                        <span className="flex shrink-0 items-center gap-1.5 text-[12px] text-muted">
                          <StatusDot color={nodeColor(r)} size={7} />
                          {statusLabel(r)}
                        </span>
                      )}
                      {i === active && <CornerDownLeft className="size-3.5 shrink-0 text-accent" aria-hidden />}
                    </div>
                  </li>
                )
              })}
            </ul>
          ) : (
            <p className="px-4 py-8 text-center text-[13px] text-faint">Nada coincide con "{q.trim()}". Prueba con parte del nombre, la IP o el puerto.</p>
          )}

          <div className="flex flex-wrap gap-x-4 gap-y-1 border-t border-line px-4 py-2 text-[11.5px] text-faint">
            <span><kbd className="font-sans font-semibold">↑ ↓</kbd> moverse</span>
            <span><kbd className="font-sans font-semibold">Enter</kbd> abrir</span>
            <span><kbd className="font-sans font-semibold">Esc</kbd> cerrar</span>
            <span className="ml-auto">Abrir en cualquier página: <kbd className="font-sans font-semibold">Ctrl + K</kbd> o <kbd className="font-sans font-semibold">/</kbd></span>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
