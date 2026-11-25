import { useQuery } from '@tanstack/react-query'
import { X } from 'lucide-react'
import type { ReactNode } from 'react'
import { ResourcePicker } from '../../components/ResourcePicker'
import { Input, Select, cx } from '../../components/ui'
import { api, type HistoryQuery } from '../../lib/api'

/**
 * Filtros de fecha y recurso para Historial y Alertas.
 * Viven en la dirección de la página (desde, hasta, recurso, duracion), así el enlace se puede guardar.
 */
export interface HistoryFilterState {
  /** Fechas locales "AAAA-MM-DD" (hasta incluye todo ese día). */
  from: string
  to: string
  resourceId: number | null
  minMinutes: number | null
}

const isDate = (v: string | null): v is string => !!v && /^\d{4}-\d{2}-\d{2}$/.test(v)

export function readHistoryFilters(params: URLSearchParams): HistoryFilterState {
  const id = Number(params.get('recurso'))
  const min = Number(params.get('duracion'))
  return {
    from: isDate(params.get('desde')) ? params.get('desde')! : '',
    to: isDate(params.get('hasta')) ? params.get('hasta')! : '',
    resourceId: Number.isInteger(id) && id > 0 ? id : null,
    minMinutes: Number.isInteger(min) && min > 0 ? min : null,
  }
}

export function writeHistoryFilters(params: URLSearchParams, f: HistoryFilterState): URLSearchParams {
  const next = new URLSearchParams(params)
  for (const k of ['desde', 'hasta', 'recurso', 'duracion']) next.delete(k)
  if (f.from) next.set('desde', f.from)
  if (f.to) next.set('hasta', f.to)
  if (f.resourceId) next.set('recurso', String(f.resourceId))
  if (f.minMinutes) next.set('duracion', String(f.minMinutes))
  return next
}

/** Fecha local "AAAA-MM-DD" → inicio de ese día en ISO (UTC). */
const startOfDay = (d: string) => new Date(`${d}T00:00:00`).toISOString()
const addDays = (d: string, n: number) => {
  const x = new Date(`${d}T00:00:00`)
  x.setDate(x.getDate() + n)
  return x
}
const localDate = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`

/** Lo que se envía a la API: "hasta" incluye el día completo. */
export function toQuery(f: HistoryFilterState): HistoryQuery {
  return {
    from: f.from ? startOfDay(f.from) : undefined,
    to: f.to ? addDays(f.to, 1).toISOString() : undefined,
    resourceId: f.resourceId ?? undefined,
    minMinutes: f.minMinutes ?? undefined,
  }
}

export const hasHistoryFilters = (f: HistoryFilterState) => !!(f.from || f.to || f.resourceId || f.minMinutes)

/** Error de rango para mostrar al lado de las fechas (antes de llamar a la API). */
export function rangeError(f: HistoryFilterState): string | null {
  return f.from && f.to && f.from > f.to ? 'La fecha "desde" no puede ser posterior a "hasta".' : null
}

const PRESETS: { label: string; days: number }[] = [
  { label: 'Hoy', days: 0 },
  { label: 'Últimos 7 días', days: 6 },
  { label: 'Últimos 30 días', days: 29 },
]

const DURATIONS = [5, 15, 30, 60, 240]

function Label({ children, htmlFor }: { children: ReactNode; htmlFor: string }) {
  return (
    <label htmlFor={htmlFor} className="mb-1 block text-[12px] font-semibold text-muted">
      {children}
    </label>
  )
}

export function HistoryFilterBar({ value, onChange, showDuration = false, extra }: {
  value: HistoryFilterState
  onChange: (f: HistoryFilterState) => void
  showDuration?: boolean
  /** Controles adicionales de cada página (por ejemplo, el estado de las alertas). */
  extra?: ReactNode
}) {
  const { data } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard, staleTime: 30_000 })
  const resources = [...(data?.resources ?? [])].sort((a, b) => a.name.localeCompare(b.name, 'es'))
  const today = localDate(new Date())
  const set = (patch: Partial<HistoryFilterState>) => onChange({ ...value, ...patch })
  const error = rangeError(value)
  const activePreset = PRESETS.find((p) => value.to === today && value.from === localDate(addDays(today, -p.days)))

  return (
    <section className="mb-5 rounded-lg border border-line bg-raised px-4 py-3.5 shadow-card" aria-label="Búsqueda avanzada">
      <div className="mb-3 flex flex-wrap items-center gap-1.5">
        <span className="mr-1 text-[12px] font-semibold text-muted">Período:</span>
        {PRESETS.map((p) => (
          <button
            key={p.label}
            type="button"
            aria-pressed={activePreset === p}
            onClick={() => set({ from: localDate(addDays(today, -p.days)), to: today })}
            className={cx(
              'h-7 rounded-[5px] border px-2.5 text-[12.5px] font-medium',
              activePreset === p ? 'border-accent bg-accent-soft text-accent' : 'border-line text-muted hover:text-text',
            )}
          >
            {p.label}
          </button>
        ))}
        {hasHistoryFilters(value) && (
          <button
            type="button"
            onClick={() => onChange({ from: '', to: '', resourceId: null, minMinutes: null })}
            className="ml-auto inline-flex h-7 items-center gap-1 rounded-[5px] px-2 text-[12.5px] font-semibold text-accent hover:bg-hover"
          >
            <X className="size-3.5" aria-hidden />
            Limpiar filtros
          </button>
        )}
      </div>

      <div className={cx('grid gap-3 sm:grid-cols-2', showDuration || extra ? 'lg:grid-cols-[1fr_1fr_1.8fr_1fr]' : 'lg:grid-cols-[1fr_1fr_1.8fr]')}>
        <div>
          <Label htmlFor="f-desde">Desde</Label>
          <Input id="f-desde" type="date" className="h-8" max={today} value={value.from} onChange={(e) => set({ from: e.target.value })} />
        </div>
        <div>
          <Label htmlFor="f-hasta">Hasta (incluido)</Label>
          <Input id="f-hasta" type="date" className="h-8" max={today} value={value.to} onChange={(e) => set({ to: e.target.value })} />
        </div>
        <div>
          <span className="mb-1 block text-[12px] font-semibold text-muted">Recurso</span>
          <ResourcePicker
            label="Recurso"
            resources={resources}
            selected={resources.find((r) => r.id === value.resourceId) ?? null}
            onSelect={(r) => set({ resourceId: r?.id ?? null })}
          />
        </div>
        {showDuration && (
          <div>
            <Label htmlFor="f-duracion">Duró al menos</Label>
            <Select id="f-duracion" value={value.minMinutes ?? ''} onChange={(e) => set({ minMinutes: e.target.value ? Number(e.target.value) : null })}>
              <option value="">Cualquier duración</option>
              {DURATIONS.map((m) => (
                <option key={m} value={m}>{m < 60 ? `${m} minutos` : `${m / 60} ${m === 60 ? 'hora' : 'horas'}`}</option>
              ))}
            </Select>
          </div>
        )}
        {extra}
      </div>
      {error && <p className="mt-2 text-[12px] text-down" role="alert">{error}</p>}
    </section>
  )
}
