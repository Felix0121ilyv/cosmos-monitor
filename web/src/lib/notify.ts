import type { Alert, Priority } from './types'

let audio: AudioContext | null = null

/**
 * Sonido de alerta sintetizado (no se descarga ningún archivo).
 * Alta: dos tonos descendentes. Crítica: tres tonos más insistentes.
 */
export function playAlertSound(priority: Priority) {
  try {
    audio ??= new AudioContext()
    const ctx = audio
    if (ctx.state === 'suspended') void ctx.resume()

    const notes = priority === 'Critical' ? [988, 740, 988] : [880, 660]
    const step = priority === 'Critical' ? 0.16 : 0.2
    notes.forEach((freq, i) => {
      const start = ctx.currentTime + i * step
      const osc = ctx.createOscillator()
      const gain = ctx.createGain()
      osc.type = 'sine'
      osc.frequency.value = freq
      gain.gain.setValueAtTime(0.0001, start)
      gain.gain.exponentialRampToValueAtTime(0.18, start + 0.02)
      gain.gain.exponentialRampToValueAtTime(0.0001, start + step * 0.95)
      osc.connect(gain).connect(ctx.destination)
      osc.start(start)
      osc.stop(start + step)
    })
  } catch {
    // Sin audio disponible: el aviso visual sigue funcionando.
  }
}

export const desktopSupported = () => typeof window !== 'undefined' && 'Notification' in window

export const desktopPermission = (): NotificationPermission | 'unsupported' =>
  desktopSupported() ? Notification.permission : 'unsupported'

export async function requestDesktopPermission(): Promise<NotificationPermission | 'unsupported'> {
  if (!desktopSupported()) return 'unsupported'
  return Notification.requestPermission()
}

export function showDesktopNotification(alert: Alert, onClick: () => void) {
  if (!desktopSupported() || Notification.permission !== 'granted') return
  const firstLine = alert.message.split(/\r?\n/)[0]?.replace(/^\s*\S*\s*Qué pasó:\s*/i, '') ?? ''
  const n = new Notification(alert.title, {
    body: firstLine,
    tag: `cosmos-alert-${alert.id}`,
    requireInteraction: alert.repeatUntilAcknowledged,
    icon: '/cosmos.svg',
  })
  n.onclick = () => {
    window.focus()
    onClick()
    n.close()
  }
}
