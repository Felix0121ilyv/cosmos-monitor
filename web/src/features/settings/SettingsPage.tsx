import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useAuth } from '../../app/auth'
import { Button, ErrorList, Field, Input, PasswordInput, PageTitle, Panel, Segmented } from '../../components/ui'
import { ApiError, api } from '../../lib/api'
import { fmtMs, fmtWhen } from '../../lib/format'
import { ScheduleEditor } from './ScheduleEditor'
import { desktopPermission, playAlertSound, requestDesktopPermission } from '../../lib/notify'

export function SettingsPage() {
  const { isAdmin } = useAuth()
  return (
    <div className="mx-auto max-w-[920px] space-y-5">
      <PageTitle title="Ajustes" description="Tu cuenta, los avisos de este navegador y cómo trabaja el monitor." />
      <AccountPanel />
      <NoticesPanel />
      {isAdmin && <UsersPanel />}
      <MonitorPanel />
    </div>
  )
}

function AccountPanel() {
  const { user } = useAuth()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [done, setDone] = useState(false)
  const change = useMutation({
    mutationFn: () => api.changePassword(current, next),
    onSuccess: () => {
      setDone(true)
      setCurrent('')
      setNext('')
    },
  })

  return (
    <Panel title="Tu cuenta">
      <p className="text-sm text-muted">
        Entraste como <span className="font-medium text-text">{user?.username}</span>, con rol {user?.role === 'Admin' ? 'Administrador: puedes ver y editar todo' : 'Visor: puedes ver todo y marcar alertas como enterado'}.
      </p>
      <form
        className="mt-5 grid gap-4 sm:grid-cols-[1fr_1fr_auto] sm:items-end"
        onSubmit={(e) => {
          e.preventDefault()
          setDone(false)
          change.mutate()
        }}
      >
        <Field label="Contraseña actual">
          <PasswordInput autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} required />
        </Field>
        <Field label="Contraseña nueva">
          <PasswordInput autoComplete="new-password" value={next} onChange={(e) => setNext(e.target.value)} required />
        </Field>
        <Button type="submit" busy={change.isPending}>
          Cambiar contraseña
        </Button>
      </form>
      <div className="mt-3">
        <ErrorList messages={change.error instanceof ApiError ? change.error.messages : null} />
        {done && <p className="text-sm text-ok">Contraseña cambiada.</p>}
      </div>
    </Panel>
  )
}

function NoticesPanel() {
  const [permission, setPermission] = useState(desktopPermission())
  const text = {
    granted: 'Permitidos. Las alertas de prioridad media o mayor aparecerán como aviso de Windows.',
    denied: 'Bloqueados en este navegador. Para activarlos, permite las notificaciones de este sitio en la configuración del navegador.',
    default: 'Aún no se han permitido.',
    unsupported: 'Este navegador no admite avisos de escritorio.',
  }[permission]

  return (
    <Panel title="Avisos en este navegador">
      <p className="text-sm text-muted">{text}</p>
      <div className="mt-4 flex flex-wrap gap-2">
        {permission === 'default' && (
          <Button variant="primary" onClick={async () => setPermission(await requestDesktopPermission())}>
            Permitir avisos de escritorio
          </Button>
        )}
        <Button onClick={() => playAlertSound('High')}>Probar sonido de prioridad alta</Button>
        <Button onClick={() => playAlertSound('Critical')}>Probar sonido de prioridad crítica</Button>
      </div>
      <p className="mt-4 text-[13px] text-faint">Los avisos solo llegan mientras el monitor esté abierto en alguna pestaña.</p>
    </Panel>
  )
}

function UsersPanel() {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const { data } = useQuery({ queryKey: ['users'], queryFn: api.users })
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [role, setRole] = useState<'Viewer' | 'Admin'>('Viewer')

  const create = useMutation({
    mutationFn: () => api.createUser(username, password, role),
    onSuccess: async () => {
      setUsername('')
      setPassword('')
      await queryClient.invalidateQueries({ queryKey: ['users'] })
    },
  })
  const remove = useMutation({
    mutationFn: (id: number) => api.deleteUser(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['users'] }),
  })

  return (
    <Panel title="Usuarios">
      <ul className="divide-y divide-line-soft">
        {data?.map((u) => (
          <li key={u.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
            <div>
              <span className="font-medium">{u.username}</span>
              <span className="ml-2 text-[13px] text-muted">{u.role === 'Admin' ? 'Administrador' : 'Visor'}</span>
              <span className="block text-[13px] text-faint">
                {u.isLocked ? 'Bloqueado por intentos fallidos' : u.lastLoginAt ? `Último acceso ${fmtWhen(u.lastLoginAt)}` : 'Nunca ha entrado'}
              </span>
            </div>
            {u.id !== user?.id && (
              <Button size="sm" variant="ghost" className="hover:text-down" busy={remove.isPending && remove.variables === u.id} onClick={() => remove.mutate(u.id)}>
                Borrar usuario
              </Button>
            )}
          </li>
        ))}
      </ul>

      <form
        className="mt-5 grid gap-4 border-t border-line-soft pt-5 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault()
          create.mutate()
        }}
      >
        <Field label="Correo o usuario nuevo">
          <Input value={username} onChange={(e) => setUsername(e.target.value)} required autoComplete="off" inputMode="email" placeholder="nombre@gmail.com" />
        </Field>
        <Field label="Contraseña" hint="Al menos 10 caracteres, con letras y números.">
          <PasswordInput value={password} onChange={(e) => setPassword(e.target.value)} required autoComplete="new-password" />
        </Field>
        <Field label="Rol">
          <Segmented
            label="Rol"
            value={role}
            onChange={setRole}
            options={[
              { value: 'Viewer', label: 'Visor' },
              { value: 'Admin', label: 'Administrador' },
            ]}
          />
        </Field>
        <div className="flex items-end justify-end">
          <Button type="submit" variant="primary" busy={create.isPending}>
            Crear usuario
          </Button>
        </div>
      </form>
      <div className="mt-3">
        <ErrorList messages={[create.error, remove.error].map((e) => (e instanceof ApiError ? e.messages : [])).flat()} />
      </div>
    </Panel>
  )
}

function MonitorPanel() {
  const { data } = useQuery({ queryKey: ['monitor'], queryFn: api.monitorStatus })
  if (!data) return null
  const p = data.policy
  const rows = [
    ['Reintentos al detectar una falla', `cada ${p.retryIntervalSeconds} s`],
    ['Fallos seguidos para confirmar una caída', `${p.failuresToConfirmDown} (el primero y ${p.failuresToConfirmDown - 1} reintentos)`],
    ['Respuestas seguidas para confirmar la recuperación', `${p.successesToConfirmUp}`],
    ['Se considera lento desde', fmtMs(p.slowThresholdMs)],
    [
      'Red de este equipo',
      data.networkAvailable === false
        ? 'No responde'
        : data.localProblem
          ? `Con problemas (${data.localProblem.failing} de ${data.localProblem.checked} recursos fallan a la vez)`
          : 'Disponible',
    ],
    ['No se marcan caídas si fallan a la vez', '4 o más recursos sanos (y al menos el 20 %) en 2 minutos'],
  ]
  return (
    <Panel title="Cómo trabaja el monitor">
      <ScheduleEditor status={data} />
      <h3 className="mt-6 mb-1 text-[13.5px] font-semibold">Confirmación de caídas</h3>
      <dl className="divide-y divide-line-soft">
        {rows.map(([k, v]) => (
          <div key={k} className="flex flex-wrap justify-between gap-2 py-2.5 text-sm">
            <dt className="text-muted">{k}</dt>
            <dd className="font-medium type-data">{v}</dd>
          </div>
        ))}
      </dl>
      <p className="mt-4 text-[13px] leading-relaxed text-faint">
        Los valores de confirmación y la lista de servicios en la nube autorizados se cambian en el archivo de configuración del monitor en este equipo; quedan fijos a propósito para evitar falsas alarmas. Hoy no hay ningún servicio en la nube autorizado: los recursos de Azure quedan en pausa con permiso pendiente.
      </p>
    </Panel>
  )
}
