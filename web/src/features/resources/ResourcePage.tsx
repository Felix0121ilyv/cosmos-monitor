import { HostLink, Linkify } from '../../components/links'
import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, Bell, BellOff, Pencil } from 'lucide-react'
import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { Area, CartesianGrid, ComposedChart, Line, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { useAuth } from '../../app/auth'
import { Button, EmptyState, ErrorList, Loading, Panel, Segmented, StatusChip, StatusDot, cx } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtDuration, fmtMs, fmtPercent, fmtTime, fmtWhen } from '../../lib/format'
import { kindLabel, nodeColor, priorityInfo, statusInfo, statusLabel } from '../../lib/status'
import type { LatencyPoint, Status } from '../../lib/types'
import { ResourceIcon } from '../../components/brand'
import { BellDialog } from '../alerts/BellDialog'
import { AlertCard } from '../alerts/AlertsPage'
import { ResourceFormDialog } from '../inventory/ResourceForm'
import { DiagnosisBlock, ProbeResults } from './Diagnosis'

type LatencyRange = '1h' | '6h' | '24h' | '7d' | '30d'

export function ResourcePage() {
  const id = Number(useParams().id)
  const { isAdmin } = useAuth()
  const [bellOpen, setBellOpen] = useState(false)
  const [editOpen, setEditOpen] = useState(false)
  const { data, error, isLoading } = useQuery({ queryKey: ['resource', id], queryFn: () => api.resource(id), refetchInterval: 30_000 })

  if (isLoading) return <Loading />
  if (error || !data) return <ErrorList messages={error instanceof ApiError && error.status === 404 ? ['Ese recurso ya no existe.'] : ['No se pudo cargar el recurso.']} />

  const r = data.resource
  const muted = r.mutedUntil && new Date(r.mutedUntil) > new Date()

  return (
    <div className="space-y-6">
      <Link to={`/?ver=${r.id}`} className="inline-flex items-center gap-1.5 text-sm text-muted hover:text-text">
        <ArrowLeft className="size-4" aria-hidden />
        Volver al panel general
      </Link>

      <header className="flex flex-wrap items-end justify-between gap-5">
        <div className="min-w-0">
          <p className="text-sm text-muted">
            {kindLabel[r.kind]}
            {r.parentName && (
              <>
                {' '}en{' '}
                <Link to={`/recursos/${r.parentId}`} className="text-text hover:text-accent">
                  {r.parentName}
                </Link>
              </>
            )}
            {r.dependsOnName && (
              <>
                , depende de{' '}
                <Link to={`/recursos/${r.dependsOnId}`} className="text-text hover:text-accent">
                  {r.dependsOnName}
                </Link>
              </>
            )}
          </p>
          <h1 className="mt-1.5 flex items-center gap-3 text-[26px] leading-tight font-semibold break-words type-wide">
            <ResourceIcon resource={r} size="lg" />
            {r.name}
          </h1>
          <div className="mt-3 flex flex-wrap items-center gap-3">
            <StatusChip resource={r} />
            <span className="text-sm text-muted type-data"><HostLink resource={r} /></span>
            {r.isActive && <span className="text-sm text-muted">desde las {fmtWhen(r.statusSince)}</span>}
          </div>
        </div>
        {isAdmin && (
          <div className="flex gap-2">
            <Button onClick={() => setBellOpen(true)}>
              {r.bellEnabled && !muted ? <Bell className="size-4" style={{ color: priorityInfo[r.priority].color }} /> : <BellOff className="size-4 text-faint" />}
              {r.bellEnabled ? (muted ? `Silenciado hasta ${fmtWhen(r.mutedUntil)}` : `Prioridad ${priorityInfo[r.priority].label.toLowerCase()}`) : 'Sin avisos'}
            </Button>
            <Button onClick={() => setEditOpen(true)}>
              <Pencil className="size-4" aria-hidden />
              Editar
            </Button>
          </div>
        )}
      </header>

      <div className="grid gap-5 lg:grid-cols-[minmax(0,1.35fr)_minmax(0,1fr)]">
        <Panel title="Diagnóstico">
          <DiagnosisBlock diagnosis={r.diagnosis} note={r.onCallNote} large />
          {r.isActive && (
            <div className="mt-6 border-t border-line-soft pt-5">
              <h3 className="mb-2.5 text-[13px] font-medium text-muted">Pruebas de la última verificación, {fmtWhen(r.lastCheckedAt)}</h3>
              <ProbeResults probes={r.lastProbes} />
            </div>
          )}
        </Panel>

        <Panel title="Disponibilidad">
          <p className="mb-4 text-sm text-muted">Tiempo en línea descontando las caídas confirmadas. Las fallas sueltas que se descartaron no cuentan.</p>
          <dl className="space-y-4">
            {[
              ['Últimas 24 horas', data.availability.last24h],
              ['Últimos 7 días', data.availability.last7d],
              ['Últimos 30 días', data.availability.last30d],
            ].map(([label, value]) => (
              <div key={label as string}>
                <div className="flex items-baseline justify-between">
                  <dt className="text-sm">{label}</dt>
                  <dd className="text-[17px] font-semibold type-data">{fmtPercent(value as number | null)}</dd>
                </div>
                <div className="mt-1.5 h-1.5 overflow-hidden rounded-full bg-sunken">
                  {value != null && <div className="h-full rounded-full bg-ok" style={{ width: `${value}%` }} />}
                </div>
              </div>
            ))}
          </dl>
        </Panel>
      </div>

      {r.isActive && <LatencyPanel resourceId={r.id} />}

      {data.children.length > 0 && (
        <Panel title={`Alojados en ${r.name}`} bodyClassName="p-0">
          <ul className="divide-y divide-line-soft">
            {data.children.map((c) => (
              <li key={c.id}>
                <Link to={`/recursos/${c.id}`} className="flex items-center gap-4 px-5 py-3 hover:bg-hover">
                  <StatusDot color={nodeColor(c)} pulse={c.status === 'Down'} />
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-medium">{c.name}</span>
                    {/* Si está bien basta con la dirección; si no, el diagnóstico explica qué le pasa. */}
                    <span className="block truncate text-[13px] text-muted">
                      {c.diagnosis && c.diagnosis.level !== 'Ok' ? c.diagnosis.headline : c.isActive ? c.host : statusLabel(c)}
                    </span>
                  </span>
                  <span className="text-sm text-muted type-data">{fmtMs(c.lastLatencyMs)}</span>
                </Link>
              </li>
            ))}
          </ul>
        </Panel>
      )}

      <div className="grid gap-5 lg:grid-cols-2">
        <Panel title="Caídas confirmadas" bodyClassName="p-0">
          {data.incidents.length === 0 ? (
            <p className="px-5 py-6 text-sm text-muted">Sin caídas registradas.</p>
          ) : (
            <ul className="divide-y divide-line-soft">
              {data.incidents.map((i) => (
                <li key={i.id} className="px-5 py-3.5">
                  <div className="flex items-baseline justify-between gap-3">
                    <span className="font-medium">{fmtWhen(i.startedAt)}</span>
                    <span className={cx('text-sm type-data', i.isOpen ? 'text-down' : 'text-muted')}>
                      {i.isOpen ? `Sigue caído, ${fmtDuration(i.durationSeconds)}` : `Duró ${fmtDuration(i.durationSeconds)}`}
                    </span>
                  </div>
                  <p className="mt-1 text-[13px] text-muted"><Linkify text={i.cause} /></p>
                </li>
              ))}
            </ul>
          )}
        </Panel>

        <Panel title="Últimas verificaciones" bodyClassName="p-0">
          <ul className="max-h-[420px] divide-y divide-line-soft overflow-y-auto">
            {data.recentChecks.map((c) => {
              const status = (c.outcome === 'Down' ? 'Down' : c.outcome === 'Slow' ? 'Slow' : 'Up') as Status
              return (
                <li key={c.checkedAt} className="grid grid-cols-[64px_1fr_auto] items-start gap-3 px-5 py-2.5 text-sm">
                  <span className="text-muted type-data">{fmtTime(c.checkedAt)}</span>
                  <span className="min-w-0 text-[13px] text-muted"><Linkify text={c.summary} /></span>
                  <span className="flex items-center gap-1.5 text-[13px] type-data" style={{ color: statusInfo[status].color }}>
                    <StatusDot color={statusInfo[status].color} size={7} />
                    {c.outcome === 'Down' ? 'Falló' : fmtMs(c.latencyMs)}
                  </span>
                </li>
              )
            })}
          </ul>
        </Panel>
      </div>

      {data.alerts.length > 0 && (
        <section className="space-y-3">
          <h2 className="text-[17px] font-semibold type-wide">Alertas de este recurso</h2>
          {data.alerts.map((a) => (
            <AlertCard key={a.id} alert={a} />
          ))}
        </section>
      )}

      {isAdmin && bellOpen && <BellDialog resource={r} open={bellOpen} onOpenChange={setBellOpen} />}
      {isAdmin && editOpen && <ResourceFormDialog resource={r} open={editOpen} onOpenChange={setEditOpen} />}
    </div>
  )
}

function LatencyPanel({ resourceId }: { resourceId: number }) {
  const [range, setRange] = useState<LatencyRange>('24h')
  const { data, isLoading } = useQuery({ queryKey: ['latency', resourceId, range], queryFn: () => api.latency(resourceId, range), refetchInterval: 60_000 })
  const long = range === '7d' || range === '30d'

  const points = (data ?? []).map((p: LatencyPoint) => ({
    t: new Date(p.at).getTime(),
    avg: p.avgMs,
    max: p.maxMs,
    failures: p.failures,
  }))

  return (
    <Panel
      title="Latencia"
      action={
        <Segmented
          label="Rango de latencia"
          value={range}
          onChange={setRange}
          options={[
            { value: '1h', label: '1 h' },
            { value: '6h', label: '6 h' },
            { value: '24h', label: '24 h' },
            { value: '7d', label: '7 días' },
            { value: '30d', label: '30 días' },
          ]}
        />
      }
    >
      {isLoading ? (
        <Loading />
      ) : points.length < 2 ? (
        <EmptyState title="Todavía no hay suficientes datos">La gráfica aparece después de algunas verificaciones.</EmptyState>
      ) : (
        <div className="h-[260px]" role="img" aria-label="Gráfica de latencia: promedio y pico por intervalo">
          <ResponsiveContainer width="100%" height="100%">
            <ComposedChart data={points} margin={{ top: 8, right: 8, bottom: 0, left: -12 }}>
              <defs>
                <linearGradient id="lat-fill" x1="0" x2="0" y1="0" y2="1">
                  <stop offset="0%" stopColor="var(--accent)" stopOpacity={0.28} />
                  <stop offset="100%" stopColor="var(--accent)" stopOpacity={0} />
                </linearGradient>
              </defs>
              <CartesianGrid stroke="var(--line-soft)" vertical={false} />
              <XAxis
                dataKey="t"
                type="number"
                scale="time"
                domain={['dataMin', 'dataMax']}
                tickFormatter={(t: number) => (long ? new Date(t).toLocaleDateString('es-DO', { day: 'numeric', month: 'short' }) : fmtTime(new Date(t).toISOString()))}
                stroke="var(--faint)"
                tickLine={false}
                axisLine={false}
                fontSize={12}
                minTickGap={40}
              />
              <YAxis stroke="var(--faint)" tickLine={false} axisLine={false} fontSize={12} tickFormatter={(v: number) => `${v} ms`} width={64} />
              <Tooltip
                contentStyle={{ background: 'var(--bg-raised)', border: '1px solid var(--line)', borderRadius: 10, fontSize: 13 }}
                labelStyle={{ color: 'var(--muted)' }}
                labelFormatter={(t) => fmtWhen(new Date(Number(t)).toISOString())}
                formatter={(value, name) => [fmtMs(value as number), name === 'avg' ? 'Promedio' : 'Pico']}
              />
              <Area type="monotone" dataKey="avg" stroke="var(--accent)" strokeWidth={1.8} fill="url(#lat-fill)" isAnimationActive={false} connectNulls />
              <Line type="monotone" dataKey="max" stroke="var(--muted)" strokeWidth={1} strokeDasharray="3 4" dot={false} isAnimationActive={false} connectNulls />
            </ComposedChart>
          </ResponsiveContainer>
        </div>
      )}
      <p className="mt-3 text-[13px] text-muted">
        Línea continua: promedio. Punteada: el valor más alto de cada intervalo.
      </p>
    </Panel>
  )
}
