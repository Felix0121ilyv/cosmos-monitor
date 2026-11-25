import { Activity, Database, Globe, Server } from 'lucide-react'
import { nodeColor } from '../lib/status'
import type { Kind, ResourceStatus } from '../lib/types'
import { softOf } from './ui'

/** Marca de Cosmos: cuadro azul institucional con una línea de pulso (misma forma que la gota de Tickets). */
export function Logo({ size = 26 }: { size?: number }) {
  return (
    <span className="grid shrink-0 place-items-center rounded-lg bg-accent text-white" style={{ width: size, height: size }} aria-hidden>
      <Activity style={{ width: size * 0.56, height: size * 0.56 }} strokeWidth={2.4} />
    </span>
  )
}

const kindIcon = { Server, Website: Globe, Database } satisfies Record<Kind, typeof Server>

/** Ícono del tipo de equipo en un cuadro con el fondo suave de su estado (como los KPI de Tickets). */
export function ResourceIcon({ resource, size = 'md' }: { resource: ResourceStatus; size?: 'sm' | 'md' | 'lg' }) {
  const Icon = kindIcon[resource.kind]
  const color = nodeColor(resource)
  const box = size === 'lg' ? 'size-10' : size === 'md' ? 'size-8' : 'size-7'
  const icon = size === 'lg' ? 'size-5' : size === 'md' ? 'size-4' : 'size-[15px]'
  return (
    <span className={`${box} inline-grid shrink-0 place-items-center rounded-lg`} style={{ background: softOf(color), color }} aria-hidden>
      <Icon className={icon} strokeWidth={2} />
    </span>
  )
}

export function KindIcon({ kind, className }: { kind: Kind; className?: string }) {
  const Icon = kindIcon[kind]
  return <Icon className={className ?? 'size-4'} strokeWidth={1.9} aria-hidden />
}

/** Iniciales para el avatar ("admin@gmail.com" → "AD"). */
export function initials(name: string | null | undefined): string {
  const base = (name ?? '').split('@')[0].replace(/[._-]+/g, ' ').trim()
  const parts = base.split(/\s+/).filter(Boolean)
  if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase()
  return base.slice(0, 2).toUpperCase() || '?'
}

export function Avatar({ name, size = 26, dark = false }: { name?: string | null; size?: number; dark?: boolean }) {
  return (
    <span
      className={`inline-grid shrink-0 place-items-center rounded-full font-bold ${dark ? 'bg-[#009fda] text-white' : 'bg-accent-soft text-accent'}`}
      style={{ width: size, height: size, fontSize: size * 0.42 }}
      aria-hidden
    >
      {initials(name)}
    </span>
  )
}
