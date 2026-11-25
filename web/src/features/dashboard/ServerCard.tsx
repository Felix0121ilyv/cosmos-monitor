import { TriangleAlert } from 'lucide-react'
import { KindIcon, ResourceIcon } from '../../components/brand'
import { StatusChip, StatusDot, cx, softOf } from '../../components/ui'
import { fmtMs } from '../../lib/format'
import { nodeColor, statusLabel } from '../../lib/status'
import type { ResourceStatus, Timeline } from '../../lib/types'
import { UptimeBars } from './UptimeBars'

/**
 * Tarjeta de un servidor con lo que aloja (sitios y bases).
 * Si es el grupo "sin servidor", `server` es null y solo se listan sus recursos.
 */
export function ServerCard({ server, children, timeline, windowFrom, onOpen }: {
  server: ResourceStatus | null
  children: ResourceStatus[]
  timeline?: Timeline
  windowFrom?: number
  onOpen: (id: number) => void
}) {
  const warning = server && server.isActive && server.diagnosis && (server.diagnosis.level === 'Warning' || server.diagnosis.level === 'Problem') ? server.diagnosis.headline : null

  return (
    <article className="flex flex-col rounded-lg border border-line bg-raised shadow-card">
      {server ? (
        <button onClick={() => onOpen(server.id)} className="flex items-start gap-3 rounded-t-lg px-4 pt-4 pb-3 text-left hover:bg-hover">
          <ResourceIcon resource={server} />
          <span className="min-w-0 flex-1">
            <span className="flex items-center justify-between gap-2">
              <span className="truncate text-[15px] font-semibold">{server.name}</span>
              <StatusBadge resource={server} />
            </span>
            <span className="mt-0.5 flex items-center justify-between gap-2 text-[12.5px] text-muted">
              <span className="truncate type-data">{server.host}</span>
              <span className="shrink-0 type-data">{server.status === 'Down' ? '' : fmtMs(server.lastLatencyMs)}</span>
            </span>
          </span>
        </button>
      ) : (
        <div className="px-4 pt-4 pb-3">
          <p className="text-[15px] font-semibold">Sin servidor asignado</p>
          <p className="text-[12.5px] text-muted">Servicios externos o que aún no se asocian a un servidor</p>
        </div>
      )}

      {warning && (
        <p className="mx-4 mb-3 flex items-start gap-2 rounded-md px-3 py-2 text-[12.5px]" style={{ background: softOf(nodeColor(server!)), color: nodeColor(server!) }}>
          <TriangleAlert className="mt-px size-3.5 shrink-0" aria-hidden />
          {warning}
        </p>
      )}

      {children.length > 0 && (
        <ul className="border-t border-line">
          {children.map((c) => (
            <li key={c.id}>
              <button onClick={() => onOpen(c.id)} className="flex w-full items-center gap-2.5 px-4 py-2 text-left text-[13px] hover:bg-hover">
                <KindIcon kind={c.kind} className="size-[15px] shrink-0 text-faint" />
                <span className="min-w-0 flex-1 truncate">{c.name}</span>
                <span className={cx('flex shrink-0 items-center gap-1.5', c.status === 'Down' ? 'text-down' : 'text-muted')}>
                  <StatusDot color={nodeColor(c)} size={7} />
                  {c.status === 'Down' || !c.isActive || c.pendingPermission ? statusLabel(c) : <span className="type-data">{fmtMs(c.lastLatencyMs)}</span>}
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}

      {server && (
        <div className="mt-auto border-t border-line px-4 py-3">
          <p className="mb-1.5 text-[11.5px] text-faint">Últimas 24 horas</p>
          <UptimeBars timeline={timeline} height={8} windowFrom={windowFrom} />
        </div>
      )}
    </article>
  )
}

/** Misma etiqueta de estado que el resto del sistema (estilo Tickets). */
export const StatusBadge = StatusChip
