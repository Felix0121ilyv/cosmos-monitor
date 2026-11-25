import { useMutation, useQuery } from '@tanstack/react-query'
import { LayoutGrid, List, RefreshCw, TriangleAlert } from 'lucide-react'
import { useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../app/auth'
import { Button, ErrorList, Loading, cx } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtAgo } from '../../lib/format'
import { ResourcePicker } from '../../components/ResourcePicker'
import { isSearchField, matchesText } from '../../lib/search'
import type { Timeline } from '../../lib/types'
import { IncidentsPanel } from './IncidentsPanel'
import { InfraTable, type Row } from './InfraTable'
import { KpiStrip } from './KpiStrip'
import { NetworkPanel } from './NetworkPanel'
import { ResourceDrawer } from './ResourceDrawer'
import { ServerCard } from './ServerCard'
import { TABS, buildGroups, matchesTab, type Tab } from './tabs'
import { UptimePanel, type UptimeRange } from './UptimePanel'

type View = 'list' | 'cards'

export function DashboardPage() {
  const { isAdmin } = useAuth()
  const [params, setParams] = useSearchParams()
  const [range, setRange] = useState<UptimeRange>('24h')

  const tab = (params.get('vista') as Tab | null) ?? 'all'
  const view: View = params.get('modo') === 'tarjetas' ? 'cards' : 'list'
  const query = params.get('q') ?? ''
  const por = params.get('por')
  const field = isSearchField(por) ? por : 'all'
  const selectedId = params.get('ver') ? Number(params.get('ver')) : null

  const set = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) {
      if (!v || (k === 'vista' && v === 'all')) next.delete(k)
      else next.set(k, v)
    }
    setParams(next, { replace: true })
  }
  const open = (id: number | null) => set({ ver: id ? String(id) : undefined })

  const { data, error, isLoading } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard, refetchInterval: 30_000 })
  const { data: monitor } = useQuery({ queryKey: ['monitor'], queryFn: api.monitorStatus, refetchInterval: 15_000 })
  const { data: tl24 } = useQuery({ queryKey: ['timeline', '24h'], queryFn: () => api.timeline('24h'), refetchInterval: 60_000 })
  const { data: tlRange } = useQuery({ queryKey: ['timeline', range], queryFn: () => api.timeline(range), refetchInterval: 60_000 })
  const runNow = useMutation({ mutationFn: api.runNow })

  const timelines24 = useMemo(() => new Map((tl24 ?? []).map((t): [number, Timeline] => [t.resourceId, t])), [tl24])
  const timelinesRange = useMemo(() => new Map((tlRange ?? []).map((t): [number, Timeline] => [t.resourceId, t])), [tlRange])
  // Escala de las barras de 24 h: arranca en el primer dato si la vigilancia empezó hace menos de 24 h.
  const window24 = useMemo(() => {
    const starts = (tl24 ?? []).map((t) => (t.observedFrom ? new Date(t.observedFrom).getTime() : Infinity))
    const first = Math.min(...starts)
    const from = tl24?.[0] ? new Date(tl24[0].from).getTime() : 0
    return Number.isFinite(first) && first > from ? first : undefined
  }, [tl24])

  if (isLoading) return <Loading label="Leyendo el estado de la infraestructura…" />
  if (error || !data) return <ErrorList messages={error instanceof ApiError ? error.messages : ['No se pudo leer el estado.']} />

  if (data.total === 0) {
    return (
      <div className="mx-auto max-w-[60ch] py-16 text-center">
        <h1 className="text-[19px] font-bold">Aún no hay recursos vigilados</h1>
        <p className="mt-1 text-muted">Agrega servidores, sitios y bases de datos, o impórtalos desde MonitoreoSIS.</p>
        {isAdmin && (
          <div className="mt-5 flex justify-center gap-2">
            <Link to="/importar" className="inline-flex h-8 items-center rounded-[5px] bg-accent px-3 font-semibold text-accent-ink">Importar desde MonitoreoSIS</Link>
            <Link to="/inventario?nuevo=1" className="inline-flex h-8 items-center rounded-[5px] border border-line bg-raised px-3 font-medium">Agregar recurso</Link>
          </div>
        )}
      </div>
    )
  }

  const filtered = query.trim().length > 0
  const visible = data.resources.filter((r) => matchesTab(r, tab) && matchesText(r, query, field))
  const counts = Object.fromEntries(TABS.map((t) => [t.key, data.resources.filter((r) => matchesTab(r, t.key)).length])) as Record<Tab, number>

  // En "Todos" se conserva la jerarquía servidor → sitios; en el resto, lista plana.
  const hierarchical = tab === 'all' && !filtered
  const groups = hierarchical ? buildGroups(data.resources) : buildGroups(visible).map((g) => ({ server: g.server && visible.includes(g.server) ? g.server : null, children: g.children }))
  const rows: Row[] = hierarchical
    ? groups.flatMap((g) => [...(g.server ? [{ resource: g.server, child: false }] : []), ...g.children.map((c) => ({ resource: c, child: g.server !== null }))])
    : visible.sort((a, b) => a.name.localeCompare(b.name, 'es')).map((r) => ({ resource: r, child: false }))

  const selected = data.resources.find((r) => r.id === selectedId) ?? null

  return (
    <>
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-[19px] font-bold">Panel general</h1>
          <p className="text-[13px] text-muted">
            Estado de servidores, sitios web y bases de datos{monitor?.lastCheckStartedAt ? `. Actualizado ${fmtAgo(monitor.lastCheckStartedAt)}.` : '.'}
          </p>
        </div>
        <div className="flex items-center gap-2">
          <div className="inline-flex rounded-md border border-line bg-raised p-0.5" role="radiogroup" aria-label="Vista">
            {(
              [
                ['list', 'Lista', List],
                ['cards', 'Tarjetas', LayoutGrid],
              ] as const
            ).map(([value, label, Icon]) => (
              <button
                key={value}
                role="radio"
                aria-checked={view === value}
                onClick={() => set({ modo: value === 'cards' ? 'tarjetas' : undefined })}
                className={cx('inline-flex h-[26px] items-center gap-1.5 rounded-[4px] px-2.5 text-[12.5px] font-medium', view === value ? 'bg-accent-soft text-accent' : 'text-muted hover:text-text')}
              >
                <Icon className="size-3.5" aria-hidden />
                {label}
              </button>
            ))}
          </div>
          <Button variant="primary" busy={runNow.isPending} onClick={() => runNow.mutate()}>
            <RefreshCw className="size-3.5" aria-hidden />
            Verificar ahora
          </Button>
        </div>
      </div>

      <KpiStrip data={data} onPick={(t) => set({ vista: t })} />

      {monitor?.networkAvailable === false && (
        <div className="flex items-center gap-2 rounded-md bg-warn-soft px-3 py-2 text-[12.5px] text-warn">
          <TriangleAlert className="size-4 shrink-0" aria-hidden />
          La red de este equipo no responde. Los estados quedan en pausa hasta que vuelva la conexión.
        </div>
      )}

      {monitor?.networkAvailable !== false && monitor?.localProblem && (
        <div className="flex items-center gap-2 rounded-md bg-warn-soft px-3 py-2 text-[12.5px] text-warn">
          <TriangleAlert className="size-4 shrink-0" aria-hidden />
          {monitor.localProblem.failing} de {monitor.localProblem.checked} recursos fallan a la vez: parece un problema de la red de este
          equipo, no de los servidores. No se marcan caídas mientras dure.
        </div>
      )}

      <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_320px]">
        <section className="min-w-0 rounded-lg border border-line bg-raised shadow-card">
          {/* Pestañas con contador, como en el dashboard de tickets */}
          <div className="flex gap-[18px] overflow-x-auto border-b border-line px-4" role="tablist" aria-label="Filtrar por tipo">
            {TABS.map((t) => (
              <button
                key={t.key}
                role="tab"
                aria-selected={tab === t.key}
                onClick={() => set({ vista: t.key })}
                className={cx(
                  'flex items-center gap-1.5 border-b-2 py-2.5 text-[13px] whitespace-nowrap',
                  tab === t.key ? 'border-accent font-semibold text-accent' : 'border-transparent font-medium text-muted hover:text-text',
                )}
              >
                {t.label}
                <span className={cx('rounded-[10px] px-[7px] text-[11px] font-semibold', tab === t.key ? 'bg-accent-soft text-accent' : 'bg-paused-soft text-muted')}>{counts[t.key]}</span>
              </button>
            ))}
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line px-4 py-2">
            {/* Un solo selector: se escribe el ID, el nombre o la IP. Filtra la tabla y, al elegir, abre el recurso. */}
            <ResourcePicker
              className="w-[440px] max-w-full"
              resources={data.resources}
              text={query}
              field={field}
              onFieldChange={(f) => set({ por: f === 'all' ? undefined : f })}
              onTextChange={(v) => set({ q: v.trim() ? v : undefined })}
              onSelect={(r) => r && open(r.id)}
            />
            <div className="flex items-center gap-3 text-[12.5px] text-muted">
              <span>{visible.length} de {data.resources.length} recursos</span>
              {(filtered || tab !== 'all') && (
                <button
                  className="font-semibold text-accent"
                  onClick={() => set({ q: undefined, vista: undefined, por: undefined })}
                >
                  Limpiar filtros
                </button>
              )}
            </div>
          </div>

          {rows.length === 0 ? (
            <p className="px-4 py-8 text-center text-[12.5px] text-faint">{tab === 'problems' && !filtered ? 'Ningún recurso tiene problemas ahora.' : 'Ningún recurso coincide. Prueba con el ID (#12), parte del nombre o la IP.'}</p>
          ) : view === 'list' ? (
            <InfraTable rows={rows} timelines={timelines24} onOpen={open} />
          ) : (
            <div className="grid gap-3 p-3 md:grid-cols-2 2xl:grid-cols-3">
              {groups
                .filter((g) => g.server || g.children.length)
                .map((g) => (
                  <ServerCard key={g.server?.id ?? 'sin-servidor'} server={g.server} children={g.children} timeline={g.server ? timelines24.get(g.server.id) : undefined} windowFrom={window24} onOpen={open} />
                ))}
            </div>
          )}
        </section>

        <aside className="space-y-4">
          <IncidentsPanel resources={data.resources} onOpen={open} />
          <NetworkPanel onOpen={open} />
        </aside>
      </div>

      <UptimePanel resources={data.resources} timelines={timelinesRange} range={range} onRange={setRange} onOpen={open} />

      {selected && <ResourceDrawer key={selected.id} resource={selected} resources={data.resources} onSelect={open} onClose={() => open(null)} />}
    </>
  )
}
