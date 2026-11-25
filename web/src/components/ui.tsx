import * as Dialog from '@radix-ui/react-dialog'
import { clsx } from 'clsx'
import { Eye, EyeOff, Loader2, X } from 'lucide-react'
import { useState } from 'react'
import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, SelectHTMLAttributes, TextareaHTMLAttributes } from 'react'
import { nodeColor, statusInfo, statusLabel } from '../lib/status'
import type { ResourceStatus } from '../lib/types'

export const cx = clsx

// ---------------------------------------------------------------- Botones (mismas medidas que el Sistema de Tickets)

type Variant = 'primary' | 'secondary' | 'ghost' | 'danger'

export function Button({
  variant = 'secondary',
  size = 'md',
  busy,
  className,
  children,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant; size?: 'sm' | 'md'; busy?: boolean }) {
  return (
    <button
      {...props}
      disabled={props.disabled || busy}
      className={cx(
        'inline-flex items-center justify-center gap-1.5 rounded-[5px] font-medium whitespace-nowrap transition-colors disabled:opacity-55',
        size === 'sm' ? 'h-[26px] px-2.5 text-[12px]' : 'h-8 px-3 text-[13px]',
        variant === 'primary' && 'border border-accent bg-accent font-semibold text-accent-ink hover:bg-accent-hover',
        variant === 'secondary' && 'border border-line bg-raised text-text hover:bg-sunken',
        variant === 'ghost' && 'text-muted hover:bg-hover hover:text-text',
        variant === 'danger' && 'border border-down/40 text-down hover:bg-down-soft',
        className,
      )}
    >
      {busy && <Loader2 className="size-3.5 animate-spin" aria-hidden />}
      {children}
    </button>
  )
}

export function IconButton({ label, className, children, ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { label: string }) {
  return (
    <button
      {...props}
      aria-label={label}
      title={label}
      className={cx('inline-grid size-8 place-items-center rounded-md text-muted transition-colors hover:bg-hover hover:text-text', className)}
    >
      {children}
    </button>
  )
}

// ---------------------------------------------------------------- Estado

export function StatusDot({ color, pulse, size = 8 }: { color: string; pulse?: boolean; size?: number }) {
  return (
    <span className="relative inline-flex shrink-0" style={{ width: size, height: size }} aria-hidden>
      {pulse && <span className="absolute inset-0 animate-ping rounded-full opacity-60 motion-reduce:hidden" style={{ background: color }} />}
      <span className="relative inline-block rounded-full" style={{ width: size, height: size, background: color }} />
    </span>
  )
}

/** Fondo suave para cada color de estado (igual que las "tone-*" de Tickets). */
export function softOf(color: string): string {
  const map: Record<string, string> = {
    'var(--ok)': 'var(--ok-soft)',
    'var(--warn)': 'var(--warn-soft)',
    'var(--down)': 'var(--down-soft)',
    'var(--confirm)': 'var(--confirm-soft)',
    'var(--paused)': 'var(--paused-soft)',
  }
  return map[color] ?? `color-mix(in oklab, ${color} 12%, transparent)`
}

/** Etiqueta de estado: esquinas de 4 px, punto de color y fondo suave. */
export function Badge({ color, children }: { color: string; children: ReactNode }) {
  return (
    <span className="inline-flex shrink-0 items-center gap-[5px] rounded-[4px] px-[7px] text-[11.5px] leading-[19px] font-semibold whitespace-nowrap" style={{ color, background: softOf(color) }}>
      <span className="size-1.5 rounded-full" style={{ background: color }} aria-hidden />
      {children}
    </span>
  )
}

export function StatusChip({ resource }: { resource: ResourceStatus }) {
  return <Badge color={nodeColor(resource)}>{statusLabel(resource)}</Badge>
}

export function PlainStatus({ status }: { status: keyof typeof statusInfo }) {
  const info = statusInfo[status]
  return <Badge color={info.color}>{info.label}</Badge>
}

// ---------------------------------------------------------------- Contenedores

export function Panel({ title, action, children, className, bodyClassName }: {
  title?: ReactNode
  action?: ReactNode
  children: ReactNode
  className?: string
  bodyClassName?: string
}) {
  return (
    <section className={cx('rounded-lg border border-line bg-raised shadow-card', className)}>
      {(title || action) && (
        <header className="flex items-center justify-between gap-3 border-b border-line px-4 py-2.5">
          {typeof title === 'string' ? <h2 className="text-[13px] font-semibold">{title}</h2> : title}
          {action}
        </header>
      )}
      <div className={cx('px-4 py-3.5', bodyClassName)}>{children}</div>
    </section>
  )
}

export function PageTitle({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="mb-4 flex flex-wrap items-end justify-between gap-4">
      <div className="max-w-[72ch]">
        <h1 className="text-[19px] leading-tight font-bold">{title}</h1>
        {description && <p className="mt-0.5 text-[13px] text-muted">{description}</p>}
      </div>
      {action}
    </div>
  )
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="rounded-lg border border-dashed border-line px-6 py-8 text-center text-faint">
      <p className="font-semibold text-text">{title}</p>
      {children && <div className="mx-auto mt-1.5 max-w-[52ch] text-[12.5px]">{children}</div>}
    </div>
  )
}

export function ErrorList({ messages }: { messages: string[] | null | undefined }) {
  if (!messages?.length) return null
  return (
    <div role="alert" className="rounded-md bg-down-soft px-3 py-2.5 text-[12.5px] text-down">
      {messages.length === 1 ? messages[0] : (
        <ul className="list-disc space-y-1 pl-4">
          {messages.map((m) => <li key={m}>{m}</li>)}
        </ul>
      )}
    </div>
  )
}

export function Loading({ label = 'Cargando…' }: { label?: string }) {
  return (
    <div className="flex flex-col items-center gap-2.5 py-8 text-faint" role="status">
      <Loader2 className="size-5 animate-spin text-accent" aria-hidden />
      {label}
    </div>
  )
}

// ---------------------------------------------------------------- Formularios

/** Campo con etiqueta. La ayuda va FUERA de la etiqueta para que no forme parte del nombre accesible del control. */
export function Field({ label, hint, children, className }: { label: string; hint?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <div className={cx('block min-w-0', className)}>
      <label className="block">
        <span className="mb-1 block text-[12px] font-semibold">{label}</span>
        {children}
      </label>
      {hint && <p className="mt-1 text-[11.5px] leading-snug text-faint">{hint}</p>}
    </div>
  )
}

const control =
  'w-full rounded-[5px] border border-line bg-raised px-2.5 text-[13px] text-text placeholder:text-faint outline-none transition-[border-color,box-shadow] focus:border-accent focus:shadow-[0_0_0_1px_var(--accent)]'

export const Input = ({ className, ...props }: InputHTMLAttributes<HTMLInputElement>) => (
  <input {...props} className={cx(control, 'h-8', className)} />
)

/** Campo de contraseña con un ojito para mostrarla u ocultarla. */
export function PasswordInput({ className, ...props }: Omit<InputHTMLAttributes<HTMLInputElement>, 'type'>) {
  const [show, setShow] = useState(false)
  return (
    <span className="relative block">
      <input {...props} type={show ? 'text' : 'password'} className={cx(control, 'h-8 pr-9', className)} />
      <button
        type="button"
        onClick={() => setShow((s) => !s)}
        className="absolute top-1/2 right-1 grid size-7 -translate-y-1/2 place-items-center rounded-md text-muted hover:bg-hover hover:text-text"
        aria-label={show ? 'Ocultar contraseña' : 'Mostrar contraseña'}
        title={show ? 'Ocultar contraseña' : 'Mostrar contraseña'}
      >
        {show ? <EyeOff className="size-4" aria-hidden /> : <Eye className="size-4" aria-hidden />}
      </button>
    </span>
  )
}

export const Select = ({ className, children, ...props }: SelectHTMLAttributes<HTMLSelectElement>) => (
  <select {...props} className={cx(control, 'h-8 pr-7', className)}>{children}</select>
)

export const TextArea = ({ className, ...props }: TextareaHTMLAttributes<HTMLTextAreaElement>) => (
  <textarea {...props} className={cx(control, 'min-h-[84px] py-1.5 leading-relaxed', className)} />
)

/** Selector de opciones en una sola fila (como el "Lista / Tablero" de Tickets). */
export function Segmented<T extends string>({ value, options, onChange, label }: {
  value: T
  options: { value: T; label: string; color?: string }[]
  onChange: (value: T) => void
  label: string
}) {
  return (
    <div role="radiogroup" aria-label={label} className="inline-flex flex-wrap gap-0.5 rounded-md border border-line bg-raised p-0.5">
      {options.map((o) => {
        const active = o.value === value
        return (
          <button
            key={o.value}
            type="button"
            role="radio"
            aria-checked={active}
            onClick={() => onChange(o.value)}
            className={cx(
              'inline-flex h-[26px] items-center gap-1.5 rounded-[4px] px-2.5 text-[12.5px] font-medium transition-colors',
              active ? 'bg-accent-soft text-accent' : 'text-muted hover:text-text',
            )}
          >
            {o.color && <StatusDot color={o.color} size={7} />}
            {o.label}
          </button>
        )
      })}
    </div>
  )
}

export function Switch({ checked, onChange, label }: { checked: boolean; onChange: (v: boolean) => void; label: string }) {
  return (
    <button type="button" role="switch" aria-checked={checked} onClick={() => onChange(!checked)} className="inline-flex items-center gap-2.5 text-[13px]">
      <span className={cx('relative h-5 w-9 rounded-full border transition-colors', checked ? 'border-accent bg-accent' : 'border-line bg-sunken')}>
        <span className={cx('absolute top-0.5 size-[14px] rounded-full transition-[left,background-color]', checked ? 'left-[18px] bg-white' : 'left-0.5 bg-faint')} />
      </span>
      {label}
    </button>
  )
}

// ---------------------------------------------------------------- Ventanas

export function Modal({ open, onOpenChange, title, description, children, side = false, wide = false }: {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description?: ReactNode
  children: ReactNode
  side?: boolean
  wide?: boolean
}) {
  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-[rgba(10,37,64,0.45)]" />
        <Dialog.Content
          {...(description ? {} : { 'aria-describedby': undefined })}
          className={cx(
            'fixed z-50 flex flex-col overflow-hidden border border-line bg-raised shadow-pop focus:outline-none',
            side
              ? 'inset-y-0 right-0 w-full max-w-[600px]'
              : cx('top-[12vh] left-1/2 max-h-[80dvh] w-[calc(100vw-32px)] -translate-x-1/2 rounded-[10px]', wide ? 'max-w-[720px]' : 'max-w-[500px]'),
          )}
        >
          <header className="flex items-start justify-between gap-4 border-b border-line px-[18px] py-3.5">
            <div className="min-w-0">
              <Dialog.Title className="truncate text-[15px] font-bold">{title}</Dialog.Title>
              {description && <Dialog.Description className="mt-1 text-[12px] text-muted">{description}</Dialog.Description>}
            </div>
            <Dialog.Close asChild>
              <IconButton label="Cerrar">
                <X className="size-4" />
              </IconButton>
            </Dialog.Close>
          </header>
          <div className="flex-1 overflow-y-auto px-[18px] py-4">{children}</div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
