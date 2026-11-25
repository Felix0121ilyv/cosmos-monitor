import { useQuery } from '@tanstack/react-query'
import { Globe, Lock, Network, Wifi } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { ExternalLink } from '../../components/links'
import { StatusDot, cx } from '../../components/ui'
import { api } from '../../lib/api'
import { fmtAgo, fmtWhen } from '../../lib/format'
import type { NetworkHealth } from '../../lib/types'

type Cert = NetworkHealth['certificates'][number]
type Pub = NetworkHealth['publication'][number]

/** La red se consulta cada 30 s (la API la revisa con esa misma frecuencia). */
export function useNetworkHealth() {
  return useQuery({ queryKey: ['network'], queryFn: api.networkHealth, refetchInterval: 30_000 })
}

/** Resumen de una línea para la barra superior. alarm = parpadea en rojo. */
export function networkSummary(h: NetworkHealth | undefined): { color: string; label: string; title: string; alarm: boolean } {
  if (!h || !h.checkedAt) return { color: 'var(--paused)', label: 'Red', title: 'Revisando la red…', alarm: false }
  if (!h.localNetwork) return { color: 'var(--down)', label: 'Sin red', title: 'Este equipo no tiene red.', alarm: true }
  if (h.dns.state === 'Down') return { color: 'var(--down)', label: 'DNS caído', title: h.dns.detail, alarm: true }
  if (h.internet.state === 'Down') return { color: 'var(--down)', label: 'Sin internet', title: h.internet.detail, alarm: true }
  const expired = h.certificates.filter((c) => c.state === 'Expired' || c.state === 'Critical').length
  if (h.dns.state === 'Partial') return { color: 'var(--warn)', label: 'DNS parcial', title: h.dns.detail, alarm: false }
  if (expired > 0) return { color: 'var(--warn)', label: `${expired} certificado${expired === 1 ? '' : 's'}`, title: 'Hay certificados vencidos o por vencer en 7 días o menos.', alarm: false }
  return { color: 'var(--ok)', label: 'Red', title: `DNS: ${h.dns.detail}\nInternet: ${h.internet.detail}`, alarm: false }
}

const dnsTone = { Ok: 'var(--ok)', Partial: 'var(--warn)', Down: 'var(--down)', Unknown: 'var(--paused)' } as const
const netTone = { Ok: 'var(--ok)', Down: 'var(--down)', Unknown: 'var(--paused)', Disabled: 'var(--paused)' } as const

const certInfo: Record<Cert['state'], { color: string; label: (c: Cert) => string; rank: number }> = {
  Expired: { color: 'var(--down)', label: (c) => `Vencido hace ${Math.abs(c.daysLeft ?? 0)} d`, rank: 0 },
  Critical: { color: 'var(--down)', label: (c) => `Vence en ${c.daysLeft} d`, rank: 1 },
  Error: { color: 'var(--warn)', label: () => 'No se pudo leer', rank: 2 },
  Expiring: { color: 'var(--warn)', label: (c) => `Vence en ${c.daysLeft} d`, rank: 3 },
  NameMismatch: { color: 'var(--warn)', label: () => 'Nombre no coincide', rank: 4 },
  Ok: { color: 'var(--ok)', label: (c) => `Vence en ${c.daysLeft} d`, rank: 5 },
}

const pubInfo: Record<Pub['state'], { color: string; label: string }> = {
  Public: { color: 'var(--ok)', label: 'En internet' },
  InternalOnly: { color: 'var(--paused)', label: 'Solo red interna' },
  PrivateIp: { color: 'var(--warn)', label: 'IP privada en internet' },
  Unknown: { color: 'var(--paused)', label: 'Sin saber' },
}

/** Columna derecha del Panel: DNS, internet, certificados y qué sitios están publicados en internet. */
export function NetworkPanel({ onOpen }: { onOpen: (id: number) => void }) {
  const { data: h } = useNetworkHealth()
  const location = useLocation()
  const ref = useRef<HTMLElement>(null)
  const [highlight, setHighlight] = useState(false)

  // Al llegar desde el indicador "Red" de la barra: bajar hasta esta tarjeta y resaltarla un momento.
  useEffect(() => {
    if ((location.state as { focus?: string } | null)?.focus !== 'red') return
    ref.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })
    setHighlight(true)
    const t = window.setTimeout(() => setHighlight(false), 1800)
    return () => window.clearTimeout(t)
  }, [location.key, location.state])

  return (
    <section
      ref={ref}
      id="red"
      className={cx('scroll-mt-16 rounded-lg border bg-raised shadow-card transition-shadow duration-500', highlight ? 'border-accent ring-4 ring-accent/25' : 'border-line')}
    >
      <header className="flex items-center justify-between border-b border-line px-4 py-2.5">
        <h2 className="text-[13px] font-semibold">Red de la empresa</h2>
        {h?.checkedAt && <span className="text-[11.5px] text-faint">{fmtAgo(h.checkedAt)}</span>}
      </header>
      <NetworkDetails h={h} onOpen={onOpen} />
    </section>
  )
}

/**
 * Indicador "Red" de la barra superior. Al pulsarlo lleva a la tarjeta "Red de la empresa" del Panel,
 * donde ya está todo el detalle (pedido 20-nov: sin menús repetidos).
 */
export function NetworkBadge() {
  const navigate = useNavigate()
  const { data: h } = useNetworkHealth()
  const info = networkSummary(h)

  return (
    <button
      type="button"
      onClick={() => navigate('/', { state: { focus: 'red' } })}
      className={cx('hidden items-center gap-1.5 rounded-md px-1.5 py-1 text-[12px] hover:bg-hover md:inline-flex', info.alarm ? 'font-semibold text-down' : 'text-muted')}
      title={`${info.title}\n(Pulsa para ver el detalle en el Panel)`}
      aria-label={`Red de la empresa: ${info.label}. Ir al detalle`}
    >
      <span className={cx('inline-flex', info.alarm && 'live-alarm')}>
        <StatusDot color={info.color} size={7} />
      </span>
      {info.label}
    </button>
  )
}

function NetworkDetails({ h, onOpen }: { h: NetworkHealth | undefined; onOpen: (id: number) => void }) {
  if (!h || !h.checkedAt) return <p className="px-4 py-4 text-[12.5px] text-muted">Revisando DNS e internet…</p>

  const certs = [...h.certificates].sort((a, b) => certInfo[a.state].rank - certInfo[b.state].rank || (a.daysLeft ?? 0) - (b.daysLeft ?? 0))
  const pubs = [...h.publication].sort((a, b) => a.state.localeCompare(b.state) || a.name.localeCompare(b.name, 'es'))

  return (
    <>
      <ul className="divide-y divide-line text-[12.5px]">
        <Line icon={<Network className="size-4" />} color={dnsTone[h.dns.state]} title="DNS interno" alarm={h.dns.state === 'Down'}>
          {h.dns.detail}
          {h.dns.servers.length > 0 && (
            <span className="mt-1 flex flex-wrap gap-x-3 gap-y-0.5 text-faint">
              {h.dns.servers.map((s) => (
                <span key={s.server} className="type-data inline-flex items-center gap-1">
                  <StatusDot color={s.ok ? 'var(--ok)' : 'var(--down)'} size={6} />
                  {s.server}
                  {s.latencyMs !== null && ` · ${Math.round(s.latencyMs)} ms`}
                </span>
              ))}
            </span>
          )}
        </Line>
        <Line icon={<Wifi className="size-4" />} color={netTone[h.internet.state]} title="Internet" alarm={h.internet.state === 'Down'}>
          {h.internet.detail}
          {h.internet.state === 'Down' && h.internet.since && <span className="block text-faint">Desde {fmtWhen(h.internet.since)}</span>}
        </Line>
      </ul>

      <SubHeader icon={<Lock className="size-3.5" />} title="Certificados HTTPS" note={h.sitesCheckedAt ? `revisados ${fmtAgo(h.sitesCheckedAt)}` : 'pendiente'} />
      {certs.length === 0 ? (
        <p className="px-4 pb-3 text-[12px] text-faint">{h.sitesCheckedAt ? 'No hay sitios HTTPS para revisar.' : 'Se revisan en el primer minuto y luego cada hora.'}</p>
      ) : (
        <ul className="pb-1">
          {certs.map((c) => (
            <Row
              key={c.url}
              color={certInfo[c.state].color}
              name={c.name}
              url={c.url}
              onOpen={() => onOpen(c.resourceId)}
              title={c.error ?? `${c.subject ?? ''}${c.notAfter ? ` · vence ${fmtWhen(c.notAfter)}` : ''}`}
            >
              <span className={cx('text-[12px]', c.state === 'Ok' ? 'text-faint' : 'font-semibold')} style={c.state === 'Ok' ? undefined : { color: certInfo[c.state].color }}>
                {certInfo[c.state].label(c)}
              </span>
            </Row>
          ))}
        </ul>
      )}

      <SubHeader icon={<Globe className="size-3.5" />} title="Publicado en internet" note="según DNS público" />
      {pubs.length === 0 ? (
        <p className="px-4 pb-3 text-[12px] text-faint">{h.internet.state === 'Ok' ? 'Se revisa cada hora.' : 'Requiere salida a internet.'}</p>
      ) : (
        <ul className="pb-2">
          {pubs.map((p) => (
            <Row
              key={p.resourceId}
              color={pubInfo[p.state].color}
              name={p.name}
              url={`https://${p.host}`}
              onOpen={() => onOpen(p.resourceId)}
              title={p.publicAddress ? `${p.host} → ${p.publicAddress}` : p.host}
            >
              <span className="text-[12px] text-muted">{pubInfo[p.state].label}</span>
            </Row>
          ))}
        </ul>
      )}
    </>
  )
}

/** Fila: el nombre abre el recurso en Cosmos; el ↗ abre la página en otra pestaña. */
function Row({ color, name, url, onOpen, title, children }: { color: string; name: string; url: string; onOpen: () => void; title: string; children: ReactNode }) {
  return (
    <li className="flex items-center gap-2 px-4 py-1.5 text-[12.5px] hover:bg-hover">
      <StatusDot color={color} size={7} />
      <button type="button" onClick={onOpen} className="min-w-0 flex-1 truncate text-left hover:text-accent" title={title}>
        {name}
      </button>
      <span className="shrink-0">{children}</span>
      <ExternalLink href={url} icon className="shrink-0">
        <span className="sr-only">Abrir página</span>
      </ExternalLink>
    </li>
  )
}

function Line({ icon, color, title, alarm, children }: { icon: ReactNode; color: string; title: string; alarm?: boolean; children: ReactNode }) {
  return (
    <li className="flex items-start gap-3 px-4 py-2.5">
      <span className="mt-0.5 text-muted" aria-hidden>{icon}</span>
      <span className="min-w-0 flex-1">
        <span className="flex items-center gap-1.5 font-medium">
          <span className={cx('inline-flex', alarm && 'live-alarm')}>
            <StatusDot color={color} size={7} />
          </span>
          {title}
        </span>
        <span className="block text-muted">{children}</span>
      </span>
    </li>
  )
}

function SubHeader({ icon, title, note }: { icon: ReactNode; title: string; note: string }) {
  return (
    <p className="flex items-center gap-1.5 border-t border-line px-4 pt-2.5 pb-1 text-[11.5px] font-semibold tracking-[0.3px] text-muted uppercase">
      <span aria-hidden>{icon}</span>
      {title}
      <span className="ml-auto font-normal tracking-normal normal-case text-faint">{note}</span>
    </p>
  )
}
