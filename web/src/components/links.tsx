import { ExternalLink as ExternalIcon } from 'lucide-react'
import { Fragment, type ReactNode } from 'react'
import { cx } from './ui'

/**
 * Enlace a una página externa (pedido 20-nov): azul, se abre en otra pestaña.
 * Detiene el clic para que no abra también la fila o tarjeta donde está.
 */
export function ExternalLink({ href, children, className, icon = false }: { href: string; children?: ReactNode; className?: string; icon?: boolean }) {
  return (
    <a
      href={href}
      target="_blank"
      rel="noopener noreferrer"
      onClick={(e) => e.stopPropagation()}
      onKeyDown={(e) => e.stopPropagation()}
      className={cx('text-accent underline-offset-2 hover:underline', icon && 'inline-flex items-center gap-1', className)}
      title={`Abrir ${href} en otra pestaña`}
    >
      {children ?? href}
      {icon && <ExternalIcon className="size-3 shrink-0" aria-hidden />}
    </a>
  )
}

// Direcciones http(s) dentro de un texto; se quitan signos finales que no son parte de la dirección ("…/: HTTP 470").
const URL_RE = /https?:\/\/[^\s<>"'()]+/g
const TRAILING = /[.,;:!?]+$/

/** Primera dirección http(s) de un texto, o null. */
export function firstUrl(text: string | null | undefined): string | null {
  const m = text?.match(/https?:\/\/[^\s<>"'()]+/)
  return m ? m[0].replace(TRAILING, '') : null
}

/** Muestra un texto convirtiendo en enlace cada dirección http(s) que contenga. */
export function Linkify({ text }: { text: string | null | undefined }) {
  if (!text) return null
  const parts: ReactNode[] = []
  let last = 0
  for (const match of text.matchAll(URL_RE)) {
    const raw = match[0]
    const url = raw.replace(TRAILING, '')
    const start = match.index ?? 0
    if (start > last) parts.push(text.slice(last, start))
    parts.push(<ExternalLink key={start} href={url} className="break-all" />)
    last = start + url.length
  }
  if (parts.length === 0) return <>{text}</>
  if (last < text.length) parts.push(text.slice(last))
  return (
    <>
      {parts.map((p, i) => (
        <Fragment key={i}>{p}</Fragment>
      ))}
    </>
  )
}

/** Dirección web de un sitio (la de su prueba HTTP); null si no es un sitio web. */
export function siteUrl(r: { kind: string; host: string; probes?: { url: string | null }[] }): string | null {
  if (r.kind !== 'Website') return null
  const fromProbe = r.probes?.find((p) => p.url && /^https?:\/\//i.test(p.url))?.url
  return fromProbe ?? (r.host ? `https://${r.host}` : null)
}

/** El host de un recurso: enlace azul si es un sitio web, texto normal si no. */
export function HostLink({ resource, className }: { resource: { kind: string; host: string; probes?: { url: string | null }[] }; className?: string }) {
  const url = siteUrl(resource)
  if (!url) return <span className={className}>{resource.host}</span>
  return (
    <ExternalLink href={url} className={className} icon>
      {resource.host}
    </ExternalLink>
  )
}
