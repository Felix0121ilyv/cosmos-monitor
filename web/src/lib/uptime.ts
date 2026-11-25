import type { Timeline } from './types'

export interface UptimeStats {
  /** Inicio y fin del rango (ms). */
  from: number
  to: number
  /** Desde cuándo hay datos dentro del rango (null = todavía nada). */
  observedFrom: number | null
  /** Caídas confirmadas recortadas al rango. */
  downs: { start: number; end: number; open: boolean }[]
  /** Porcentaje en línea del tiempo observado (null si no hay datos). */
  percent: number | null
  downMs: number
  observedMs: number
}

/** Estadísticas de disponibilidad de un recurso en el rango de su línea de tiempo. */
export function uptimeStats(timeline: Timeline | undefined): UptimeStats | null {
  if (!timeline) return null

  const from = new Date(timeline.from).getTime()
  const to = new Date(timeline.to).getTime()
  const observedFrom = timeline.observedFrom ? Math.max(from, new Date(timeline.observedFrom).getTime()) : null
  const downs = timeline.down.map((d) => ({
    start: Math.max(from, new Date(d.start).getTime()),
    end: d.end ? Math.min(to, new Date(d.end).getTime()) : to,
    open: d.end == null,
  }))

  const observedMs = observedFrom == null ? 0 : Math.max(0, to - observedFrom)
  const downMs = observedFrom == null ? 0 : downs.reduce((sum, d) => sum + Math.max(0, d.end - Math.max(d.start, observedFrom)), 0)
  const percent = observedMs > 0 ? Math.max(0, Math.min(100, 100 * (1 - downMs / observedMs))) : null

  return { from, to, observedFrom, downs, percent, downMs, observedMs }
}

/** Color del porcentaje: verde ≥ 99,9 %, ámbar ≥ 99 %, rojo por debajo. */
export function percentColor(percent: number | null): string {
  if (percent == null) return 'var(--faint)'
  if (percent >= 99.9) return 'var(--ok)'
  if (percent >= 99) return 'var(--warn)'
  return 'var(--down)'
}

export function fmtUptime(percent: number | null): string {
  if (percent == null) return '—'
  if (percent === 100) return '100 %'
  return `${percent.toFixed(percent >= 99 ? 2 : 1)} %`
}
