import { Activity, Database, Globe, Server, Siren } from 'lucide-react'
import type { ReactNode } from 'react'
import { softOf } from '../../components/ui'
import { fmtPercent, plural } from '../../lib/format'
import type { Dashboard, Kind, ResourceStatus } from '../../lib/types'
import type { Tab } from './tabs'

const isUp = (r: ResourceStatus) => r.status === 'Up' || r.status === 'Slow'

/** Indicadores al estilo del Sistema de Tickets: ícono en cuadro de color, cifra y subtítulo. Al hacer clic filtran. */
export function KpiStrip({ data, onPick }: { data: Dashboard; onPick: (tab: Tab) => void }) {
  const active = data.resources.filter((r) => r.isActive)
  const byKind = (kind: Kind) => {
    const list = active.filter((r) => r.kind === kind)
    return { up: list.filter(isUp).length, total: list.length, down: list.filter((r) => r.status === 'Down').length }
  }
  const servers = byKind('Server')
  const sites = byKind('Website')
  const dbs = byKind('Database')

  return (
    <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">
      <Kpi icon={<Server />} color="var(--accent)" label="Servidores en línea" value={`${servers.up} de ${servers.total}`} sub={servers.down ? plural(servers.down, 'caído', 'caídos') : 'Sin caídas'} danger={servers.down > 0} onClick={() => onPick('servers')} />
      <Kpi icon={<Globe />} color="var(--confirm)" label="Sitios web en línea" value={`${sites.up} de ${sites.total}`} sub={sites.down ? plural(sites.down, 'caído', 'caídos') : 'Sin caídas'} danger={sites.down > 0} onClick={() => onPick('sites')} />
      <Kpi icon={<Database />} color="var(--warn)" label="Bases de datos" value={`${dbs.up} de ${dbs.total}`} sub={data.paused ? `${data.paused} en pausa` : dbs.down ? plural(dbs.down, 'caída', 'caídas') : 'Sin caídas'} danger={dbs.down > 0} onClick={() => onPick('databases')} />
      <Kpi icon={<Siren />} color="var(--down)" label="Alertas activas" value={String(data.activeAlerts)} sub={data.unacknowledgedAlerts ? `${data.unacknowledgedAlerts} sin revisar` : 'Todas revisadas'} danger={data.unacknowledgedAlerts > 0} onClick={() => onPick('problems')} />
      <Kpi icon={<Activity />} color="var(--ok)" label="Disponibilidad hoy" value={fmtPercent(data.availability24h)} sub={data.openIncidents ? plural(data.openIncidents, 'caída abierta', 'caídas abiertas') : 'Sin caídas abiertas'} onClick={() => onPick('problems')} />
    </div>
  )
}

function Kpi({ icon, color, label, value, sub, danger, onClick }: {
  icon: ReactNode
  color: string
  label: string
  value: string
  sub: string
  danger?: boolean
  onClick: () => void
}) {
  return (
    <button onClick={onClick} className="flex items-center gap-2.5 rounded-lg border border-line bg-raised px-3.5 py-3 text-left shadow-card transition-colors hover:border-accent">
      <span className="grid size-8 shrink-0 place-items-center rounded-lg [&>svg]:size-4" style={{ background: softOf(color), color }} aria-hidden>
        {icon}
      </span>
      <span className="min-w-0">
        <span className="block text-[12px] font-medium text-muted">{label}</span>
        <span className="block text-[20px] leading-tight font-bold tabular-nums" style={danger ? { color: 'var(--down)' } : undefined}>
          {value}
        </span>
        <span className="block truncate text-[11.5px] text-faint">{sub}</span>
      </span>
    </button>
  )
}
