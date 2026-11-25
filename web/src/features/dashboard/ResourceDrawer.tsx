import { useQuery } from '@tanstack/react-query'
import { Bell, BellOff } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../app/auth'
import { KindIcon } from '../../components/brand'
import { HostLink } from '../../components/links'
import { Button, Modal, StatusDot } from '../../components/ui'
import { api } from '../../lib/api'
import { fmtMs, fmtWhen } from '../../lib/format'
import { kindLabel, nodeColor, priorityInfo, statusLabel } from '../../lib/status'
import type { LatencyPoint, ResourceStatus } from '../../lib/types'
import { BellDialog } from '../alerts/BellDialog'
import { DiagnosisBlock, ProbeResults } from '../resources/Diagnosis'
import { StatusBadge } from './ServerCard'

/** Panel lateral con el diagnóstico de un recurso, sin salir del panel general. */
export function ResourceDrawer({ resource: r, resources, onSelect, onClose }: {
  resource: ResourceStatus
  resources: ResourceStatus[]
  onSelect: (id: number) => void
  onClose: () => void
}) {
  const { isAdmin } = useAuth()
  const [bellOpen, setBellOpen] = useState(false)
  const children = resources.filter((c) => c.parentId === r.id)
  const muted = r.mutedUntil && new Date(r.mutedUntil) > new Date()

  return (
    <>
      <Modal
        open={!bellOpen}
        onOpenChange={(o) => !o && onClose()}
        side
        title={r.name}
        description={
          <>
            {kindLabel[r.kind]}
            {r.parentName ? ` en ${r.parentName}` : ''}, <HostLink resource={r} />
          </>
        }
      >
        <div className="space-y-6">
          <div className="flex flex-wrap items-center gap-3">
            <StatusBadge resource={r} />
            {r.isActive && <span className="text-[13px] text-muted">desde las {fmtWhen(r.statusSince)}</span>}
            {r.isActive && r.lastCheckedAt && <span className="text-[13px] text-muted">última verificación {fmtWhen(r.lastCheckedAt)}</span>}
          </div>

          <section className="rounded-lg border border-line-soft p-4">
            <h3 className="mb-3 text-[13px] font-medium text-muted">Diagnóstico</h3>
            <DiagnosisBlock diagnosis={r.diagnosis} note={r.status === 'Down' ? r.onCallNote : null} />
          </section>

          {r.isActive && (
            <section>
              <h3 className="mb-2.5 text-[13px] font-medium text-muted">Pruebas de la última verificación</h3>
              <ProbeResults probes={r.lastProbes} />
            </section>
          )}

          {r.isActive && <Sparkline resourceId={r.id} />}

          {children.length > 0 && (
            <section>
              <h3 className="mb-2 text-[13px] font-medium text-muted">Alojados en {r.name}</h3>
              <ul className="divide-y divide-line-soft rounded-lg border border-line-soft">
                {children.map((c) => (
                  <li key={c.id}>
                    <button onClick={() => onSelect(c.id)} className="flex w-full items-center gap-3 px-3 py-2.5 text-left text-[13px] hover:bg-hover">
                      <KindIcon kind={c.kind} className="size-[15px] text-faint" />
                      <span className="min-w-0 flex-1 truncate">{c.name}</span>
                      <span className="flex items-center gap-1.5 text-muted type-data">
                        <StatusDot color={nodeColor(c)} size={7} />
                        {c.status === 'Down' || !c.isActive ? statusLabel(c) : fmtMs(c.lastLatencyMs)}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            </section>
          )}

          <div className="flex flex-wrap gap-2 border-t border-line-soft pt-5">
            <Link to={`/recursos/${r.id}`} className="inline-flex h-9 items-center rounded-md bg-accent px-4 text-[13.5px] font-medium text-accent-ink hover:brightness-110">
              Ver detalle completo
            </Link>
            {isAdmin && (
              <Button onClick={() => setBellOpen(true)}>
                {r.bellEnabled && !muted ? <Bell className="size-4" style={{ color: priorityInfo[r.priority].color }} /> : <BellOff className="size-4 text-faint" />}
                {r.bellEnabled ? `Alertas: prioridad ${priorityInfo[r.priority].label.toLowerCase()}` : 'Configurar alertas'}
              </Button>
            )}
          </div>
        </div>
      </Modal>
      {isAdmin && bellOpen && <BellDialog resource={r} open={bellOpen} onOpenChange={setBellOpen} />}
    </>
  )
}

/** Latencia de la última hora, en miniatura. */
function Sparkline({ resourceId }: { resourceId: number }) {
  const { data } = useQuery({ queryKey: ['latency', resourceId, '1h'], queryFn: () => api.latency(resourceId, '1h'), refetchInterval: 60_000 })
  const points = (data ?? []).filter((p): p is LatencyPoint & { avgMs: number } => p.avgMs != null)
  if (points.length < 2) return null

  const w = 320
  const h = 56
  const max = Math.max(...points.map((p) => p.avgMs), 1)
  const step = w / (points.length - 1)
  const path = points.map((p, i) => `${i ? 'L' : 'M'} ${(i * step).toFixed(1)} ${(h - 4 - (p.avgMs / max) * (h - 10)).toFixed(1)}`).join(' ')
  const avg = points.reduce((s, p) => s + p.avgMs, 0) / points.length

  return (
    <section>
      <div className="mb-1.5 flex items-baseline justify-between">
        <h3 className="text-[13px] font-medium text-muted">Latencia, última hora</h3>
        <span className="text-[12.5px] text-muted type-data">promedio {fmtMs(avg)}, pico {fmtMs(max)}</span>
      </div>
      <svg viewBox={`0 0 ${w} ${h}`} className="h-14 w-full rounded-md bg-sunken/60" preserveAspectRatio="none" aria-hidden>
        <path d={`${path} L ${w} ${h} L 0 ${h} Z`} fill="var(--accent)" opacity={0.1} />
        <path d={path} fill="none" stroke="var(--accent)" strokeWidth={1.6} vectorEffect="non-scaling-stroke" />
      </svg>
    </section>
  )
}
