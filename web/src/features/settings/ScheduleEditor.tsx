import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import { useEffect, useState } from 'react'
import { useAuth } from '../../app/auth'
import { Button, ErrorList, Select, StatusDot } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { priorityInfo } from '../../lib/status'
import type { MonitorStatus, Priority } from '../../lib/types'

type Key = 'critical' | 'high' | 'medium' | 'low'
const ROWS: { key: Key; priority: Priority }[] = [
  { key: 'critical', priority: 'Critical' },
  { key: 'high', priority: 'High' },
  { key: 'medium', priority: 'Medium' },
  { key: 'low', priority: 'Low' },
]

/** "30 segundos", "1 minuto", "4 minutos", "1 min 15 s". */
function fmtInterval(seconds: number): string {
  if (seconds < 60) return `${seconds} segundos`
  if (seconds % 60 === 0) return seconds === 60 ? '1 minuto' : `${seconds / 60} minutos`
  const m = Math.floor(seconds / 60)
  return `${m} min ${seconds % 60} s`
}

/**
 * Selector de "cada cuánto se revisa un recurso", uno por prioridad.
 * El Administrador lo cambia; el Visor solo lo ve. Se aplica sin reiniciar.
 */
export function ScheduleEditor({ status }: { status: MonitorStatus }) {
  const { isAdmin } = useAuth()
  const queryClient = useQueryClient()
  const s = status.schedule
  const p = status.policy
  const saved = { critical: s.critical, high: s.high, medium: s.medium, low: s.low }
  const [draft, setDraft] = useState(saved)
  const [done, setDone] = useState(false)
  useEffect(() => setDraft({ critical: s.critical, high: s.high, medium: s.medium, low: s.low }), [s.critical, s.high, s.medium, s.low])

  const { data: dashboard } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard, staleTime: 30_000 })
  const countOf = (pr: Priority) => dashboard?.resources.filter((r) => r.isActive && r.priority === pr).length ?? 0

  const save = useMutation({
    mutationFn: () => api.updateSchedule(draft),
    onSuccess: () => {
      setDone(true)
      queryClient.invalidateQueries({ queryKey: ['monitor'] })
    },
  })

  const dirty = ROWS.some((r) => draft[r.key] !== saved[r.key])
  // Peor caso para detectar una caída: el intervalo + los reintentos que la confirman.
  const confirmSeconds = (p.failuresToConfirmDown - 1) * p.retryIntervalSeconds

  return (
    <div>
      <div className="mb-2 flex flex-wrap items-baseline justify-between gap-2">
        <h3 className="text-[13.5px] font-semibold">Cada cuánto se revisa un recurso</h3>
        <span className="text-[12px] text-faint">Según su prioridad. De 30 segundos a 5 minutos.</span>
      </div>

      <div className="overflow-hidden rounded-lg border border-line">
        {ROWS.map(({ key, priority }) => {
          const info = priorityInfo[priority]
          const n = countOf(priority)
          return (
            <div key={key} className="grid items-center gap-x-4 gap-y-1.5 border-b border-line-soft px-4 py-3 last:border-0 sm:grid-cols-[170px_240px_1fr]">
              <div className="flex items-center gap-2">
                <StatusDot color={info.color} size={8} />
                <span className="text-[13px] font-semibold">{info.label}</span>
                <span className="text-[12px] text-faint">{n === 1 ? '1 recurso' : `${n} recursos`}</span>
              </div>
              {isAdmin ? (
                <Select
                  aria-label={`Intervalo para prioridad ${info.label.toLowerCase()}`}
                  value={draft[key]}
                  onChange={(e) => {
                    setDone(false)
                    setDraft({ ...draft, [key]: Number(e.target.value) })
                  }}
                >
                  {s.optionsSeconds.map((o) => (
                    <option key={o} value={o}>
                      Cada {fmtInterval(o)}
                      {o === 60 ? ' (recomendado)' : ''}
                    </option>
                  ))}
                </Select>
              ) : (
                <span className="text-[13px] font-medium">Cada {fmtInterval(draft[key])}</span>
              )}
              <span className="text-[12.5px] text-muted">
                Una caída se detecta hasta <strong className="font-semibold text-text">{fmtInterval(draft[key] + confirmSeconds)}</strong> después de ocurrir.
              </span>
            </div>
          )
        })}
      </div>

      {isAdmin && (
        <div className="mt-3 flex flex-wrap items-center justify-between gap-3">
          <p className="max-w-[62ch] text-[12.5px] text-faint">
            Al detectar una falla, el monitor reintenta cada {p.retryIntervalSeconds} s para confirmarla, sea cual sea el intervalo. Los cambios se aplican sin reiniciar y se guardan en este equipo.
          </p>
          <div className="flex items-center gap-2">
            {done && !dirty && (
              <span className="flex items-center gap-1 text-[12.5px] font-medium text-ok" role="status">
                <CircleCheck className="size-4" aria-hidden />
                Guardado
              </span>
            )}
            <Button disabled={!dirty || save.isPending} onClick={() => setDraft(saved)}>
              Deshacer
            </Button>
            <Button variant="primary" busy={save.isPending} disabled={!dirty} onClick={() => save.mutate()}>
              Guardar intervalos
            </Button>
          </div>
        </div>
      )}
      {save.error && (
        <div className="mt-2">
          <ErrorList messages={save.error instanceof ApiError ? save.error.messages : ['No se pudieron guardar los intervalos.']} />
        </div>
      )}
    </div>
  )
}
