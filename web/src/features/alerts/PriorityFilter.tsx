import { Select } from '../../components/ui'
import { priorityInfo } from '../../lib/status'
import type { Alert, Priority } from '../../lib/types'

export type PriorityFilterValue = Priority | 'all'

/** De mayor a menor gravedad, como se lee en un centro de alertas. */
export const PRIORITY_ORDER: Priority[] = ['Critical', 'High', 'Medium', 'Low']

/** Selector de nivel de prioridad, con cuántas alertas hay en cada nivel. */
export function PriorityFilter({ value, onChange, alerts, className }: {
  value: PriorityFilterValue
  onChange: (v: PriorityFilterValue) => void
  alerts: Alert[]
  className?: string
}) {
  const count = (p: Priority) => alerts.filter((a) => a.priority === p).length
  return (
    <Select
      value={value}
      onChange={(e) => onChange(e.target.value as PriorityFilterValue)}
      aria-label="Filtrar por nivel de prioridad"
      className={className ?? 'w-auto'}
    >
      <option value="all">Todas las prioridades ({alerts.length})</option>
      {PRIORITY_ORDER.map((p) => (
        <option key={p} value={p}>
          {priorityInfo[p].label} ({count(p)})
        </option>
      ))}
    </Select>
  )
}

/** La prioridad más grave presente (para el color del contador de la campana). */
export function highestPriority(alerts: Alert[]): Priority | null {
  return PRIORITY_ORDER.find((p) => alerts.some((a) => a.priority === p)) ?? null
}
