import { HostLink } from '../../components/links'
import { ArrowDownWideNarrow, ArrowUpAZ } from 'lucide-react'
import { useMemo, useState } from 'react'
import { KindIcon } from '../../components/brand'
import { Segmented, StatusChip, cx } from '../../components/ui'
import { fmtDuration, fmtTime, fmtWhen, plural } from '../../lib/format'
import { fmtUptime, percentColor, uptimeStats, type UptimeStats } from '../../lib/uptime'
import type { ResourceStatus, Timeline } from '../../lib/types'
import { UptimeTrack } from './UptimeBars'

export type UptimeRange = '24h' | '7d' | '30d'
type Scope = 'main' | 'all'
type Sort = 'worst' | 'name'

/**
 * Panel de disponibilidad: resumen del rango y una fila por recurso con su porcentaje,
 * su línea de tiempo continua, cuántas caídas tuvo y cuánto tiempo estuvo caído.
 */
export function UptimePanel({ resources, timelines, range, onRange, onOpen }: {
  resources: ResourceStatus[]
  timelines: Map<number, Timeline>
  range: UptimeRange
  onRange: (r: UptimeRange) => void
  onOpen: (id: number) => void
}) {
  const [scope, setScope] = useState<Scope>('main')
  const [sort, setSort] = useState<Sort>('worst')

  const rows = useMemo(() => {
    const list = resources
      .filter((r) => r.isActive && (scope === 'all' || r.kind === 'Server' || r.parentId == null))
      .map((r) => ({ r, s: uptimeStats(timelines.get(r.id)) }))
    return list.sort((a, b) =>
      sort === 'name'
        ? a.r.name.localeCompare(b.r.name, 'es')
        : (a.s?.percent ?? 101) - (b.s?.percent ?? 101) || (b.s?.downMs ?? 0) - (a.s?.downMs ?? 0) || a.r.name.localeCompare(b.r.name, 'es'),
    )
  }, [resources, timelines, scope, sort])

  const summary = summarize(rows.map((x) => x.s), rows)
  const sample = rows.find((x) => x.s)?.s
  // Si todo empezó a vigilarse dentro del rango, la escala arranca en el primer dato (no queda media barra vacía).
  const firstObserved = Math.min(...rows.map((x) => x.s?.observedFrom ?? Infinity))
  const windowFrom = sample && Number.isFinite(firstObserved) && firstObserved > sample.from ? firstObserved : undefined
  const axis = sample ? axisLabels({ ...sample, from: windowFrom ?? sample.from }, range) : null

  return (
    <section className="rounded-lg border border-line bg-raised shadow-card">
      <header className="flex flex-wrap items-center justify-between gap-3 border-b border-line px-4 py-2.5">
        <div>
          <h2 className="text-[13px] font-semibold">Disponibilidad</h2>
          <p className="text-[12px] text-faint">
            Tiempo en línea descontando solo las caídas confirmadas
            {windowFrom ? `. Hay datos desde ${fmtWhen(new Date(windowFrom).toISOString())}.` : '.'}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Segmented
            label="Recursos"
            value={scope}
            onChange={setScope}
            options={[
              { value: 'main', label: 'Servidores' },
              { value: 'all', label: 'Todos' },
            ]}
          />
          <Segmented
            label="Rango"
            value={range}
            onChange={onRange}
            options={[
              { value: '24h', label: '24 h' },
              { value: '7d', label: '7 días' },
              { value: '30d', label: '30 días' },
            ]}
          />
        </div>
      </header>

      {/* Resumen del rango */}
      <div className="grid grid-cols-2 border-b border-line md:grid-cols-4">
        <Metric label="Disponibilidad promedio" value={fmtUptime(summary.average)} color={percentColor(summary.average)} />
        <Metric label="Caídas confirmadas" value={String(summary.downs)} color={summary.downs ? 'var(--down)' : undefined} />
        <Metric label="Tiempo total caído" value={summary.downMs ? fmtDuration(summary.downMs / 1000) : 'Ninguno'} />
        <Metric label="Más afectado" value={summary.worst ?? 'Ninguno'} sub={summary.worstDetail} last />
      </div>

      <div className="overflow-x-auto">
        <table className="w-full min-w-[760px] border-collapse text-left text-[13px]">
          <thead>
            <tr className="border-b border-line bg-sunken text-[11.5px] whitespace-nowrap text-faint">
              <th className="px-4 py-[7px] font-semibold">
                <button className="inline-flex items-center gap-1 hover:text-text" onClick={() => setSort(sort === 'worst' ? 'name' : 'worst')} title="Cambiar orden">
                  Recurso
                  {sort === 'name' ? <ArrowUpAZ className="size-3.5" aria-hidden /> : <ArrowDownWideNarrow className="size-3.5" aria-hidden />}
                  <span className="font-normal">{sort === 'name' ? '(por nombre)' : '(más afectados primero)'}</span>
                </button>
              </th>
              <th className="px-2.5 py-[7px] font-semibold">Estado</th>
              <th className="px-2.5 py-[7px] text-right font-semibold">Disponibilidad</th>
              <th className="w-[42%] px-4 py-[7px] font-semibold">
                <span className="flex justify-between font-normal">
                  <span>{axis?.[0]}</span>
                  <span className="hidden md:inline">{axis?.[1]}</span>
                  <span>{axis?.[2]}</span>
                </span>
              </th>
              <th className="px-2.5 py-[7px] text-right font-semibold">Caídas</th>
              <th className="px-4 py-[7px] text-right font-semibold">Tiempo caído</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(({ r, s }) => (
              <tr
                key={r.id}
                tabIndex={0}
                onClick={() => onOpen(r.id)}
                onKeyDown={(e) => (e.key === 'Enter' || e.key === ' ') && (e.preventDefault(), onOpen(r.id))}
                className="cursor-pointer border-b border-line last:border-0 hover:bg-hover focus-visible:bg-hover"
              >
                <td className="max-w-[260px] px-4 py-2">
                  <span className="flex min-w-0 items-center gap-2">
                    <KindIcon kind={r.kind} className="size-[15px] shrink-0 text-faint" />
                    <span className="min-w-0">
                      <span className="block truncate font-semibold">{r.name}</span>
                      <span className="block truncate text-[11.5px] text-faint type-data"><HostLink resource={r} /></span>
                    </span>
                  </span>
                </td>
                <td className="px-2.5 py-2 whitespace-nowrap">
                  <StatusChip resource={r} />
                </td>
                <td className="px-2.5 py-2 text-right">
                  <span className="text-[14px] font-bold tabular-nums" style={{ color: percentColor(s?.percent ?? null) }}>
                    {fmtUptime(s?.percent ?? null)}
                  </span>
                </td>
                <td className="px-4 py-2">
                  <UptimeTrack timeline={timelines.get(r.id)} height={10} windowFrom={windowFrom} />
                </td>
                <td className={cx('px-2.5 py-2 text-right tabular-nums', s?.downs.length ? 'font-semibold text-down' : 'text-faint')}>{s?.downs.length ?? 0}</td>
                <td className="px-4 py-2 text-right whitespace-nowrap text-muted tabular-nums">{s?.downMs ? fmtDuration(s.downMs / 1000) : '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <footer className="flex flex-wrap items-center gap-x-5 gap-y-1.5 border-t border-line px-4 py-2 text-[11.5px] text-faint">
        <Legend color="var(--ok)" label="En línea" />
        <Legend color="var(--down)" label="Caída confirmada" />
        <span className="flex items-center gap-1.5">
          <span
            className="h-2 w-5 rounded-full"
            style={{ background: 'repeating-linear-gradient(135deg, var(--line-soft) 0 4px, color-mix(in oklab, var(--faint) 30%, transparent) 4px 5px)' }}
            aria-hidden
          />
          Todavía no se vigilaba
        </span>
        <span className="ml-auto">Verde desde 99,9 %, ámbar desde 99 %, rojo por debajo.</span>
      </footer>
    </section>
  )
}

function Metric({ label, value, sub, color, last }: { label: string; value: string; sub?: string; color?: string; last?: boolean }) {
  return (
    <div className={cx('min-w-0 px-4 py-3', !last && 'md:border-r md:border-line')}>
      <p className="text-[12px] text-faint">{label}</p>
      <p className="mt-0.5 truncate text-[18px] leading-tight font-bold tabular-nums" style={color ? { color } : undefined} title={value}>
        {value}
      </p>
      {sub && <p className="truncate text-[11.5px] text-faint">{sub}</p>}
    </div>
  )
}

function Legend({ color, label }: { color: string; label: string }) {
  return (
    <span className="flex items-center gap-1.5">
      <span className="h-2 w-5 rounded-full" style={{ background: color }} aria-hidden />
      {label}
    </span>
  )
}

function summarize(stats: (UptimeStats | null)[], rows: { r: ResourceStatus; s: UptimeStats | null }[]) {
  const withData = stats.filter((s): s is UptimeStats => s != null && s.percent != null)
  const average = withData.length ? withData.reduce((sum, s) => sum + s.percent!, 0) / withData.length : null
  const downs = withData.reduce((n, s) => n + s.downs.length, 0)
  const downMs = withData.reduce((n, s) => n + s.downMs, 0)
  const worstRow = rows.filter((x) => x.s?.downMs).sort((a, b) => b.s!.downMs - a.s!.downMs)[0]
  return {
    average,
    downs,
    downMs,
    worst: worstRow?.r.name ?? null,
    worstDetail: worstRow ? `${plural(worstRow.s!.downs.length, 'caída', 'caídas')}, ${fmtDuration(worstRow.s!.downMs / 1000)}` : undefined,
  }
}

/** Etiquetas del eje de tiempo: inicio, mitad y "ahora". */
function axisLabels(s: UptimeStats, range: UptimeRange): [string, string, string] {
  const fmt = (ms: number) => (range === '24h' ? fmtTime(new Date(ms).toISOString()) : fmtWhen(new Date(ms).toISOString()))
  return [fmt(s.from), fmt((s.from + s.to) / 2), 'Ahora']
}
