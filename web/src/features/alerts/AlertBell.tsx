import * as Popover from '@radix-ui/react-popover'
import { useQuery } from '@tanstack/react-query'
import { Bell } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import { Badge } from '../../components/ui'
import { api } from '../../lib/api'
import { fmtWhen } from '../../lib/format'
import { priorityInfo } from '../../lib/status'
import { PriorityFilter, highestPriority, type PriorityFilterValue } from './PriorityFilter'

/**
 * Campana de la barra superior: alertas activas con un selector de nivel de prioridad.
 * El contador toma el color de la alerta más grave sin revisar.
 */
export function AlertBell() {
  const [open, setOpen] = useState(false)
  const [filter, setFilter] = useState<PriorityFilterValue>('all')
  const { data } = useQuery({ queryKey: ['alerts', 'active'], queryFn: () => api.alerts(true, 50), refetchInterval: 30_000 })

  const alerts = data ?? []
  const unread = alerts.filter((a) => !a.acknowledgedAt)
  const worst = highestPriority(unread)
  const visible = filter === 'all' ? alerts : alerts.filter((a) => a.priority === filter)

  return (
    <Popover.Root open={open} onOpenChange={setOpen}>
      <Popover.Trigger asChild>
        <button
          className="relative inline-grid size-8 place-items-center rounded-md text-muted hover:bg-hover hover:text-text"
          aria-label={unread.length ? `${unread.length} alertas sin revisar` : 'Alertas'}
        >
          <Bell className="size-4" />
          {unread.length > 0 && (
            <span
              className="absolute -top-0.5 -right-1 min-w-4 rounded-lg px-1 text-center text-[10px] leading-4 font-bold text-white"
              style={{ background: worst ? priorityInfo[worst].color : 'var(--down)' }}
            >
              {unread.length}
            </span>
          )}
        </button>
      </Popover.Trigger>

      <Popover.Portal>
        <Popover.Content align="end" sideOffset={6} className="z-50 w-[380px] max-w-[calc(100vw-24px)] rounded-lg border border-line bg-raised shadow-pop focus:outline-none">
          <div className="flex items-center justify-between gap-3 border-b border-line px-4 py-2.5">
            <p className="text-[13px] font-semibold whitespace-nowrap">Alertas activas</p>
            <PriorityFilter value={filter} onChange={setFilter} alerts={alerts} className="h-[28px] w-[190px] text-[12px]" />
          </div>

          {visible.length > 0 ? (
            <ul className="max-h-[380px] overflow-y-auto">
              {visible.map((a) => (
                <li key={a.id}>
                  <Link
                    to={`/recursos/${a.resourceId}`}
                    onClick={() => setOpen(false)}
                    className="flex items-start gap-3 border-b border-line px-4 py-3 last:border-0 hover:bg-hover"
                  >
                    <span className="min-w-0 flex-1">
                      <span className="flex items-center justify-between gap-2">
                        <span className="truncate text-[12.5px] font-semibold">{a.resourceName}</span>
                        <Badge color={priorityInfo[a.priority].color}>{priorityInfo[a.priority].label}</Badge>
                      </span>
                      <span className="mt-0.5 block text-[12px] text-faint">
                        {fmtWhen(a.createdAt)}
                        {a.acknowledgedAt ? `, enterado por ${a.acknowledgedBy}` : ', sin revisar'}
                      </span>
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          ) : (
            <p className="px-4 py-6 text-center text-[12.5px] text-faint">
              {alerts.length === 0 ? 'No hay alertas activas.' : `No hay alertas de prioridad ${priorityInfo[filter as keyof typeof priorityInfo]?.label.toLowerCase()}.`}
            </p>
          )}

          <div className="border-t border-line p-1">
            <Link
              to="/alertas"
              onClick={() => setOpen(false)}
              className="block rounded-md px-3 py-2 text-center text-[12.5px] font-semibold text-accent hover:bg-hover"
            >
              Abrir el centro de alertas
            </Link>
          </div>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  )
}
