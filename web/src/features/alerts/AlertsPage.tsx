import { Linkify } from '../../components/links'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CircleCheck, CircleX, Lightbulb, NotebookPen } from 'lucide-react'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { Button, EmptyState, ErrorList, Loading, PageTitle, Segmented, Select, cx } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtWhen } from '../../lib/format'
import { desktopPermission, playAlertSound, requestDesktopPermission } from '../../lib/notify'
import { alertColor, parseAlertMessage, priorityInfo, type AlertPart } from '../../lib/status'
import type { Alert } from '../../lib/types'
import { HistoryFilterBar, hasHistoryFilters, rangeError, readHistoryFilters, toQuery, writeHistoryFilters } from '../history/HistoryFilters'
import { PriorityFilter, type PriorityFilterValue } from './PriorityFilter'

type AlertState = 'all' | 'unread' | 'acknowledged' | 'resolved'

const STATE_LABEL: Record<AlertState, string> = { all: 'Todos', unread: 'Sin revisar', acknowledged: 'Enterado', resolved: 'Resuelta' }

function stateMatches(a: Alert, s: AlertState): boolean {
  if (s === 'unread') return !a.acknowledgedAt && !a.resolvedAt
  if (s === 'acknowledged') return !!a.acknowledgedAt
  if (s === 'resolved') return !!a.resolvedAt
  return true
}

export function AlertsPage() {
  const [view, setView] = useState<'active' | 'all'>('active')
  const [priority, setPriority] = useState<PriorityFilterValue>('all')
  const [params, setParams] = useSearchParams()
  const filters = readHistoryFilters(params)
  const state: AlertState = (['unread', 'acknowledged', 'resolved'] as const).find((s) => s === params.get('estado')) ?? 'all'
  const invalid = rangeError(filters) !== null
  const { data: all, error, isLoading } = useQuery({
    queryKey: ['alerts', view, filters],
    queryFn: () => api.alerts(view === 'active', 500, toQuery(filters)),
    refetchInterval: 30_000,
    enabled: !invalid,
  })
  const data = all?.filter((a) => (priority === 'all' || a.priority === priority) && stateMatches(a, state))
  const filtered = hasHistoryFilters(filters) || priority !== 'all' || state !== 'all'
  const setState = (s: AlertState) => {
    const next = new URLSearchParams(params)
    if (s === 'all') next.delete('estado')
    else next.set('estado', s)
    setParams(next, { replace: true })
  }

  return (
    <div className="mx-auto max-w-[920px]">
      <PageTitle
        title="Alertas"
        description="Solo llegan alertas de los recursos con la campana activa, cuando la caída ya está confirmada."
        action={
          <div className="flex flex-wrap items-center gap-2">
            <PriorityFilter value={priority} onChange={setPriority} alerts={all ?? []} />
            <Segmented
              label="Qué alertas mostrar"
              value={view}
              onChange={setView}
              options={[
                { value: 'active', label: 'Activas' },
                { value: 'all', label: 'Todas' },
              ]}
            />
          </div>
        }
      />

      <DesktopNotice />

      <HistoryFilterBar
        value={filters}
        onChange={(f) => setParams(writeHistoryFilters(params, f), { replace: true })}
        extra={
          <div>
            <label htmlFor="f-estado" className="mb-1 block text-[12px] font-semibold text-muted">Estado</label>
            <Select id="f-estado" value={state} onChange={(e) => setState(e.target.value as AlertState)}>
              {(Object.keys(STATE_LABEL) as AlertState[]).map((s) => (
                <option key={s} value={s}>{STATE_LABEL[s]}</option>
              ))}
            </Select>
          </div>
        }
      />

      {invalid ? null : isLoading ? (
        <Loading />
      ) : error ? (
        <ErrorList messages={error instanceof ApiError ? error.messages : ['No se pudieron leer las alertas.']} />
      ) : !data?.length ? (
        filtered ? (
          <EmptyState title="Ninguna alerta cumple estos filtros">
            Prueba con otro período, recurso, prioridad o estado{view === 'active' ? ', o pulsa "Todas" para incluir las ya resueltas' : ''}.
          </EmptyState>
        ) : (
          <EmptyState title={view === 'active' ? 'No hay alertas activas' : 'Todavía no hubo alertas'}>
            Para recibir avisos, activa la campana de un recurso desde el Panel general o el Inventario y elige su prioridad.
          </EmptyState>
        )
      ) : (
        <div className="space-y-3">
          {data.map((a) => (
            <AlertCard key={a.id} alert={a} />
          ))}
        </div>
      )}
    </div>
  )
}

/** Tarjeta de alerta: el borde izquierdo lleva el color de la prioridad (verde si ya se resolvió). */
export function AlertCard({ alert: a }: { alert: Alert }) {
  const queryClient = useQueryClient()
  const ack = useMutation({
    mutationFn: () => api.acknowledge(a.id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['alerts'] }),
  })
  const color = alertColor(a)
  const parts = parseAlertMessage(a.message)

  return (
    <article className="rounded-lg border border-line-soft bg-raised" style={{ boxShadow: `inset 4px 0 0 ${color}` }}>
      <div className="flex flex-wrap items-start justify-between gap-3 px-6 pt-4">
        <div className="min-w-0">
          <p className="text-[13px] font-medium" style={{ color }}>
            {a.resolvedAt ? 'Resuelta' : `Prioridad ${priorityInfo[a.priority].label.toLowerCase()}`}
          </p>
          <h2 className="mt-0.5 text-[17px] font-semibold leading-snug">
            <Link to={`/recursos/${a.resourceId}`} className="hover:text-accent">
              {a.resourceName}
            </Link>
          </h2>
        </div>
        <p className="text-right text-[13px] text-muted">
          {fmtWhen(a.createdAt)}
          {a.resolvedAt && <span className="block">se recuperó a las {fmtWhen(a.resolvedAt)}</span>}
        </p>
      </div>

      <ul className="space-y-2 px-6 py-4 text-sm">
        {parts.map((p, i) => (
          <AlertLine key={i} part={p} />
        ))}
      </ul>

      <footer className="flex flex-wrap items-center justify-between gap-3 border-t border-line-soft px-6 py-3">
        <span className="text-[13px] text-muted">
          {a.acknowledgedAt ? `Enterado por ${a.acknowledgedBy}, ${fmtWhen(a.acknowledgedAt)}` : a.resolvedAt ? 'Nadie la marcó como enterado' : 'Sin revisar'}
        </span>
        {!a.acknowledgedAt && !a.resolvedAt && (
          <Button size="sm" variant="primary" busy={ack.isPending} onClick={() => ack.mutate()}>
            Marcar como enterado
          </Button>
        )}
      </footer>
    </article>
  )
}

function AlertLine({ part }: { part: AlertPart }) {
  const icon = {
    happened: <CircleX className="mt-0.5 size-4 shrink-0 text-down" aria-label="Qué pasó" />,
    notHappened: <CircleCheck className="mt-0.5 size-4 shrink-0 text-ok" aria-label="Qué no pasó" />,
    cause: <Lightbulb className="mt-0.5 size-4 shrink-0 text-accent" aria-label="Causa probable" />,
    note: <NotebookPen className="mt-0.5 size-4 shrink-0 text-muted" aria-label="Tu nota" />,
    text: <span className="size-4 shrink-0" />,
  }[part.kind]
  return (
    <li className={cx('flex gap-2.5', part.kind === 'notHappened' && 'text-muted')}>
      {icon}
      <span><Linkify text={part.text} /></span>
    </li>
  )
}

/** Invitación a permitir avisos de escritorio (solo si aún no se decidió). */
function DesktopNotice() {
  const [permission, setPermission] = useState(desktopPermission())
  if (permission !== 'default') return null
  return (
    <div className="mb-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-accent/30 bg-accent/5 px-5 py-4">
      <p className="max-w-[60ch] text-sm">Permite los avisos de escritorio para enterarte de una caída aunque esta pestaña no esté a la vista.</p>
      <Button
        size="sm"
        variant="primary"
        onClick={async () => {
          setPermission(await requestDesktopPermission())
          playAlertSound('High')
        }}
      >
        Permitir avisos
      </Button>
    </div>
  )
}
