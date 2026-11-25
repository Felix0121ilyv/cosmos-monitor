import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { Button, ErrorList, Field, IconButton, Input, Modal, Segmented, Select, Switch, TextArea } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { kindLabel, priorityInfo } from '../../lib/status'
import type { Kind, Priority, ProbeInput, ResourceInput, ResourceStatus } from '../../lib/types'

const emptyProbes: Record<Kind, ProbeInput[]> = {
  Server: [{ kind: 'Icmp' }, { kind: 'Tcp', port: 3389 }],
  Website: [{ kind: 'Http', url: 'https://', expectedStatusCode: 200, isCritical: true }],
  Database: [{ kind: 'Tcp', port: 1433, isCritical: true }],
}

function fromResource(r: ResourceStatus): ResourceInput {
  return {
    name: r.name,
    host: r.host,
    kind: r.kind,
    group: r.group,
    isActive: r.isActive,
    parentId: r.parentId,
    dependsOnId: r.dependsOnId,
    probes: r.probes.map((p) => ({
      kind: p.kind,
      port: p.port,
      url: p.url,
      expectedStatusCode: p.expectedStatusCode,
      expectedContent: p.expectedContent,
      isCritical: p.isCritical,
      timeoutSeconds: p.timeoutSeconds,
    })),
    alerting: { priority: r.priority, bellEnabled: r.bellEnabled, mutedUntil: r.mutedUntil, onCallNote: r.onCallNote },
  }
}

/** Crear o editar un recurso. */
export function ResourceFormDialog({ resource, open, onOpenChange }: { resource?: ResourceStatus; open: boolean; onOpenChange: (o: boolean) => void }) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { data: dashboard } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard })
  const [form, setForm] = useState<ResourceInput>(() =>
    resource
      ? fromResource(resource)
      : { name: '', host: '', kind: 'Server', group: null, isActive: true, parentId: null, dependsOnId: null, probes: emptyProbes.Server, alerting: { priority: 'Medium', bellEnabled: false } },
  )

  const set = <K extends keyof ResourceInput>(key: K, value: ResourceInput[K]) => setForm((f) => ({ ...f, [key]: value }))
  const setProbe = (index: number, patch: Partial<ProbeInput>) =>
    setForm((f) => ({ ...f, probes: f.probes.map((p, i) => (i === index ? { ...p, ...patch } : p)) }))

  const save = useMutation({
    mutationFn: async () => {
      const payload: ResourceInput = { ...form, group: form.group?.trim() || null, parentId: form.kind === 'Server' ? null : form.parentId }
      if (resource) {
        await api.updateResource(resource.id, payload)
        return resource.id
      }
      return (await api.createResource(payload)).id
    },
    onSuccess: async (id) => {
      await queryClient.invalidateQueries()
      onOpenChange(false)
      if (!resource) navigate(`/?ver=${id}`)
    },
  })

  const others = (dashboard?.resources ?? []).filter((r) => r.id !== resource?.id)
  const servers = others.filter((r) => r.kind === 'Server')

  return (
    <Modal open={open} onOpenChange={onOpenChange} side title={resource ? `Editar ${resource.name}` : 'Agregar recurso'} description="El monitor solo hace pruebas de lectura: ping, abrir y cerrar una conexión, o pedir una página.">
      <form
        className="space-y-6 pb-4"
        onSubmit={(e) => {
          e.preventDefault()
          save.mutate()
        }}
      >
        <Field label="Tipo">
          <Segmented
            label="Tipo de recurso"
            value={form.kind}
            onChange={(kind) => setForm((f) => ({ ...f, kind, probes: resource && resource.kind === kind ? f.probes : emptyProbes[kind] }))}
            options={(Object.keys(kindLabel) as Kind[]).map((k) => ({ value: k, label: kindLabel[k] }))}
          />
        </Field>

        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Nombre">
            <Input value={form.name} onChange={(e) => set('name', e.target.value)} required placeholder="Por ejemplo, SRV-APP-01" />
          </Field>
          <Field label="Dirección" hint="IP o nombre del equipo en la red.">
            <Input value={form.host} onChange={(e) => set('host', e.target.value)} required placeholder="10.0.0.64" className="type-data" />
          </Field>
        </div>

        {form.kind !== 'Server' && (
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Servidor que lo aloja" hint="Permite decir si falla el sitio o todo el servidor.">
              <Select value={form.parentId ?? ''} onChange={(e) => set('parentId', e.target.value ? Number(e.target.value) : null)}>
                <option value="">Sin servidor asignado</option>
                {servers.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field label="Depende de" hint="Por ejemplo, la base de datos que usa.">
              <Select value={form.dependsOnId ?? ''} onChange={(e) => set('dependsOnId', e.target.value ? Number(e.target.value) : null)}>
                <option value="">Nada</option>
                {others.filter((o) => o.kind !== 'Server').map((o) => (
                  <option key={o.id} value={o.id}>
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
          </div>
        )}

        <Field label="Grupo" hint="Opcional. Sirve para ordenar el inventario.">
          <Input value={form.group ?? ''} onChange={(e) => set('group', e.target.value)} placeholder="Servidores, Sitios IIS…" />
        </Field>

        <section>
          <div className="mb-2 flex items-baseline justify-between">
            <h3 className="text-[13px] font-medium text-muted">Pruebas</h3>
            <span className="text-[12.5px] text-faint">Máximo 8</span>
          </div>
          <ul className="space-y-2.5">
            {form.probes.map((p, i) => (
              <li key={i} className="rounded-lg border border-line-soft bg-bg/50 p-3">
                <div className="flex flex-wrap items-end gap-3">
                  <Field label="Prueba" className="w-[150px]">
                    <Select value={p.kind} onChange={(e) => setProbe(i, { kind: e.target.value as ProbeInput['kind'] })}>
                      <option value="Icmp">Ping</option>
                      <option value="Tcp">Puerto TCP</option>
                      <option value="Http">Página web</option>
                    </Select>
                  </Field>
                  {p.kind === 'Tcp' && (
                    <Field label="Puerto" className="w-[110px]">
                      <Input type="number" min={1} max={65535} value={p.port ?? ''} onChange={(e) => setProbe(i, { port: e.target.value ? Number(e.target.value) : null })} className="type-data" />
                    </Field>
                  )}
                  {p.kind === 'Http' && (
                    <>
                      <Field label="Dirección de la página" className="min-w-[220px] flex-1">
                        <Input value={p.url ?? ''} onChange={(e) => setProbe(i, { url: e.target.value })} className="type-data" />
                      </Field>
                      <Field label="Código esperado" className="w-[120px]">
                        <Input type="number" value={p.expectedStatusCode ?? 200} onChange={(e) => setProbe(i, { expectedStatusCode: Number(e.target.value) })} className="type-data" />
                      </Field>
                    </>
                  )}
                  <IconButton type="button" label="Quitar prueba" onClick={() => set('probes', form.probes.filter((_, j) => j !== i))} disabled={form.probes.length === 1}>
                    <Trash2 className="size-4" />
                  </IconButton>
                </div>
                {p.kind === 'Http' && (
                  <Field label="Texto que debe aparecer en la página (opcional)" className="mt-3">
                    <Input value={p.expectedContent ?? ''} onChange={(e) => setProbe(i, { expectedContent: e.target.value || null })} placeholder="Por ejemplo, Iniciar sesión" />
                  </Field>
                )}
              </li>
            ))}
          </ul>
          {form.probes.length < 8 && (
            <Button type="button" variant="ghost" size="sm" className="mt-2" onClick={() => set('probes', [...form.probes, { kind: 'Tcp', port: 443 }])}>
              <Plus className="size-4" aria-hidden />
              Agregar prueba
            </Button>
          )}
        </section>

        <section className="space-y-4 rounded-lg border border-line-soft p-4">
          <Switch checked={form.alerting.bellEnabled} onChange={(v) => set('alerting', { ...form.alerting, bellEnabled: v })} label={form.alerting.bellEnabled ? 'Avisarme cuando se caiga' : 'Solo observar (sin avisos)'} />
          <Field label="Prioridad" hint={priorityInfo[form.alerting.priority].hint}>
            <Segmented
              label="Prioridad"
              value={form.alerting.priority}
              onChange={(priority: Priority) => set('alerting', { ...form.alerting, priority })}
              options={(Object.keys(priorityInfo) as Priority[]).map((p) => ({ value: p, label: priorityInfo[p].label, color: priorityInfo[p].color }))}
            />
          </Field>
          <Field label="Nota para cuando se caiga">
            <TextArea value={form.alerting.onCallNote ?? ''} maxLength={500} onChange={(e) => set('alerting', { ...form.alerting, onCallNote: e.target.value })} />
          </Field>
        </section>

        <Switch checked={form.isActive} onChange={(v) => set('isActive', v)} label={form.isActive ? 'Vigilar este recurso' : 'En pausa: no se contacta'} />

        <ErrorList messages={save.error instanceof ApiError ? save.error.messages : save.error ? ['No se pudo guardar.'] : null} />

        <div className="flex justify-end gap-2 border-t border-line-soft pt-5">
          <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
            Cancelar
          </Button>
          <Button type="submit" variant="primary" busy={save.isPending}>
            {resource ? 'Guardar cambios' : 'Agregar recurso'}
          </Button>
        </div>
      </form>
    </Modal>
  )
}
