import { CircleCheck, CircleX, ExternalLink as ExternalIcon, Lightbulb, NotebookPen } from 'lucide-react'
import { Linkify, firstUrl } from '../../components/links'
import { cx } from '../../components/ui'
import { fmtMs } from '../../lib/format'
import type { Diagnosis, ProbeOutcome } from '../../lib/types'

const levelColor: Record<Diagnosis['level'], string> = {
  Ok: 'var(--ok)',
  Info: 'var(--confirm)',
  Warning: 'var(--warn)',
  Problem: 'var(--down)',
  Unknown: 'var(--paused)',
}

/** "Qué pasó / qué no pasó / causa probable": el corazón de Cosmos Monitor. */
export function DiagnosisBlock({ diagnosis, note, large = false }: { diagnosis: Diagnosis | null; note?: string | null; large?: boolean }) {
  if (!diagnosis) return null
  const color = levelColor[diagnosis.level]

  return (
    <div>
      <p className={cx('font-semibold leading-snug type-wide', large ? 'text-[22px]' : 'text-[17px]')} style={{ color: diagnosis.level === 'Ok' ? 'var(--text)' : color }}>
        {diagnosis.headline}
      </p>

      {(diagnosis.happened.length > 0 || diagnosis.notHappened.length > 0) && (
        <ul className={cx('mt-4 space-y-2.5', large && 'text-[15px]')}>
          {diagnosis.happened.map((line) => (
            <li key={`h-${line}`} className="flex gap-2.5">
              <CircleX className="mt-0.5 size-[17px] shrink-0 text-down" aria-label="Qué pasó" />
              <span><Linkify text={line} /></span>
            </li>
          ))}
          {diagnosis.notHappened.map((line) => (
            <li key={`n-${line}`} className="flex gap-2.5">
              <CircleCheck className="mt-0.5 size-[17px] shrink-0 text-ok" aria-label="Qué no pasó" />
              <span className="text-muted"><Linkify text={line} /></span>
            </li>
          ))}
        </ul>
      )}

      {diagnosis.likelyCause && (
        <div className="mt-4 flex gap-2.5 rounded-md bg-bg/60 px-3.5 py-3 text-sm">
          <Lightbulb className="mt-0.5 size-[17px] shrink-0 text-accent" aria-hidden />
          <p>
            <span className="font-medium">Causa probable. </span>
            <span className="text-muted"><Linkify text={diagnosis.likelyCause} /></span>
          </p>
        </div>
      )}

      {note && (
        <div className="mt-3 flex gap-2.5 px-3.5 text-sm">
          <NotebookPen className="mt-0.5 size-[17px] shrink-0 text-muted" aria-hidden />
          <p className="text-muted">
            <span className="font-medium text-text">Tu nota. </span>
            <Linkify text={note} />
          </p>
        </div>
      )}
    </div>
  )
}

/** Resultado de cada prueba de la última verificación. */
export function ProbeResults({ probes }: { probes: ProbeOutcome[] }) {
  if (probes.length === 0) return <p className="text-sm text-faint">Todavía no hay resultados de pruebas.</p>
  return (
    <ul className="flex flex-wrap gap-2">
      {probes.map((p) => {
        // Si la prueba es de una página, TODO el recuadro abre la página en otra pestaña (pedido 20-nov).
        const url = firstUrl(p.label)
        const chip = cx('inline-flex items-center gap-2 rounded-full border px-3 py-1 text-[13px] type-data', url && 'cursor-pointer hover:bg-accent-soft')
        const style = { borderColor: `color-mix(in oklab, ${p.success ? 'var(--ok)' : 'var(--down)'} 35%, transparent)` }
        const content = (
          <>
            <span className="size-1.5 rounded-full" style={{ background: p.success ? 'var(--ok)' : 'var(--down)' }} aria-hidden />
            <span className={cx('max-w-[40ch] truncate', url && 'text-accent underline-offset-2 group-hover:underline')}>{p.label}</span>
            {url && <ExternalIcon className="size-3 shrink-0 text-accent" aria-hidden />}
            <span className="text-muted">{p.success ? fmtMs(p.latencyMs) : shortFailure(p)}</span>
          </>
        )
        return (
          <li key={p.label}>
            {url ? (
              <a
                href={url}
                target="_blank"
                rel="noopener noreferrer"
                onClick={(e) => e.stopPropagation()}
                className={cx(chip, 'group')}
                style={style}
                title={`Abrir ${url} en otra pestaña${p.detail ? `\n${p.detail}` : ''}`}
              >
                {content}
              </a>
            ) : (
              <span className={chip} style={style} title={p.detail ?? undefined}>
                {content}
              </span>
            )}
          </li>
        )
      })}
    </ul>
  )
}

function shortFailure(p: ProbeOutcome): string {
  switch (p.failure) {
    case 'Timeout':
      return 'sin respuesta'
    case 'Refused':
      return 'rechazada'
    case 'Dns':
      return 'DNS'
    case 'Tls':
      return 'TLS'
    case 'HttpStatus':
      return p.httpStatusCode ? `HTTP ${p.httpStatusCode}` : 'error HTTP'
    case 'ContentMismatch':
      return 'contenido distinto'
    case 'Unreachable':
      return 'inalcanzable'
    default:
      return 'falló'
  }
}
