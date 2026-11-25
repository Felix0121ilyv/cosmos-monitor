import { Linkify } from '../../components/links'
import { useMutation } from '@tanstack/react-query'
import { X } from 'lucide-react'
import { Link } from 'react-router'
import { Button, IconButton } from '../../components/ui'
import { api } from '../../lib/api'
import { useLive } from '../../lib/live'
import { parseAlertMessage, priorityInfo } from '../../lib/status'
import type { Alert } from '../../lib/types'

/** Avisos en pantalla cuando llega una alerta nueva (arriba a la derecha). */
export function AlertToaster() {
  const { toasts } = useLive()
  if (toasts.length === 0) return null
  return (
    <div className="fixed top-20 right-4 z-50 flex w-[400px] max-w-[calc(100vw-32px)] flex-col gap-3" role="region" aria-label="Alertas nuevas">
      {toasts.map((t) => (
        <Toast key={t.id} alert={t} />
      ))}
    </div>
  )
}

function Toast({ alert }: { alert: Alert }) {
  const { dismissToast } = useLive()
  const ack = useMutation({ mutationFn: () => api.acknowledge(alert.id), onSuccess: () => dismissToast(alert.id) })
  const color = priorityInfo[alert.priority].color
  const happened = parseAlertMessage(alert.message).find((p) => p.kind === 'happened')

  return (
    <div role="alert" className="toast-in overflow-hidden rounded-lg border border-line bg-raised shadow-pop" style={{ boxShadow: `inset 4px 0 0 ${color}, var(--shadow-pop)` }}>
      <div className="flex items-start gap-3 py-3.5 pr-2 pl-5">
        <div className="min-w-0 flex-1">
          <p className="text-[13px] font-medium" style={{ color }}>
            Prioridad {priorityInfo[alert.priority].label.toLowerCase()}
          </p>
          <p className="mt-0.5 font-semibold leading-snug">{alert.resourceName}</p>
          {happened && <p className="mt-1 text-sm text-muted"><Linkify text={happened.text} /></p>}
          <div className="mt-3 flex gap-2">
            <Button size="sm" variant="primary" busy={ack.isPending} onClick={() => ack.mutate()}>
              Marcar como enterado
            </Button>
            <Link to={`/recursos/${alert.resourceId}`} onClick={() => dismissToast(alert.id)} className="inline-flex h-8 items-center rounded-md px-3 text-[13px] text-muted hover:bg-hover hover:text-text">
              Ver diagnóstico
            </Link>
          </div>
        </div>
        <IconButton label="Ocultar aviso" onClick={() => dismissToast(alert.id)}>
          <X className="size-4" />
        </IconButton>
      </div>
    </div>
  )
}
