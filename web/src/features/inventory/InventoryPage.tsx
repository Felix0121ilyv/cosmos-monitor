import { HostLink, Linkify } from '../../components/links'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bell, BellOff, Plus, Search } from 'lucide-react'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { useAuth } from '../../app/auth'
import { Button, EmptyState, ErrorList, Input, Loading, Modal, PageTitle, Segmented, StatusDot } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtMs } from '../../lib/format'
import { kindLabel, nodeColor, priorityInfo, statusLabel } from '../../lib/status'
import type { Kind, ResourceStatus } from '../../lib/types'
import { ResourceFormDialog } from './ResourceForm'

export function InventoryPage() {
  const { isAdmin } = useAuth()
  const [params, setParams] = useSearchParams()
  const [kind, setKind] = useState<Kind | 'all'>('all')
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState<ResourceStatus | null>(null)
  const [deleting, setDeleting] = useState<ResourceStatus | null>(null)
  const creating = params.get('nuevo') === '1'
  const { data, error, isLoading } = useQuery({ queryKey: ['dashboard'], queryFn: api.dashboard })

  const list = (data?.resources ?? [])
    .filter((r) => kind === 'all' || r.kind === kind)
    .filter((r) => !query || `${r.name} ${r.host} ${r.parentName ?? ''}`.toLowerCase().includes(query.toLowerCase()))
    .sort((a, b) => (a.parentName ?? a.name).localeCompare(b.parentName ?? b.name, 'es') || (a.kind === 'Server' ? -1 : 1) || a.name.localeCompare(b.name, 'es'))

  return (
    <div>
      <PageTitle
        title="Inventario"
        description="Todo lo que el monitor vigila, con sus pruebas y su campana."
        action={
          isAdmin && (
            <Button variant="primary" onClick={() => setParams({ nuevo: '1' })}>
              <Plus className="size-4" aria-hidden />
              Agregar recurso
            </Button>
          )
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Segmented
          label="Filtrar por tipo"
          value={kind}
          onChange={setKind}
          options={[{ value: 'all' as const, label: 'Todos' }, ...(Object.keys(kindLabel) as Kind[]).map((k) => ({ value: k, label: kindLabel[k] }))]}
        />
        <div className="relative w-full max-w-[320px]">
          <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-faint" aria-hidden />
          <Input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Buscar por nombre o dirección" className="pl-9" aria-label="Buscar recurso" />
        </div>
      </div>

      {isLoading ? (
        <Loading />
      ) : error ? (
        <ErrorList messages={error instanceof ApiError ? error.messages : ['No se pudo leer el inventario.']} />
      ) : list.length === 0 ? (
        <EmptyState title={query ? 'Nada coincide con la búsqueda' : 'El inventario está vacío'}>
          {!query && isAdmin && (
            <>
              Agrega un recurso o <Link to="/importar" className="text-accent underline">impórtalos desde MonitoreoSIS</Link>.
            </>
          )}
        </EmptyState>
      ) : (
        <div className="overflow-x-auto rounded-lg border border-line-soft bg-raised">
          <table className="w-full min-w-[880px] text-left text-sm">
            <thead className="border-b border-line-soft text-[13px] text-muted">
              <tr>
                <th className="px-5 py-3 font-medium">Recurso</th>
                <th className="px-3 py-3 font-medium">Estado</th>
                <th className="px-3 py-3 font-medium">Pruebas</th>
                <th className="px-3 py-3 font-medium">Campana</th>
                {isAdmin && <th className="px-5 py-3 text-right font-medium"><span className="sr-only">Acciones</span></th>}
              </tr>
            </thead>
            <tbody className="divide-y divide-line-soft">
              {list.map((r) => (
                <tr key={r.id} className="hover:bg-hover/60">
                  <td className="px-5 py-3">
                    <Link to={`/recursos/${r.id}`} className="font-medium hover:text-accent">
                      {r.name}
                    </Link>
                    <span className="block text-[13px] text-muted">
                      {kindLabel[r.kind]}
                      {r.parentName ? ` en ${r.parentName}` : ''}
                      <span className="text-faint type-data"> <HostLink resource={r} /></span>
                    </span>
                  </td>
                  <td className="px-3 py-3">
                    <span className="flex items-center gap-2" style={{ color: nodeColor(r) }}>
                      <StatusDot color={nodeColor(r)} pulse={r.status === 'Down'} />
                      {statusLabel(r)}
                    </span>
                    {r.isActive && r.status !== 'Down' && <span className="block text-[13px] text-muted type-data">{fmtMs(r.lastLatencyMs)}</span>}
                  </td>
                  <td className="px-3 py-3">
                    <span className="flex flex-wrap gap-1.5">
                      {r.probes.map((p) => (
                        <span key={p.label} className="max-w-[240px] truncate rounded-full border border-line px-2 py-0.5 text-[12.5px] text-muted type-data" title={p.label}>
                          <Linkify text={p.label} />
                        </span>
                      ))}
                    </span>
                  </td>
                  <td className="px-3 py-3">
                    {r.bellEnabled ? (
                      <span className="inline-flex items-center gap-1.5" style={{ color: priorityInfo[r.priority].color }}>
                        <Bell className="size-4" aria-hidden />
                        {priorityInfo[r.priority].label}
                      </span>
                    ) : (
                      <span className="inline-flex items-center gap-1.5 text-faint">
                        <BellOff className="size-4" aria-hidden />
                        Observando
                      </span>
                    )}
                  </td>
                  {isAdmin && (
                    <td className="px-5 py-3 text-right whitespace-nowrap">
                      <Button size="sm" variant="ghost" onClick={() => setEditing(r)}>
                        Editar
                      </Button>
                      <Button size="sm" variant="ghost" className="hover:text-down" onClick={() => setDeleting(r)}>
                        Borrar
                      </Button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {isAdmin && creating && <ResourceFormDialog open onOpenChange={(o) => !o && setParams({})} />}
      {isAdmin && editing && <ResourceFormDialog resource={editing} open onOpenChange={(o) => !o && setEditing(null)} />}
      {isAdmin && deleting && <DeleteDialog resource={deleting} onClose={() => setDeleting(null)} />}
    </div>
  )
}

function DeleteDialog({ resource, onClose }: { resource: ResourceStatus; onClose: () => void }) {
  const queryClient = useQueryClient()
  const remove = useMutation({
    mutationFn: () => api.deleteResource(resource.id),
    onSuccess: async () => {
      await queryClient.invalidateQueries()
      onClose()
    },
  })
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={`Borrar ${resource.name}`} description="Se borra del monitor con su historial, caídas y alertas. El servidor real no se toca.">
      <ErrorList messages={remove.error instanceof ApiError ? remove.error.messages : null} />
      <div className="mt-2 flex justify-end gap-2">
        <Button variant="ghost" onClick={onClose}>
          Cancelar
        </Button>
        <Button variant="danger" busy={remove.isPending} onClick={() => remove.mutate()}>
          Borrar del monitor
        </Button>
      </div>
    </Modal>
  )
}
