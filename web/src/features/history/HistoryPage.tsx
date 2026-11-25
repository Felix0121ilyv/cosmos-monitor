import { Linkify } from '../../components/links'
import { useQuery } from '@tanstack/react-query'
import { CircleCheck, CircleX, Download, RotateCcw } from 'lucide-react'
import type { ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { Badge, Button, EmptyState, ErrorList, Loading, PageTitle, Segmented, StatusDot, cx } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { downloadCsv, excelDateTime } from '../../lib/csv'
import { fmtDuration } from '../../lib/format'
import type { BriefFailure, Incident } from '../../lib/types'
import { HistoryFilterBar, hasHistoryFilters, rangeError, readHistoryFilters, toQuery, writeHistoryFilters } from './HistoryFilters'

const LIMIT = 500

type View = 'all' | 'open' | 'brief'

const timeFmt = new Intl.DateTimeFormat('es-DO', { hour: '2-digit', minute: '2-digit', hour12: false })
const timeSecFmt = new Intl.DateTimeFormat('es-DO', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })
const dayFmt = (iso: string) => new Date(iso).toLocaleDateString('es-DO', { weekday: 'long', day: 'numeric', month: 'long' })
const at = (iso: string, seconds = false) => (seconds ? timeSecFmt : timeFmt).format(new Date(iso))
const sameDay = (a: string, b: string) => new Date(a).toDateString() === new Date(b).toDateString()

function groupByDay<T>(items: T[], date: (x: T) => string): [string, T[]][] {
  const days = new Map<string, T[]>()
  for (const x of items) {
    const key = dayFmt(date(x))
    days.set(key, [...(days.get(key) ?? []), x])
  }
  return [...days.entries()]
}

/** El recurso que más aparece en la lista (para el resumen). */
function mostAffected(names: string[]): { name: string; count: number } | null {
  const counts = new Map<string, number>()
  for (const n of names) counts.set(n, (counts.get(n) ?? 0) + 1)
  const top = [...counts.entries()].sort((a, b) => b[1] - a[1])[0]
  return top ? { name: top[0], count: top[1] } : null
}

/**
 * Historial (bitácora): todo lo que ha fallado, aunque ya haya vuelto.
 * - Caídas confirmadas: se guardan para siempre, con por qué se cayó y qué respondió al volver.
 * - Fallas breves: fallaron y se recuperaron solas antes de confirmarse (últimos 7 días).
 */
export function HistoryPage() {
  const [params, setParams] = useSearchParams()
  const view: View = (['open', 'brief'] as const).find((v) => v === params.get('ver')) ?? 'all'
  const setView = (v: View) => {
    const next = new URLSearchParams(params)
    if (v === 'all') next.delete('ver')
    else next.set('ver', v)
    setParams(next, { replace: true })
  }

  const filters = readHistoryFilters(params)
  const invalid = rangeError(filters) !== null
  const filtered = hasHistoryFilters(filters)

  const incidents = useQuery({
    queryKey: ['incidents', view, filters],
    queryFn: () => api.incidents(view === 'open', LIMIT, toQuery(filters)),
    refetchInterval: 30_000,
    enabled: !invalid && view !== 'brief',
  })
  const brief = useQuery({
    queryKey: ['brief-failures', filters],
    queryFn: () => api.briefFailures(toQuery({ ...filters, minMinutes: null }), LIMIT),
    refetchInterval: 60_000,
    enabled: !invalid && view === 'brief',
  })
  const current = view === 'brief' ? brief : incidents

  const exportCsv = () => {
    const stamp = excelDateTime(new Date().toISOString()).slice(0, 10)
    if (view === 'brief') {
      downloadCsv(
        `cosmos-fallas-breves-${stamp}.csv`,
        ['Recurso', 'Dirección', 'Falló', 'Volvió', 'Duración (s)', 'Fallos seguidos', 'Por qué falló', 'Cómo volvió'],
        (brief.data ?? []).map((b) => [b.resourceName, b.resourceHost, excelDateTime(b.startedAt), excelDateTime(b.recoveredAt), Math.round(b.durationSeconds), b.failures, b.cause, b.recoverySummary]),
      )
    } else {
      downloadCsv(
        `cosmos-caidas-${stamp}.csv`,
        ['Recurso', 'Dirección', 'Se cayó', 'Volvió', 'Duración', 'Duración (min)', 'Estado', 'Por qué se cayó', 'Cómo volvió'],
        (incidents.data ?? []).map((i) => [
          i.resourceName + (i.resourceDeleted ? ' (borrado del inventario)' : ''),
          i.resourceHost,
          excelDateTime(i.startedAt),
          excelDateTime(i.endedAt),
          fmtDuration(i.durationSeconds),
          Math.round(i.durationSeconds / 60),
          i.isOpen ? 'Sigue caído' : 'Volvió',
          i.cause,
          i.recoverySummary ?? '',
        ]),
      )
    }
  }

  return (
    <div className="mx-auto max-w-[960px]">
      <PageTitle
        title="Historial"
        description="Todo lo que ha fallado, aunque ya haya vuelto: cuándo, por qué y cómo volvió. Las caídas confirmadas se guardan para siempre."
        action={
          <div className="flex flex-wrap items-center gap-2">
            <Segmented
              label="Qué mostrar"
              value={view}
              onChange={setView}
              options={[
                { value: 'all', label: 'Caídas' },
                { value: 'open', label: 'Siguen caídas' },
                { value: 'brief', label: 'Fallas breves' },
              ]}
            />
            <Button onClick={exportCsv} disabled={!current.data?.length} title="Descarga la lista con los filtros puestos">
              <Download className="size-3.5" aria-hidden />
              Exportar a Excel
            </Button>
          </div>
        }
      />

      <HistoryFilterBar value={filters} onChange={(f) => setParams(writeHistoryFilters(params, f), { replace: true })} showDuration={view !== 'brief'} />

      {view === 'brief' && (
        <p className="mb-4 rounded-md bg-sunken px-3 py-2 text-[12.5px] text-muted">
          Una <strong className="font-semibold text-text">falla breve</strong> es cuando un recurso dejó de responder y volvió solo antes de confirmarse la caída (menos de 4 fallos seguidos). No genera alerta, pero si se repite mucho indica que el equipo o la red están inestables. Se pueden consultar las de los últimos 7 días.
        </p>
      )}

      {invalid ? null : current.isLoading ? (
        <Loading />
      ) : current.error ? (
        <ErrorList messages={current.error instanceof ApiError ? current.error.messages : ['No se pudo leer el historial.']} />
      ) : view === 'brief' ? (
        <BriefList items={brief.data ?? []} filtered={filtered} />
      ) : (
        <IncidentList items={incidents.data ?? []} filtered={filtered} open={view === 'open'} />
      )}
    </div>
  )
}

// ---------------------------------------------------------------- Caídas confirmadas

function IncidentList({ items, filtered, open }: { items: Incident[]; filtered: boolean; open: boolean }) {
  if (!items.length) {
    return (
      <EmptyState title={filtered ? 'Ninguna caída cumple estos filtros' : open ? 'Nada está caído ahora' : 'Sin caídas registradas'}>
        {filtered ? 'Prueba con un período más amplio, otro recurso o una duración menor.' : undefined}
      </EmptyState>
    )
  }

  const total = items.reduce((s, i) => s + i.durationSeconds, 0)
  const top = mostAffected(items.map((i) => i.resourceName))

  return (
    <>
      <Summary
        items={[
          ['Caídas', String(items.length)],
          ['Siguen caídas', String(items.filter((i) => i.isOpen).length)],
          ['Tiempo total sin servicio', fmtDuration(total)],
          ['Más afectado', top ? `${top.name} (${top.count})` : '—'],
        ]}
        note={items.length >= LIMIT ? `Se muestran las ${LIMIT} más recientes; acorta el período para ver el resto.` : undefined}
      />
      <Days groups={groupByDay(items, (i) => i.startedAt)}>
        {(i: Incident) => (
          <Entry
            key={i.id}
            dot={<StatusDot color={i.isOpen ? 'var(--down)' : 'var(--ok)'} pulse={i.isOpen} size={9} />}
            title={i.resourceName}
            to={i.resourceId != null ? `/recursos/${i.resourceId}` : undefined}
            host={i.resourceHost}
            badge={i.resourceDeleted ? <Badge color="var(--paused)">Borrado del inventario</Badge> : i.isOpen ? <Badge color="var(--down)">Sigue caído</Badge> : null}
            when={
              <>
                {at(i.startedAt)}
                {i.endedAt ? ` a ${sameDay(i.startedAt, i.endedAt) ? at(i.endedAt) : new Date(i.endedAt).toLocaleString('es-DO', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hour12: false })}` : ''}
                <span className={cx('ml-2 font-semibold', i.isOpen ? 'text-down' : 'text-text')}>{fmtDuration(i.durationSeconds)}</span>
              </>
            }
            happened={i.cause}
            recovered={
              i.isOpen
                ? null
                : i.recoverySummary ?? 'Volvió a responder (esta caída se registró antes de que el monitor guardara el detalle de la recuperación).'
            }
          />
        )}
      </Days>
    </>
  )
}

// ---------------------------------------------------------------- Fallas breves

function BriefList({ items, filtered }: { items: BriefFailure[]; filtered: boolean }) {
  if (!items.length) {
    return (
      <EmptyState title={filtered ? 'Ninguna falla breve con estos filtros' : 'Sin fallas breves en los últimos 7 días'}>
        Todo lo que falló llegó a caída confirmada o no hubo fallas.
      </EmptyState>
    )
  }

  const top = mostAffected(items.map((b) => b.resourceName))
  return (
    <>
      <Summary
        items={[
          ['Fallas breves', String(items.length)],
          ['Recursos distintos', String(new Set(items.map((b) => b.resourceId)).size)],
          ['La más larga', fmtDuration(Math.max(...items.map((b) => b.durationSeconds)))],
          ['Más inestable', top ? `${top.name} (${top.count})` : '—'],
        ]}
      />
      <Days groups={groupByDay(items, (b) => b.startedAt)}>
        {(b: BriefFailure) => (
          <Entry
            key={`${b.resourceId}-${b.startedAt}`}
            dot={<StatusDot color="var(--warn)" size={9} />}
            title={b.resourceName}
            to={`/recursos/${b.resourceId}`}
            host={b.resourceHost}
            badge={<Badge color="var(--warn)">{b.failures === 1 ? '1 fallo' : `${b.failures} fallos seguidos`}</Badge>}
            when={
              <>
                {at(b.startedAt, true)} a {at(b.recoveredAt, true)}
                <span className="ml-2 font-semibold text-text">{fmtDuration(b.durationSeconds)}</span>
              </>
            }
            happened={b.cause}
            recovered={b.recoverySummary}
          />
        )}
      </Days>
    </>
  )
}

// ---------------------------------------------------------------- Piezas

function Summary({ items, note }: { items: [string, string][]; note?: string }) {
  return (
    <div className="mb-5">
      <dl className="grid grid-cols-2 gap-px overflow-hidden rounded-lg border border-line bg-line sm:grid-cols-4">
        {items.map(([label, value]) => (
          <div key={label} className="bg-raised px-4 py-3">
            <dt className="text-[12px] text-muted">{label}</dt>
            <dd className="mt-0.5 truncate text-[16px] font-bold" title={value}>{value}</dd>
          </div>
        ))}
      </dl>
      {note && <p className="mt-2 text-[12.5px] text-muted">{note}</p>}
    </div>
  )
}

function Days<T>({ groups, children }: { groups: [string, T[]][]; children: (item: T) => ReactNode }) {
  return (
    <div className="space-y-7">
      {groups.map(([day, items]) => (
        <section key={day}>
          <h2 className="mb-3 flex items-baseline gap-2 text-[15px] font-semibold first-letter:uppercase">
            <span className="first-letter:uppercase">{day}</span>
            <span className="text-[12.5px] font-normal text-faint">{items.length === 1 ? '1 registro' : `${items.length} registros`}</span>
          </h2>
          <ol className="relative space-y-2 border-l border-line pl-6">{items.map(children)}</ol>
        </section>
      ))}
    </div>
  )
}

function Entry({ dot, title, to, host, badge, when, happened, recovered }: {
  dot: ReactNode
  title: string
  to?: string
  host: string | null
  badge: ReactNode
  when: ReactNode
  happened: string
  recovered: string | null
}) {
  const head = (
    <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
      <span className="flex min-w-0 items-center gap-2">
        <span className={cx('truncate font-semibold', to && 'text-accent')}>{title}</span>
        {host && <span className="truncate text-[12px] text-faint type-data">{host}</span>}
        {badge}
      </span>
      <span className="text-[13px] whitespace-nowrap text-muted type-data">{when}</span>
    </div>
  )
  return (
    <li className="relative">
      <span className="absolute top-[18px] -left-[29px]">{dot}</span>
      <div className="rounded-lg border border-line-soft bg-raised px-5 py-3.5">
        {to ? (
          <Link to={to} className="block hover:opacity-85" title="Abrir el diagnóstico de este recurso">
            {head}
          </Link>
        ) : (
          head
        )}
        <ul className="mt-2 space-y-1.5 text-[13px]">
          <li className="flex gap-2">
            <CircleX className="mt-0.5 size-4 shrink-0 text-down" aria-label="Por qué falló" />
            <span><Linkify text={happened} /></span>
          </li>
          {recovered ? (
            <li className="flex gap-2 text-muted">
              <CircleCheck className="mt-0.5 size-4 shrink-0 text-ok" aria-label="Cómo volvió" />
              <span><Linkify text={recovered} /></span>
            </li>
          ) : (
            <li className="flex gap-2 text-down">
              <RotateCcw className="mt-0.5 size-4 shrink-0" aria-hidden />
              <span>Todavía no vuelve; el monitor sigue verificando.</span>
            </li>
          )}
        </ul>
      </div>
    </li>
  )
}
