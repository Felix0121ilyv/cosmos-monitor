import { HostLink } from '../../components/links'
import { KindIcon } from '../../components/brand'
import { StatusChip, cx } from '../../components/ui'
import { fmtMs, fmtWhen } from '../../lib/format'
import { kindLabel } from '../../lib/status'
import type { ResourceStatus, Timeline } from '../../lib/types'
import { UptimeBars } from './UptimeBars'

export interface Row {
  resource: ResourceStatus
  child: boolean
}

/**
 * Tabla de recursos con el formato de la tabla de tickets (encabezado gris, filas clicables).
 * El tipo lo indica el ícono (con su nombre al pasar el mouse); "Verificado" solo aparece en pantallas grandes.
 */
export function InfraTable({ rows, timelines, onOpen }: { rows: Row[]; timelines: Map<number, Timeline>; onOpen: (id: number) => void }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[620px] border-collapse text-left text-[13px]">
        <thead>
          <tr className="border-b border-line bg-sunken text-[11.5px] whitespace-nowrap text-faint">
            <th className="w-[56px] py-[7px] pr-1 pl-4 font-semibold">ID</th>
            <th className="px-2.5 py-[7px] font-semibold">Recurso</th>
            <th className="px-2.5 py-[7px] font-semibold">Dirección</th>
            <th className="px-2.5 py-[7px] font-semibold">Estado</th>
            <th className="px-2.5 py-[7px] text-right font-semibold">Latencia</th>
            <th className="hidden px-2.5 py-[7px] font-semibold 2xl:table-cell">Verificado</th>
            <th className="hidden w-[170px] px-4 py-[7px] font-semibold 2xl:table-cell">Últimas 24 h</th>
          </tr>
        </thead>
        <tbody>
          {rows.map(({ resource: r, child }) => (
            <tr
              key={r.id}
              tabIndex={0}
              onClick={() => onOpen(r.id)}
              onKeyDown={(e) => (e.key === 'Enter' || e.key === ' ') && (e.preventDefault(), onOpen(r.id))}
              className={cx('cursor-pointer border-b border-line last:border-0 hover:bg-hover focus-visible:bg-hover', r.status === 'Down' && 'bg-down-soft/40')}
              aria-label={`${r.name}, ${kindLabel[r.kind].toLowerCase()}, abrir diagnóstico`}
            >
              <td className="py-[7px] pr-1 pl-4 text-[12px] text-faint type-data">#{r.id}</td>
              <td className={cx('max-w-[360px] px-2.5 py-[7px]', child && 'pl-8')}>
                <span className="flex min-w-0 items-center gap-2" title={kindLabel[r.kind]}>
                  <KindIcon kind={r.kind} className="size-[15px] shrink-0 text-faint" />
                  <span className={cx('truncate', !child ? 'font-semibold text-accent' : 'font-medium')}>{r.name}</span>
                </span>
                {r.diagnosis && r.diagnosis.level !== 'Ok' && r.diagnosis.level !== 'Unknown' && (
                  <span className="mt-0.5 block truncate pl-[23px] text-[11.5px] text-faint">{r.diagnosis.headline}</span>
                )}
              </td>
              <td className="max-w-[200px] truncate px-2.5 py-[7px] text-muted type-data" title={r.host}>
                <HostLink resource={r} />
              </td>
              <td className="px-2.5 py-[7px] whitespace-nowrap">
                <StatusChip resource={r} />
              </td>
              <td className="px-2.5 py-[7px] text-right whitespace-nowrap type-data">{r.status === 'Down' || !r.isActive ? '—' : fmtMs(r.lastLatencyMs)}</td>
              <td className="hidden px-2.5 py-[7px] whitespace-nowrap text-muted type-data 2xl:table-cell">{fmtWhen(r.lastCheckedAt)}</td>
              <td className="hidden px-4 py-[7px] 2xl:table-cell">
                <UptimeBars timeline={timelines.get(r.id)} count={20} height={12} showPercent={false} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
