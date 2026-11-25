import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Button, ErrorList, Field, Modal, Segmented, Switch, TextArea } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtWhen } from '../../lib/format'
import { priorityInfo } from '../../lib/status'
import type { Priority, ResourceStatus } from '../../lib/types'

type Mute = 'none' | '1h' | '4h' | 'morning'

function muteUntil(choice: Mute): string | null {
  const now = new Date()
  if (choice === '1h') return new Date(now.getTime() + 3_600_000).toISOString()
  if (choice === '4h') return new Date(now.getTime() + 4 * 3_600_000).toISOString()
  if (choice === 'morning') {
    const d = new Date(now)
    d.setDate(d.getDate() + (d.getHours() >= 8 ? 1 : 0))
    d.setHours(8, 0, 0, 0)
    return d.toISOString()
  }
  return null
}

/** Campana de un recurso: prioridad, avisos activos, silencio temporal y nota para cuando se caiga. */
export function BellDialog({ resource, open, onOpenChange }: { resource: ResourceStatus; open: boolean; onOpenChange: (o: boolean) => void }) {
  const queryClient = useQueryClient()
  const stillMuted = resource.mutedUntil && new Date(resource.mutedUntil) > new Date()
  const [priority, setPriority] = useState<Priority>(resource.priority)
  const [bell, setBell] = useState(resource.bellEnabled)
  const [mute, setMute] = useState<Mute | 'keep'>(stillMuted ? 'keep' : 'none')
  const [note, setNote] = useState(resource.onCallNote ?? '')

  const save = useMutation({
    mutationFn: () =>
      api.updateAlerting(resource.id, {
        priority,
        bellEnabled: bell,
        mutedUntil: mute === 'keep' ? resource.mutedUntil : muteUntil(mute),
        onCallNote: note.trim() || null,
      }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
      await queryClient.invalidateQueries({ queryKey: ['resource', resource.id] })
      onOpenChange(false)
    },
  })

  const muteOptions: { value: Mute | 'keep'; label: string }[] = [
    ...(stillMuted ? [{ value: 'keep' as const, label: `Hasta ${fmtWhen(resource.mutedUntil)}` }] : []),
    { value: 'none', label: 'Sin silencio' },
    { value: '1h', label: '1 hora' },
    { value: '4h', label: '4 horas' },
    { value: 'morning', label: 'Hasta mañana 8:00' },
  ]

  return (
    <Modal open={open} onOpenChange={onOpenChange} title={`Campana de ${resource.name}`} description="Decide cuánto te importa este recurso y cómo te avisa si se cae." wide>
      <form
        className="space-y-6"
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate()
        }}
      >
        <Switch checked={bell} onChange={setBell} label={bell ? 'Avisarme cuando se caiga' : 'Solo observar (sin avisos)'} />

        <Field label="Prioridad" hint={priorityInfo[priority].hint}>
          <Segmented
            label="Prioridad"
            value={priority}
            onChange={setPriority}
            options={(Object.keys(priorityInfo) as Priority[]).map((p) => ({ value: p, label: priorityInfo[p].label, color: priorityInfo[p].color }))}
          />
        </Field>

        <Field label="Silenciar por un tiempo" hint="Útil durante un mantenimiento programado. Se sigue registrando todo.">
          <Segmented label="Silenciar" value={mute} onChange={setMute} options={muteOptions} />
        </Field>

        <Field label="Nota para cuando se caiga" hint="Aparece dentro de la alerta. Por ejemplo: reiniciar el app pool o a quién llamar.">
          <TextArea value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} placeholder="Qué hacer si este recurso se cae" />
        </Field>

        <ErrorList messages={save.error instanceof ApiError ? save.error.messages : save.error ? ['No se pudo guardar.'] : null} />

        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
            Cancelar
          </Button>
          <Button type="submit" variant="primary" busy={save.isPending}>
            Guardar campana
          </Button>
        </div>
      </form>
    </Modal>
  )
}
