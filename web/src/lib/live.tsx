import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useNavigate } from 'react-router'
import { playAlertSound, showDesktopNotification } from './notify'
import type { Alert, Dashboard, ResourceStatus } from './types'

export type LiveState = 'connecting' | 'live' | 'offline'

interface LiveContextValue {
  state: LiveState
  toasts: Alert[]
  dismissToast: (id: number) => void
}

const LiveContext = createContext<LiveContextValue>({ state: 'connecting', toasts: [], dismissToast: () => {} })

export const useLive = () => useContext(LiveContext)

/**
 * Conexión en vivo con la API (SignalR):
 *  - resourceUpdated → actualiza el recurso en el panel al instante.
 *  - alertRaised → aviso en pantalla, sonido y notificación de escritorio según la prioridad.
 *  - Las alertas críticas repiten el sonido cada 30 s hasta que se marcan como enterado.
 */
export function LiveProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const [state, setState] = useState<LiveState>('connecting')
  const [toasts, setToasts] = useState<Alert[]>([])
  const repeaters = useRef(new Map<number, number>())
  const refreshTimer = useRef<number | undefined>(undefined)

  const stopRepeat = useCallback((id: number) => {
    const timer = repeaters.current.get(id)
    if (timer) {
      window.clearInterval(timer)
      repeaters.current.delete(id)
    }
  }, [])

  const dismissToast = useCallback(
    (id: number) => setToasts((list) => list.filter((t) => t.id !== id)),
    [],
  )

  useEffect(() => {
    let disposed = false
    const connection: HubConnection = new HubConnectionBuilder()
      .withUrl('/hubs/monitor', { withCredentials: true })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 20000, 30000])
      .configureLogging(LogLevel.Warning)
      .build()

    // Los contadores del panel se recalculan con una recarga breve y agrupada.
    const scheduleRefresh = () => {
      window.clearTimeout(refreshTimer.current)
      refreshTimer.current = window.setTimeout(() => {
        void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
      }, 1500)
    }

    connection.on('resourceUpdated', (resource: ResourceStatus) => {
      queryClient.setQueryData<Dashboard>(['dashboard'], (current) =>
        current ? { ...current, resources: current.resources.map((r) => (r.id === resource.id ? resource : r)) } : current,
      )
      void queryClient.invalidateQueries({ queryKey: ['resource', resource.id] })
      scheduleRefresh()
    })

    const onIncident = () => {
      void queryClient.invalidateQueries({ queryKey: ['incidents'] })
      void queryClient.invalidateQueries({ queryKey: ['timeline'] })
      scheduleRefresh()
    }
    connection.on('incidentOpened', onIncident)
    connection.on('incidentClosed', onIncident)

    connection.on('alertRaised', (alert: Alert) => {
      setToasts((list) => [alert, ...list.filter((t) => t.id !== alert.id)].slice(0, 4))
      if (alert.sound) playAlertSound(alert.priority)
      if (alert.desktopNotification) showDesktopNotification(alert, () => navigate(`/recursos/${alert.resourceId}`))
      if (alert.repeatUntilAcknowledged) {
        const timer = window.setInterval(() => playAlertSound(alert.priority), 30_000)
        repeaters.current.set(alert.id, timer)
      }
      void queryClient.invalidateQueries({ queryKey: ['alerts'] })
      scheduleRefresh()
    })

    connection.on('alertChanged', (alert: Alert) => {
      if (alert.acknowledgedAt || alert.resolvedAt) stopRepeat(alert.id)
      if (alert.resolvedAt) dismissToast(alert.id)
      void queryClient.invalidateQueries({ queryKey: ['alerts'] })
      scheduleRefresh()
    })

    connection.onreconnecting(() => setState('connecting'))
    connection.onreconnected(() => {
      setState('live')
      void queryClient.invalidateQueries()
    })
    connection.onclose(() => setState('offline'))

    connection
      .start()
      .then(() => !disposed && setState('live'))
      .catch(() => !disposed && setState('offline'))

    const repeatersMap = repeaters.current
    return () => {
      disposed = true
      window.clearTimeout(refreshTimer.current)
      repeatersMap.forEach((t) => window.clearInterval(t))
      repeatersMap.clear()
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop()
    }
  }, [queryClient, navigate, stopRepeat, dismissToast])

  const value = useMemo(() => ({ state, toasts, dismissToast }), [state, toasts, dismissToast])
  return <LiveContext.Provider value={value}>{children}</LiveContext.Provider>
}
