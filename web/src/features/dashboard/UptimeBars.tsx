import { fmtDuration, fmtWhen } from '../../lib/format'
import { fmtUptime, percentColor, uptimeStats } from '../../lib/uptime'
import type { Timeline } from '../../lib/types'

const pct = (value: number, from: number, to: number) => `${(((value - from) / Math.max(to - from, 1)) * 100).toFixed(3)}%`

/**
 * Línea de tiempo continua de disponibilidad (estilo Datadog / Better Stack):
 * verde = en línea, rojo = caída confirmada, franja rayada tenue = todavía no se vigilaba.
 */
export function UptimeTrack({ timeline, height = 10, windowFrom }: { timeline: Timeline | undefined; height?: number; windowFrom?: number }) {
  const raw = uptimeStats(timeline)
  if (!raw) return <div className="w-full animate-pulse rounded-full bg-sunken" style={{ height }} aria-hidden />
  // Ventana visible: si toda la tabla empezó a vigilarse después del inicio del rango, la escala arranca ahí.
  const s = windowFrom && windowFrom > raw.from ? { ...raw, from: windowFrom } : raw

  const label =
    s.percent == null
      ? 'Sin datos todavía en este rango'
      : `Disponibilidad ${fmtUptime(s.percent)}, ${s.downs.length} caídas, ${fmtDuration(s.downMs / 1000)} caído`

  return (
    <div className="relative w-full overflow-hidden rounded-full" style={{ height, background: 'var(--line-soft)' }} role="img" aria-label={label}>
      {/* Tramo sin vigilar: rayado tenue */}
      <span
        className="absolute inset-y-0 left-0"
        style={{
          width: s.observedFrom == null ? '100%' : pct(Math.max(s.observedFrom, s.from), s.from, s.to),
          background: 'repeating-linear-gradient(135deg, transparent 0 4px, color-mix(in oklab, var(--faint) 22%, transparent) 4px 5px)',
        }}
        title="Todavía no se vigilaba"
      />
      {/* Tramo vigilado: en línea */}
      {s.observedFrom != null && (
        <span className="absolute inset-y-0 right-0" style={{ left: pct(Math.max(s.observedFrom, s.from), s.from, s.to), background: 'var(--ok)', opacity: 0.85 }} />
      )}
      {/* Caídas confirmadas */}
      {s.downs.map((d, i) => (
        <span
          key={i}
          className="absolute inset-y-0"
          style={{ left: pct(Math.max(d.start, s.from), s.from, s.to), width: `max(3px, calc(${pct(d.end, s.from, s.to)} - ${pct(Math.max(d.start, s.from), s.from, s.to)}))`, background: 'var(--down)' }}
          title={`Caída desde ${fmtWhen(new Date(d.start).toISOString())}${d.open ? ', sigue caído' : ` hasta ${fmtWhen(new Date(d.end).toISOString())}`} (${fmtDuration((d.end - d.start) / 1000)})`}
        />
      ))}
    </div>
  )
}

/** Línea de tiempo con el porcentaje a la derecha (tarjetas y tabla del panel). */
export function UptimeBars({ timeline, height = 8, showPercent = true, windowFrom }: { timeline: Timeline | undefined; count?: number; height?: number; showPercent?: boolean; windowFrom?: number }) {
  const s = uptimeStats(timeline)
  return (
    <div className="flex items-center gap-3">
      <div className="min-w-0 flex-1">
        <UptimeTrack timeline={timeline} height={height} windowFrom={windowFrom} />
      </div>
      {showPercent && (
        <span className="w-[58px] text-right text-[12px] font-semibold tabular-nums" style={{ color: percentColor(s?.percent ?? null) }}>
          {fmtUptime(s?.percent ?? null)}
        </span>
      )}
    </div>
  )
}
