import { useMutation } from '@tanstack/react-query'
import { BellRing, Eye, EyeOff, ScanSearch, ShieldCheck } from 'lucide-react'
import { useState } from 'react'
import { Logo } from '../../components/brand'
import { Button, ErrorList, Field, Input } from '../../components/ui'
import { ApiError, api } from '../../lib/api'

const features = [
  { icon: ScanSearch, title: 'Diagnóstico por capas', text: 'Distingue si falla el servidor completo o solo un sitio, y explica la causa probable.' },
  { icon: BellRing, title: 'Alertas por prioridad', text: 'Cada recurso avisa según su importancia: baja, media, alta o crítica.' },
  { icon: ShieldCheck, title: 'Solo lectura', text: 'Ping, conexión TCP y consulta HTTP. No instala nada ni cambia nada en los equipos.' },
]

/** Primera vez: crear el administrador. Después: iniciar sesión. */
export function AuthPage({ setup, onDone }: { setup: boolean; onDone: () => Promise<void> }) {
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [show, setShow] = useState(false)
  const [localError, setLocalError] = useState<string | null>(null)

  const submit = useMutation({
    mutationFn: () => (setup ? api.setup(username, password) : api.login(username, password)),
    onSuccess: onDone,
  })

  const errors = localError ? [localError] : submit.error instanceof ApiError ? submit.error.messages : submit.error ? ['No se pudo iniciar sesión.'] : null

  return (
    <div className="flex min-h-dvh">
      {/* Panel de marca: mismo degradado azul marino que el login del Sistema de Tickets */}
      <section className="hidden w-[600px] shrink-0 flex-col justify-between bg-[linear-gradient(160deg,#0a2540,#0b4f8a)] px-14 py-12 text-white lg:flex">
        <div className="flex items-center gap-3">
          <span className="grid size-9 place-items-center rounded-lg bg-white/15">
            <Logo size={26} />
          </span>
          <div className="leading-tight">
            <p className="text-[15px] font-bold tracking-[0.3px]">EGEHID</p>
            <p className="text-[12px] text-[#b7c6d8]">Monitoreo de infraestructura</p>
          </div>
        </div>

        <div>
          <h2 className="text-[28px] leading-tight font-bold">Monitor de servidores</h2>
          <p className="mt-2 max-w-[44ch] text-[14px] text-[#b7c6d8]">Estado en tiempo real de servidores, sitios web y bases de datos de la red interna.</p>
          <ul className="mt-9 space-y-5">
            {features.map(({ icon: Icon, title, text }) => (
              <li key={title} className="flex gap-3.5">
                <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-white/12 text-white">
                  <Icon className="size-[18px]" strokeWidth={1.9} aria-hidden />
                </span>
                <span>
                  <span className="block text-[13.5px] font-semibold">{title}</span>
                  <span className="mt-0.5 block text-[12.5px] text-[#b7c6d8]">{text}</span>
                </span>
              </li>
            ))}
          </ul>
        </div>

        <p className="text-[12px] text-[#7f93ab]">Uso interno de EGEHID. Funciona solo en este equipo.</p>
      </section>

      <div className="flex flex-1 items-center justify-center bg-bg px-5 py-12 sm:px-10">
        <form
          className="w-full max-w-[400px] rounded-lg border border-line bg-raised p-9 shadow-card"
          onSubmit={(e) => {
            e.preventDefault()
            setLocalError(null)
            if (setup && password !== confirm) {
              setLocalError('Las dos contraseñas no coinciden.')
              return
            }
            submit.mutate()
          }}
        >
          <div className="mb-6 flex items-center gap-2.5 lg:hidden">
            <Logo />
            <span className="text-[16px] font-semibold">Monitor de servidores</span>
          </div>

          <h1 className="text-[19px] font-bold">{setup ? 'Crear cuenta de administrador' : 'Iniciar sesión'}</h1>
          <p className="mt-1.5 text-[13.5px] text-muted">
            {setup ? 'Primera vez en este equipo. Esta cuenta podrá ver y editar todo, y crear otros usuarios.' : 'Ingresa con tu correo o usuario.'}
          </p>

          <div className="mt-7 space-y-5">
            <Field label="Correo o usuario" hint={setup ? 'Por ejemplo, admin@gmail.com. Solo sirve para entrar: el monitor no envía correos.' : undefined}>
              <Input autoFocus autoComplete="username" inputMode="email" value={username} onChange={(e) => setUsername(e.target.value)} required placeholder="nombre@gmail.com" />
            </Field>

            <Field label="Contraseña" hint={setup ? 'Al menos 10 caracteres, con letras y números, y sin incluir el correo ni el usuario.' : undefined}>
              <div className="relative">
                <Input
                  type={show ? 'text' : 'password'}
                  autoComplete={setup ? 'new-password' : 'current-password'}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                  className="pr-11"
                />
                <button
                  type="button"
                  onClick={() => setShow((s) => !s)}
                  className="absolute top-1/2 right-1.5 grid size-8 -translate-y-1/2 place-items-center rounded-md text-muted hover:text-text"
                  aria-label={show ? 'Ocultar contraseña' : 'Mostrar contraseña'}
                >
                  {show ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                </button>
              </div>
            </Field>

            {setup && (
              <Field label="Repite la contraseña">
                <Input type={show ? 'text' : 'password'} autoComplete="new-password" value={confirm} onChange={(e) => setConfirm(e.target.value)} required />
              </Field>
            )}

            <ErrorList messages={errors} />

            <Button type="submit" variant="primary" busy={submit.isPending} className="w-full">
              {setup ? 'Crear cuenta y entrar' : 'Entrar'}
            </Button>
          </div>

          {!setup && (
            <p className="mt-6 text-[12.5px] leading-relaxed text-faint">
              ¿Olvidaste la contraseña o se bloqueó la cuenta? En este equipo, ejecuta el comando reset-password desde la carpeta del monitor (COSMOS MONITOR).
            </p>
          )}
        </form>
      </div>
    </div>
  )
}
