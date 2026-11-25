import { useQuery } from '@tanstack/react-query'
import { ChevronRight, CircleCheck } from 'lucide-react'
import { Link } from 'react-router'
import { ResourceIcon } from '../../components/brand'
import { api } from '../../lib/api'
import { fmtDuration, fmtWhen } from '../../lib/format'
import { needsAttention, priorityInfo, statusLabel } from '../../lib/status'
import type { ResourceStatus } from '../../lib/types'

/** Columna derecha: lo que requiere atención ahora y las alertas activas. */
export function IncidentsPanel({ resources, onOpen }: { resources: ResourceStatus[]; onOpen: (id: number) => void }) {
  const { data: alerts } = useQuery({ queryKey: ['alerts', 'active'], queryFn: () => api.alerts(true, 5) })
  const order = { Down: 0, Suspect: 1, Recovering: 2, Slow: 3, Up: 4, Pending: 5, Paused: 6 } as const
  const attention = resources.filter(needsAttention).sort((a, b) => order[a.status] - order[b.status] || a.name.localeCompare(b.name))

  return (
    <div className="space-y-4">
      <section className="rounded-lg border border-line bg-raised shadow-card">
        <header className="flex items-center justify-between border-b border-line px-4 py-2.5">
          <h2 className="text-[13px] font-semibold">Requiere atención</h2>
          <span className="rounded-full bg-sunken px-2 py-0.5 text-[12px] text-muted tabular-nums">{attention.length}</span>
        </header>
        {attention.length === 0 ? (
          <p className="flex items-center gap-2 px-4 py-5 text-[13px] text-muted">
            <CircleCheck className="size-4 text-ok" aria-hidden />
            Todos los recursos responden con normalidad.
          </p>
        ) : (
          <ul className="divide-y divide-line">
            {attention.map((r) => (
              <li key={r.id}>
                <button onClick={() => onOpen(r.id)} className="group flex w-full items-start gap-3 px-4 py-3 text-left hover:bg-hover">
                  <ResourceIcon resource={r} size="sm" />
                  <span className="min-w-0 flex-1">
                    <span className="flex items-baseline justify-between gap-2">
                      <span className="truncate text-[13.5px] font-medium">{r.name}</span>
                      <span className="shrink-0 text-[12px] text-faint">
                        {r.status === 'Down' ? <span className="type-data">{fmtDuration((Date.now() - new Date(r.statusSince).getTime()) / 1000)}</span> : statusLabel(r)}
                      </span>
                    </span>
                    <span className="mt-0.5 block text-[12.5px] leading-snug text-muted">{r.diagnosis?.headline ?? statusLabel(r)}</span>
                  </span>
                  <ChevronRight className="mt-1 size-4 shrink-0 text-faint group-hover:text-accent" aria-hidden />
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section className="rounded-lg border border-line bg-raised shadow-card">
        <header className="flex items-center justify-between border-b border-line px-4 py-2.5">
          <h2 className="text-[13px] font-semibold">Alertas activas</h2>
          <Link to="/alertas" className="text-[12.5px] text-accent hover:underline">
            Ver todas
          </Link>
        </header>
        {alerts && alerts.length > 0 ? (
          <ul className="divide-y divide-line">
            {alerts.map((a) => (
              <li key={a.id} className="flex gap-3 px-4 py-3" style={{ boxShadow: `inset 3px 0 0 ${priorityInfo[a.priority].color}` }}>
                <span className="min-w-0">
                  <span className="block truncate text-[13.5px] font-medium">{a.resourceName}</span>
                  <span className="block text-[12.5px] text-muted">
                    Prioridad {priorityInfo[a.priority].label.toLowerCase()}, {fmtWhen(a.createdAt)}
                  </span>
                </span>
              </li>
            ))}
          </ul>
        ) : (
          <p className="px-4 py-5 text-[13px] text-muted">Sin alertas. Activa la campana de un recurso para recibir avisos.</p>
        )}
      </section>
    </div>
  )
}
