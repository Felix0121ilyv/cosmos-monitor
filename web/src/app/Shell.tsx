import {
  ChevronRight, Download, History, LayoutDashboard, ListTree, LogOut, Moon, PanelLeftClose, PanelLeftOpen, Settings, Siren, Sun,
} from 'lucide-react'
import { useQuery } from '@tanstack/react-query'
import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Link, NavLink, Outlet, useLocation } from 'react-router'
import { Avatar, Logo } from '../components/brand'
import { IconButton, StatusDot, cx } from '../components/ui'
import { AlertBell } from '../features/alerts/AlertBell'
import { AlertToaster } from '../features/alerts/AlertToaster'
import { api } from '../lib/api'
import { useLive } from '../lib/live'
import { NetworkBadge } from '../features/dashboard/NetworkPanel'
import { useAuth } from './auth'
import { CommandPalette, useCommandPaletteShortcut } from './CommandPalette'

// Ruta de navegación (igual que las "crumbs" de Tickets): sección › página.
const CRUMBS: [RegExp, string, string][] = [
  [/^\/recursos\//, 'Monitoreo', 'Detalle del recurso'],
  [/^\/alertas/, 'Monitoreo', 'Alertas'],
  [/^\/historial/, 'Monitoreo', 'Historial'],
  [/^\/inventario/, 'Administración', 'Inventario'],
  [/^\/importar/, 'Administración', 'Importar y comparar'],
  [/^\/ajustes/, 'Administración', 'Ajustes'],
  [/^\//, 'Monitoreo', 'Panel general'],
]

type NavMode = 'auto' | 'collapsed' | 'expanded'
const NAV_KEY = 'cosmos.nav-mode'
const COMPACT_QUERY = '(max-width: 1279px)'

function readNavMode(): NavMode {
  try {
    const v = localStorage.getItem(NAV_KEY)
    return v === 'collapsed' || v === 'expanded' ? v : 'auto'
  } catch {
    return 'auto'
  }
}

function useTheme() {
  const [theme, setTheme] = useState(() => document.documentElement.dataset.theme ?? 'light')
  useEffect(() => {
    document.documentElement.dataset.theme = theme
    try {
      localStorage.setItem('cosmos.theme', theme)
    } catch {
      // sin almacenamiento: el tema dura solo esta visita
    }
  }, [theme])
  return [theme, () => setTheme((t) => (t === 'dark' ? 'light' : 'dark'))] as const
}

export function Shell() {
  const { user, isAdmin, logout } = useAuth()
  const location = useLocation()
  const [paletteOpen, setPaletteOpen] = useState(false)
  const openPalette = useCallback(() => setPaletteOpen(true), [])
  useCommandPaletteShortcut(openPalette)
  const [navMode, setNavMode] = useState<NavMode>(readNavMode)
  const [compactScreen, setCompactScreen] = useState(() => window.matchMedia(COMPACT_QUERY).matches)

  useEffect(() => {
    const mq = window.matchMedia(COMPACT_QUERY)
    const onChange = () => setCompactScreen(mq.matches)
    mq.addEventListener('change', onChange)
    return () => mq.removeEventListener('change', onChange)
  }, [])

  const collapsed = navMode === 'collapsed' || (navMode === 'auto' && compactScreen)
  const toggleNav = () => {
    const next: NavMode = collapsed ? 'expanded' : 'collapsed'
    setNavMode(next)
    try {
      localStorage.setItem(NAV_KEY, next)
    } catch {
      // solo dura esta sesión
    }
  }

  const [, section, page] = CRUMBS.find(([re]) => re.test(location.pathname)) ?? CRUMBS[CRUMBS.length - 1]

  const item = (to: string, icon: ReactNode, label: string, end = false) => (
    <NavLink
      to={to}
      end={end}
      title={label}
      className={({ isActive }) =>
        cx(
          'flex items-center gap-2 rounded-[5px] px-2 py-[5px] text-[12.5px] font-medium transition-colors',
          collapsed && 'justify-center px-0 py-2',
          isActive ? 'bg-nav-hover font-semibold text-white' : 'text-nav-text hover:bg-nav-hover hover:text-white',
        )
      }
    >
      {icon}
      <span className={cx(collapsed && 'sr-only')}>{label}</span>
    </NavLink>
  )

  return (
    <div className="flex min-h-dvh">
      <a href="#contenido" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-md focus:bg-accent focus:px-3 focus:py-2 focus:text-accent-ink">
        Ir al contenido
      </a>

      {/* Menú lateral azul marino (oculto en celular: ahí se usa la barra inferior) */}
      <aside
        id="menu-lateral"
        className={cx(
          'sticky top-0 hidden h-dvh shrink-0 flex-col gap-3.5 bg-nav px-2 py-3 text-nav-text md:flex',
          collapsed ? 'w-[60px]' : 'w-[216px]',
        )}
      >
        <div className={cx('flex items-center gap-2.5', collapsed ? 'justify-center' : 'px-2')}>
          <Logo />
          {!collapsed && (
            <div className="leading-tight">
              <p className="text-[13px] font-bold tracking-[0.3px] text-white">EGEHID</p>
              <p className="text-[10.5px]">Monitor de servidores</p>
            </div>
          )}
        </div>

        <nav className="flex flex-col gap-px" aria-label="Monitoreo">
          {!collapsed && <p className="px-2 pb-1 text-[10.5px] font-semibold tracking-[0.4px] text-nav-title">Monitoreo</p>}
          {item('/', <LayoutDashboard className="size-[15px]" />, 'Panel general', true)}
          {item('/alertas', <Siren className="size-[15px]" />, 'Alertas')}
          {item('/historial', <History className="size-[15px]" />, 'Historial')}
        </nav>

        <nav className="flex flex-col gap-px" aria-label="Administración">
          {!collapsed && <p className="px-2 pb-1 text-[10.5px] font-semibold tracking-[0.4px] text-nav-title">Administración</p>}
          {item('/inventario', <ListTree className="size-[15px]" />, 'Inventario')}
          {isAdmin && item('/importar', <Download className="size-[15px]" />, 'Importar y comparar')}
          {item('/ajustes', <Settings className="size-[15px]" />, 'Ajustes')}
        </nav>

        <div className={cx('mt-auto flex items-center gap-2 rounded-lg bg-nav-hover', collapsed ? 'flex-col px-1 py-2' : 'px-2 py-1.5')}>
          <Avatar name={user?.username} dark />
          {!collapsed && (
            <div className="min-w-0 flex-1">
              <p className="truncate text-[12px] font-semibold text-white" title={user?.username}>
                {user?.username}
              </p>
              <p className="text-[10.5px]">{user?.role === 'Admin' ? 'Administrador' : 'Visor'}</p>
            </div>
          )}
          <button onClick={() => void logout()} className="grid size-7 place-items-center rounded-md hover:bg-white/10" title="Cerrar sesión" aria-label="Cerrar sesión">
            <LogOut className="size-[14px]" />
          </button>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        {/* Barra superior blanca */}
        <header className="sticky top-0 z-20 flex h-12 items-center justify-between gap-3 border-b border-line bg-raised px-4 md:px-5">
          <div className="flex min-w-0 items-center gap-2 text-[13px] text-faint">
            <button
              type="button"
              onClick={toggleNav}
              className="hidden size-7 place-items-center rounded-md text-muted hover:bg-hover md:grid"
              aria-controls="menu-lateral"
              aria-expanded={!collapsed}
              title={collapsed ? 'Expandir menú' : 'Colapsar menú'}
              aria-label={collapsed ? 'Expandir menú' : 'Colapsar menú'}
            >
              {collapsed ? <PanelLeftOpen className="size-4" /> : <PanelLeftClose className="size-4" />}
            </button>
            <span className="flex items-center gap-2 md:hidden">
              <Logo size={22} />
            </span>
            <span className="hidden sm:inline">{section}</span>
            <ChevronRight className="hidden size-3.5 sm:block" aria-hidden />
            <strong className="truncate font-semibold text-text">{page}</strong>
          </div>

          <div className="flex items-center gap-2 md:gap-3">
            {/* Sin buscador en la barra superior (pedido 20-nov): cada página ya tiene el suyo abajo. Ctrl + K sigue disponible. */}
            <NetworkBadge />
            <LiveBadge />
            <AlertBell />
            <ThemeButton />
            <span className="hidden h-6 w-px bg-line sm:block" aria-hidden />
            <Link to="/ajustes" title="Mi cuenta" className="rounded-full">
              <Avatar name={user?.username} />
            </Link>
          </div>
        </header>

        <CommandPalette open={paletteOpen} onOpenChange={setPaletteOpen} />

        <main id="contenido" className="mx-auto flex w-full max-w-[1480px] flex-1 flex-col gap-3.5 px-4 pt-[18px] pb-24 md:px-6 md:pb-7">
          <Outlet />
        </main>

        {/* Barra inferior en celular (como en Tickets) */}
        <nav className="fixed inset-x-0 bottom-0 z-30 grid grid-cols-4 border-t border-line bg-raised md:hidden" aria-label="Secciones">
          {[
            { to: '/', label: 'Panel', icon: LayoutDashboard, end: true },
            { to: '/alertas', label: 'Alertas', icon: Siren },
            { to: '/inventario', label: 'Inventario', icon: ListTree },
            { to: '/ajustes', label: 'Ajustes', icon: Settings },
          ].map(({ to, label, icon: Icon, end }) => (
            <NavLink key={to} to={to} end={end} className={({ isActive }) => cx('flex flex-col items-center gap-0.5 py-2 text-[11px] font-medium', isActive ? 'text-accent' : 'text-faint')}>
              <Icon className="size-[18px]" aria-hidden />
              {label}
            </NavLink>
          ))}
        </nav>
      </div>

      <AlertToaster />
    </div>
  )
}

/**
 * Indicador "En vivo": verde latiendo si todo funciona; rojo parpadeando si se perdió la conexión,
 * la base de datos de Cosmos no responde o el monitor se detuvo. Revisa la salud cada 10 s.
 */
function LiveBadge() {
  const { state } = useLive()
  const { data: health } = useQuery({
    queryKey: ['system-health'],
    queryFn: api.systemHealth,
    refetchInterval: 10_000,
    retry: false,
    enabled: state === 'live',
  })

  type Info = { color: string; label: string; title: string; alarm?: boolean }
  let info: Info
  if (state === 'offline') {
    info = { color: 'var(--down)', label: 'Sin conexión', title: 'El Monitor de servidores no responde: revisa que esté encendido en este equipo.', alarm: true }
  } else if (state === 'connecting') {
    info = { color: 'var(--warn)', label: 'Conectando', title: 'Se perdió la conexión y se está intentando volver.' }
  } else if (health?.database === false) {
    info = { color: 'var(--down)', label: 'Base de datos sin conexión', title: 'La base de datos del monitor (CosmosMonitorDB) no responde: no se guardan resultados.', alarm: true }
  } else if (health?.monitor === false) {
    info = { color: 'var(--down)', label: 'Monitor detenido', title: 'El ciclo de revisiones del monitor se detuvo o está fallando.', alarm: true }
  } else {
    info = { color: 'var(--ok)', label: 'En vivo', title: 'Conectado: los cambios llegan al instante.' }
  }

  return (
    <span
      className={cx('hidden items-center gap-1.5 text-[12px] md:inline-flex', info.alarm ? 'font-semibold text-down' : 'text-muted')}
      role="status"
      title={info.title}
    >
      <span className={cx('inline-flex', info.alarm && 'live-alarm')}>
        <StatusDot color={info.color} size={7} pulse={state === 'live' && !info.alarm} />
      </span>
      {info.label}
    </span>
  )
}

function ThemeButton() {
  const [theme, toggle] = useTheme()
  return (
    <IconButton label={theme === 'dark' ? 'Usar tema claro' : 'Usar tema oscuro'} onClick={toggle}>
      {theme === 'dark' ? <Sun className="size-4" /> : <Moon className="size-4" />}
    </IconButton>
  )
}
