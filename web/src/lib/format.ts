const locale = 'es-DO'

const time = new Intl.DateTimeFormat(locale, { hour: '2-digit', minute: '2-digit', hour12: false })
const dateTime = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hour12: false })
const percent = new Intl.NumberFormat(locale, { minimumFractionDigits: 1, maximumFractionDigits: 2 })

export const fmtTime = (iso: string | null | undefined) => (iso ? time.format(new Date(iso)) : '—')

/** Hoy → "10:42"; otro día → "18 nov, 10:42". */
export function fmtWhen(iso: string | null | undefined): string {
  if (!iso) return '—'
  const d = new Date(iso)
  const now = new Date()
  return d.toDateString() === now.toDateString() ? time.format(d) : dateTime.format(d)
}

export const fmtPercent = (value: number | null | undefined) => (value == null ? 'sin datos' : `${percent.format(value)} %`)

export function fmtMs(ms: number | null | undefined): string {
  if (ms == null) return '—'
  if (ms < 1) return '<1 ms'
  if (ms < 1000) return `${Math.round(ms)} ms`
  return `${(ms / 1000).toFixed(1)} s`
}

/** 75 → "1 min 15 s"; 3 900 → "1 h 5 min". */
export function fmtDuration(seconds: number): string {
  const s = Math.max(0, Math.round(seconds))
  if (s < 60) return `${s} s`
  const m = Math.floor(s / 60)
  if (m < 60) return s % 60 ? `${m} min ${s % 60} s` : `${m} min`
  const h = Math.floor(m / 60)
  if (h < 48) return m % 60 ? `${h} h ${m % 60} min` : `${h} h`
  const d = Math.floor(h / 24)
  return h % 24 ? `${d} d ${h % 24} h` : `${d} d`
}

/** "hace 3 min", "hace 2 h", "hace 4 d". */
export function fmtAgo(iso: string | null | undefined): string {
  if (!iso) return 'nunca'
  const seconds = (Date.now() - new Date(iso).getTime()) / 1000
  if (seconds < 45) return 'hace un momento'
  return `hace ${fmtDuration(seconds).replace(/ \d+ s$/, '')}`
}

export const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
