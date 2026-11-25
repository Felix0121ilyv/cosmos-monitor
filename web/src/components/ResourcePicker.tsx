import * as Dropdown from '@radix-ui/react-dropdown-menu'
import { Check, ChevronDown, Hash, LayoutList, Network, Search, Server, Tag, X, type LucideIcon } from 'lucide-react'
import { useId, useRef, useState } from 'react'
import { SEARCH_FIELDS, searchResources, type SearchField } from '../lib/search'
import { kindLabel, nodeColor, statusLabel } from '../lib/status'
import type { ResourceStatus } from '../lib/types'
import { KindIcon } from './brand'
import { StatusDot, cx } from './ui'

const FIELD_ICON: Record<SearchField, LucideIcon> = { all: LayoutList, id: Hash, name: Tag, host: Network, server: Server }

/**
 * Buscador de recursos: un selector "Buscar por" (Todo, ID, Nombre, IP, Servidor) unido a la barra de escribir.
 * Al escribir aparece la lista de coincidencias; se elige con clic o Enter.
 *
 * - Con `selected`: muestra el recurso elegido con una ✕ para quitarlo (Historial, Alertas).
 * - Con `onTextChange`: además filtra mientras se escribe (Panel general).
 */
export function ResourcePicker({
  resources, selected = null, onSelect, onTextChange, text, field: fieldProp, onFieldChange, className, label = 'Buscar recurso',
}: {
  resources: ResourceStatus[]
  selected?: ResourceStatus | null
  onSelect: (r: ResourceStatus | null) => void
  onTextChange?: (text: string) => void
  /** Texto controlado desde fuera (por ejemplo, el de la dirección de la página). */
  text?: string
  field?: SearchField
  onFieldChange?: (f: SearchField) => void
  className?: string
  label?: string
}) {
  const [ownText, setOwnText] = useState('')
  const [ownField, setOwnField] = useState<SearchField>('all')
  const q = text ?? ownText
  const field = fieldProp ?? ownField
  const fieldInfo = SEARCH_FIELDS.find((f) => f.value === field)!
  const FieldIcon = FIELD_ICON[field]

  const [open, setOpen] = useState(false)
  const [editing, setEditing] = useState(false)
  const [active, setActive] = useState(0)
  const inputRef = useRef<HTMLInputElement>(null)
  const listId = useId()

  const results = searchResources(resources, q, 8, field)
  const setQ = (v: string) => {
    if (text === undefined) setOwnText(v)
    onTextChange?.(v)
    setActive(0)
    setOpen(true)
  }
  const setField = (f: SearchField) => {
    if (fieldProp === undefined) setOwnField(f)
    onFieldChange?.(f)
    setActive(0)
  }
  const pick = (r: ResourceStatus) => {
    onSelect(r)
    if (!onTextChange) setOwnText('')
    setOpen(false)
    setEditing(false)
    inputRef.current?.blur()
  }

  // Recurso ya elegido (Historial, Alertas): etiqueta con su ID y una ✕.
  if (selected && !editing) {
    return (
      <div className={cx('flex h-8 min-w-0 items-center gap-2 rounded-[5px] border border-accent bg-accent-soft px-2.5 text-[12.5px]', className)}>
        <span className="shrink-0 text-faint type-data">#{selected.id}</span>
        <button
          type="button"
          className="min-w-0 flex-1 truncate text-left font-semibold text-accent"
          title="Cambiar recurso"
          onClick={() => {
            setEditing(true)
            setTimeout(() => inputRef.current?.focus())
          }}
        >
          {selected.name}
        </button>
        <button type="button" onClick={() => onSelect(null)} className="inline-grid size-5 shrink-0 place-items-center rounded-[3px] text-accent hover:bg-accent/15" aria-label={`Quitar ${selected.name}`}>
          <X className="size-3.5" />
        </button>
      </div>
    )
  }

  const showList = open && q.trim().length > 0

  return (
    <div className={cx('relative min-w-0', className)}>
      <div className="flex h-8 items-stretch overflow-hidden rounded-[5px] border border-line bg-raised focus-within:border-accent focus-within:shadow-[0_0_0_1px_var(--accent)]">
        {/* Selector "Buscar por" */}
        <Dropdown.Root modal={false}>
          <Dropdown.Trigger asChild>
            <button
              type="button"
              className="flex shrink-0 items-center gap-1.5 border-r border-line bg-sunken pr-2 pl-2.5 text-[12.5px] font-semibold text-text outline-none hover:bg-hover focus-visible:bg-hover data-[state=open]:bg-hover"
              aria-label={`Buscar por: ${fieldInfo.label}. Cambiar`}
            >
              <FieldIcon className="size-3.5 text-accent" aria-hidden />
              <span className="max-w-[110px] truncate">{fieldInfo.label}</span>
              <ChevronDown className="size-3.5 text-faint" aria-hidden />
            </button>
          </Dropdown.Trigger>
          <Dropdown.Portal>
            <Dropdown.Content
              align="start"
              sideOffset={6}
              // Al cerrar, el cursor pasa a la barra de escribir (no vuelve al selector).
              onCloseAutoFocus={(e) => {
                e.preventDefault()
                inputRef.current?.focus()
              }}
              className="z-50 w-[260px] rounded-lg border border-line bg-raised p-1 shadow-pop">
              <Dropdown.Label className="px-2.5 pt-1.5 pb-1 text-[11.5px] font-semibold text-faint">Buscar por</Dropdown.Label>
              <Dropdown.RadioGroup value={field} onValueChange={(v) => setField(v as SearchField)}>
                {SEARCH_FIELDS.map((f) => {
                  const Icon = FIELD_ICON[f.value]
                  return (
                    <Dropdown.RadioItem
                      key={f.value}
                      value={f.value}
                      className="flex cursor-pointer items-center gap-2.5 rounded-md px-2.5 py-1.5 outline-none data-[highlighted]:bg-hover data-[state=checked]:bg-accent-soft"
                    >
                      <span className="grid size-7 shrink-0 place-items-center rounded-md bg-sunken text-muted">
                        <Icon className="size-3.5" aria-hidden />
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="block text-[12.5px] font-semibold">{f.label}</span>
                        <span className="block truncate text-[11.5px] text-faint">{f.hint}</span>
                      </span>
                      <Dropdown.ItemIndicator>
                        <Check className="size-4 text-accent" aria-hidden />
                      </Dropdown.ItemIndicator>
                    </Dropdown.RadioItem>
                  )
                })}
              </Dropdown.RadioGroup>
            </Dropdown.Content>
          </Dropdown.Portal>
        </Dropdown.Root>

        {/* Barra de escribir */}
        <div className="flex min-w-0 flex-1 items-center gap-1.5 px-2.5 text-faint">
          <Search className="size-[14px] shrink-0" aria-hidden />
          <input
            ref={inputRef}
            value={q}
            inputMode={field === 'id' ? 'numeric' : undefined}
            onChange={(e) => setQ(e.target.value)}
            onFocus={() => setOpen(true)}
            onBlur={() => {
              setOpen(false)
              if (selected) setEditing(false)
            }}
            onKeyDown={(e) => {
              if (e.key === 'ArrowDown') {
                e.preventDefault()
                setActive((i) => Math.min(results.length - 1, i + 1))
              } else if (e.key === 'ArrowUp') {
                e.preventDefault()
                setActive((i) => Math.max(0, i - 1))
              } else if (e.key === 'Enter' && results[active]) {
                e.preventDefault()
                pick(results[active])
              } else if (e.key === 'Escape') {
                setOpen(false)
              }
            }}
            placeholder={fieldInfo.placeholder}
            aria-label={`${label} por ${fieldInfo.label.toLowerCase()}`}
            role="combobox"
            aria-expanded={showList}
            aria-controls={listId}
            aria-autocomplete="list"
            aria-activedescendant={showList && results[active] ? `${listId}-${results[active].id}` : undefined}
            className="min-w-0 flex-1 border-0 bg-transparent text-[12.5px] text-text outline-none placeholder:text-faint"
          />
          {q && (
            <button type="button" onMouseDown={(e) => e.preventDefault()} onClick={() => setQ('')} className="inline-grid size-5 shrink-0 place-items-center rounded-[3px] hover:bg-hover hover:text-text" aria-label="Borrar búsqueda">
              <X className="size-3.5" />
            </button>
          )}
        </div>
      </div>

      {showList && (
        <ul id={listId} role="listbox" className="absolute top-[calc(100%+4px)] left-0 z-40 max-h-[340px] w-full min-w-[340px] overflow-y-auto rounded-lg border border-line bg-raised py-1 shadow-pop">
          {results.length ? (
            results.map((r, i) => (
              <li
                key={r.id}
                id={`${listId}-${r.id}`}
                role="option"
                aria-selected={i === active}
                onMouseDown={(e) => e.preventDefault()}
                onMouseMove={() => setActive(i)}
                onClick={() => pick(r)}
                className={cx('mx-1 flex cursor-pointer items-center gap-2.5 rounded-md px-2 py-1.5', i === active && 'bg-accent-soft')}
              >
                <span className={cx('w-9 shrink-0 text-right text-[11.5px] type-data', field === 'id' ? 'font-semibold text-accent' : 'text-faint')}>#{r.id}</span>
                <KindIcon kind={r.kind} className="size-3.5 shrink-0 text-faint" />
                <span className="min-w-0 flex-1">
                  <span className={cx('block truncate text-[12.5px] font-medium', i === active && 'text-accent')}>{r.name}</span>
                  <span className="block truncate text-[11px] text-faint">
                    {kindLabel[r.kind]}, <span className="type-data">{r.host}</span>
                    {r.parentName ? `, en ${r.parentName}` : ''}
                  </span>
                </span>
                <span className="flex shrink-0 items-center gap-1.5 text-[11.5px] text-muted">
                  <StatusDot color={nodeColor(r)} size={7} />
                  {statusLabel(r)}
                </span>
              </li>
            ))
          ) : (
            <li className="px-3 py-3 text-[12.5px] text-faint">
              Ningún recurso con {fieldInfo.label.toLowerCase()} "{q.trim()}".{field !== 'all' && ' Prueba con "Buscar por: Todo".'}
            </li>
          )}
        </ul>
      )}
    </div>
  )
}
