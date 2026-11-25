import type { Alert, Kind, Priority, ResourceStatus, Status } from './types'

/** Cada estado tiene un nombre y un color con un único significado. */
export const statusInfo: Record<Status, { label: string; color: string; tone: 'ok' | 'warn' | 'down' | 'confirm' | 'paused' }> = {
  Up: { label: 'En línea', color: 'var(--ok)', tone: 'ok' },
  Slow: { label: 'Lento', color: 'var(--warn)', tone: 'warn' },
  Suspect: { label: 'Verificando', color: 'var(--confirm)', tone: 'confirm' },
  Recovering: { label: 'Recuperándose', color: 'var(--confirm)', tone: 'confirm' },
  Down: { label: 'Caído', color: 'var(--down)', tone: 'down' },
  Pending: { label: 'Sin verificar', color: 'var(--paused)', tone: 'paused' },
  Paused: { label: 'En pausa', color: 'var(--paused)', tone: 'paused' },
}

/**
 * Color "efectivo" en el mapa: un servidor en línea con avisos (ping bloqueado, sitio caído)
 * se muestra en ámbar para que salte a la vista, sin llamarlo caído.
 */
export function nodeColor(r: ResourceStatus): string {
  if (r.status === 'Up' && r.diagnosis?.level === 'Warning') return 'var(--warn)'
  if (r.pendingPermission) return 'var(--paused)'
  return statusInfo[r.status].color
}

export function statusLabel(r: ResourceStatus): string {
  if (r.pendingPermission) return 'Permiso pendiente'
  if (r.status === 'Up' && r.diagnosis?.level === 'Warning') return 'En línea, con avisos'
  return statusInfo[r.status].label
}

export const needsAttention = (r: ResourceStatus) =>
  r.isActive && (r.status === 'Down' || r.status === 'Suspect' || r.status === 'Recovering' || r.diagnosis?.level === 'Warning' || r.diagnosis?.level === 'Problem')

export const kindLabel: Record<Kind, string> = { Server: 'Servidor', Website: 'Sitio web', Database: 'Base de datos' }

export const priorityInfo: Record<Priority, { label: string; color: string; hint: string }> = {
  Low: { label: 'Baja', color: 'var(--p-low)', hint: 'Solo en el panel, a los 5 min' },
  Medium: { label: 'Media', color: 'var(--p-medium)', hint: 'Aviso de escritorio, a los 2 min' },
  High: { label: 'Alta', color: 'var(--p-high)', hint: 'Aviso y sonido, a los 30 s' },
  Critical: { label: 'Crítica', color: 'var(--p-critical)', hint: 'Insiste hasta que marques enterado, a los 15 s' },
}

export function alertColor(a: Alert): string {
  if (a.resolvedAt) return 'var(--ok)'
  return priorityInfo[a.priority].color
}

/**
 * El mensaje de la alerta viene con prefijos ("❌ Qué pasó:", "✅ Qué NO pasó:", "➜ Causa probable:", "📝 Tu nota:").
 * Aquí se convierte en partes con significado para dibujarlas con íconos propios.
 */
export type AlertPart = { kind: 'happened' | 'notHappened' | 'cause' | 'note' | 'text'; text: string }

export function parseAlertMessage(message: string): AlertPart[] {
  const rules: [RegExp, AlertPart['kind']][] = [
    [/^\s*\S*\s*Qué pasó:\s*/i, 'happened'],
    [/^\s*\S*\s*Qué NO pasó:\s*/i, 'notHappened'],
    [/^\s*\S*\s*Causa probable:\s*/i, 'cause'],
    [/^\s*\S*\s*Tu nota:\s*/i, 'note'],
  ]
  return message
    .split(/\r?\n/)
    .filter((l) => l.trim())
    .map((line) => {
      for (const [re, kind] of rules) if (re.test(line)) return { kind, text: line.replace(re, '') }
      return { kind: 'text' as const, text: line }
    })
}
