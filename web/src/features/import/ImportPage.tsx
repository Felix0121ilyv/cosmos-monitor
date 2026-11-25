import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ShieldCheck } from 'lucide-react'
import { useState } from 'react'
import { Navigate } from 'react-router'
import { useAuth } from '../../app/auth'
import { Button, ErrorList, Field, Input, PasswordInput, PageTitle, Panel, StatusDot, cx } from '../../components/ui'
import { ApiError, api, type SisCredentials } from '../../lib/api'
import { fmtWhen } from '../../lib/format'
import { kindLabel } from '../../lib/status'
import type { ComparisonReport, ImportPreview } from '../../lib/types'

const actionLabel = { New: 'Se agregará', Duplicate: 'Ya existe', Skip: 'Se omite' } as const

// La dirección de MonitoreoSIS no va en el código: se recuerda en este navegador después de usarla.
const SIS_URL_KEY = 'cosmos.sisUrl'
function readSavedUrl() {
  try { return localStorage.getItem(SIS_URL_KEY) ?? '' } catch { return '' }
}
function saveUrl(url: string) {
  try { localStorage.setItem(SIS_URL_KEY, url) } catch { /* sin almacenamiento: no pasa nada */ }
}

/** Traer el inventario de MonitoreoSIS y comparar su estado con el de Cosmos. */
export function ImportPage() {
  const { isAdmin } = useAuth()
  const queryClient = useQueryClient()
  const [creds, setCreds] = useState<SisCredentials>(() => ({ apiBaseUrl: readSavedUrl(), username: 'admin', password: '' }))
  const [excluded, setExcluded] = useState<Set<string>>(new Set())
  const [preview, setPreview] = useState<ImportPreview | null>(null)
  const [report, setReport] = useState<ComparisonReport | null>(null)
  const [result, setResult] = useState<string | null>(null)

  const previewMutation = useMutation({ mutationFn: () => api.importPreview(creds), onSuccess: (p) => { setPreview(p); setResult(null); saveUrl(creds.apiBaseUrl) } })
  const commit = useMutation({
    mutationFn: () => api.importCommit({ ...creds, excludeKeys: [...excluded] }),
    onSuccess: async (r) => {
      setResult(`Se agregaron ${r.created} recursos en modo observación (sin avisos).`)
      setPreview(null)
      await queryClient.invalidateQueries()
    },
  })
  const compare = useMutation({ mutationFn: () => api.compare(creds), onSuccess: setReport })

  if (!isAdmin) return <Navigate to="/" replace />

  const busy = previewMutation.isPending || commit.isPending || compare.isPending
  const error = [previewMutation.error, commit.error, compare.error].find(Boolean)

  return (
    <div className="mx-auto max-w-[1080px]">
      <PageTitle title="Importar y comparar" description="Trae la lista de servidores de MonitoreoSIS y mira en qué casos MonitoreoSIS y este monitor no coinciden." />

      <div className="grid gap-5 lg:grid-cols-[380px_minmax(0,1fr)]">
        <Panel title="Acceso a MonitoreoSIS">
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault()
              previewMutation.mutate()
            }}
          >
            <Field label="Dirección de su API">
              <Input value={creds.apiBaseUrl} onChange={(e) => setCreds({ ...creds, apiBaseUrl: e.target.value })} placeholder="http://servidor:8083" required className="type-data" />
            </Field>
            <Field label="Usuario">
              <Input value={creds.username} onChange={(e) => setCreds({ ...creds, username: e.target.value })} autoComplete="off" />
            </Field>
            <Field label="Contraseña">
              <PasswordInput value={creds.password} onChange={(e) => setCreds({ ...creds, password: e.target.value })} autoComplete="off" required />
            </Field>
            <p className="flex gap-2 text-[13px] text-muted">
              <ShieldCheck className="mt-0.5 size-4 shrink-0 text-ok" aria-hidden />
              Solo se lee. La contraseña se usa en esta operación y no se guarda en ningún lado.
            </p>
            <div className="flex flex-wrap gap-2">
              <Button type="submit" variant="primary" busy={previewMutation.isPending} disabled={busy}>
                Ver qué se importaría
              </Button>
              <Button type="button" busy={compare.isPending} disabled={busy || !creds.password} onClick={() => compare.mutate()}>
                Comparar estados
              </Button>
            </div>
          </form>
        </Panel>

        <div className="min-w-0 space-y-5">
          <ErrorList messages={error instanceof ApiError ? error.messages : error ? ['No se pudo hablar con MonitoreoSIS.'] : null} />
          {result && <p className="rounded-lg border border-ok/40 bg-ok/10 px-4 py-3 text-sm text-ok">{result}</p>}

          {preview && (
            <Panel
              title={`Vista previa: ${preview.toCreate} nuevos, ${preview.duplicates} ya existen, ${preview.skipped} se omiten`}
              action={
                <Button variant="primary" size="sm" busy={commit.isPending} disabled={busy || preview.toCreate === 0} onClick={() => commit.mutate()}>
                  Importar {preview.toCreate - [...excluded].filter((k) => preview.items.find((i) => i.key === k)?.action === 'New').length}
                </Button>
              }
              bodyClassName="p-0"
            >
              <ul className="divide-y divide-line-soft">
                {preview.items.map((item) => (
                  <li key={item.key} className="flex items-start gap-3 px-5 py-3">
                    {item.action === 'New' ? (
                      <input
                        type="checkbox"
                        className="mt-1 size-4 accent-[var(--accent)]"
                        checked={!excluded.has(item.key)}
                        onChange={(e) => {
                          const next = new Set(excluded)
                          if (e.target.checked) next.delete(item.key)
                          else next.add(item.key)
                          setExcluded(next)
                        }}
                        aria-label={`Importar ${item.name}`}
                      />
                    ) : (
                      <span className="mt-1 size-4" />
                    )}
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-baseline gap-x-3">
                        <span className="font-medium">{item.name}</span>
                        <span className="text-[13px] text-muted">
                          {kindLabel[item.kind]}
                          {item.parentName ? ` en ${item.parentName}` : ''}
                        </span>
                      </div>
                      <p className="text-[13px] text-faint type-data">{item.probes.join(', ')}</p>
                      {item.note && <p className="mt-1 text-[13px] text-muted">{item.note}</p>}
                    </div>
                    <span className={cx('shrink-0 text-[13px]', item.action === 'New' ? 'text-accent' : 'text-faint')}>{actionLabel[item.action]}</span>
                  </li>
                ))}
              </ul>
            </Panel>
          )}

          {report && <Comparison report={report} />}

          {!preview && !report && !result && (
            <div className="rounded-lg border border-dashed border-line px-6 py-10 text-sm text-muted">
              Escribe la contraseña de MonitoreoSIS para ver qué se importaría o para comparar cómo ve cada monitor a tus servidores.
            </div>
          )}
        </div>
      </div>
    </div>
  )
}

function Comparison({ report }: { report: ComparisonReport }) {
  const rows = [...report.rows].sort((a, b) => Number(a.agree) - Number(b.agree) || a.name.localeCompare(b.name, 'es'))
  return (
    <Panel title={`Comparación de las ${fmtWhen(report.generatedAt)}: ${report.agree} coinciden y ${report.disagree} no`} bodyClassName="p-0">
      <div className="overflow-x-auto">
        <table className="w-full min-w-[680px] text-left text-sm">
          <thead className="border-b border-line-soft text-[13px] text-muted">
            <tr>
              <th className="px-5 py-3 font-medium">Recurso</th>
              <th className="px-3 py-3 font-medium">MonitoreoSIS</th>
              <th className="px-3 py-3 font-medium">Este monitor</th>
              <th className="px-5 py-3 font-medium">Conclusión</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line-soft">
            {rows.map((r) => (
              <tr key={`${r.kind}-${r.name}`} className={r.agree ? undefined : 'bg-warn/5'}>
                <td className="px-5 py-3 font-medium">{r.name}</td>
                <td className="px-3 py-3">
                  <Verdict text={r.monitoreoSis} />
                </td>
                <td className="px-3 py-3">
                  <Verdict text={r.cosmos} />
                  {r.cosmosDiagnosis && <span className="block text-[12.5px] text-muted">{r.cosmosDiagnosis}</span>}
                </td>
                <td className="px-5 py-3 text-[13px] text-muted">{r.agree ? 'Coinciden' : r.verdict}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Panel>
  )
}

function Verdict({ text }: { text: string }) {
  const color = text === 'Caído' ? 'var(--down)' : text === 'En línea' ? 'var(--ok)' : text === 'Lento' ? 'var(--warn)' : 'var(--paused)'
  return (
    <span className="inline-flex items-center gap-2" style={{ color }}>
      <StatusDot color={color} size={7} />
      {text}
    </span>
  )
}
