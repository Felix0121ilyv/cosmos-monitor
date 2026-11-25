import type {
  AlertingInput,
  Alert,
  AuthStatus,
  CheckSchedule,
  BriefFailure,
  ComparisonReport,
  Dashboard,
  ImportPreview,
  Incident,
  LatencyPoint,
  MonitorStatus,
  NetworkHealth,
  ResourceDetail,
  ResourceInput,
  Timeline,
  User,
} from './types'

/** Error con los mensajes que devuelve la API ({ errors: [...] }) listos para mostrar. */
export class ApiError extends Error {
  readonly status: number
  readonly messages: string[]

  constructor(status: number, messages: string[]) {
    super(messages[0] ?? `Error ${status}`)
    this.status = status
    this.messages = messages
  }
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, ['No hay conexión con el Monitor de servidores. Revisa que la API esté encendida en este equipo.'])
  }

  if (response.status === 204 || response.status === 202) return undefined as T

  const text = await response.text()
  const data = text ? safeJson(text) : undefined

  if (!response.ok) {
    const errors = (data as { errors?: string[] } | undefined)?.errors
    const fallback =
      response.status === 401
        ? 'Tu sesión terminó. Vuelve a iniciar sesión.'
        : response.status === 403
          ? 'Tu usuario no tiene permiso para esta acción.'
          : `La API respondió con el error ${response.status}.`
    throw new ApiError(response.status, errors?.length ? errors : [fallback])
  }

  return data as T
}

/** Salud del propio Cosmos (base de datos y ciclo del monitor) para el indicador "En vivo". */
export interface SystemHealth {
  database: boolean
  monitor: boolean
}

/**
 * Se pide SIN cookie a propósito: con sesión, la API valida al usuario contra la base, y si la base
 * está caída esa validación falla. Sin cookie la respuesta llega igual y dice qué está fallando.
 */
async function systemHealth(): Promise<SystemHealth> {
  const response = await fetch('/api/system/health', { credentials: 'omit', cache: 'no-store' })
  if (!response.ok) throw new ApiError(response.status, [`La API respondió con el error ${response.status}.`])
  return (await response.json()) as SystemHealth
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text)
  } catch {
    return undefined
  }
}

export interface SisCredentials {
  apiBaseUrl: string
  username: string
  password: string
  excludeKeys?: string[]
}

/** Filtro de búsqueda del historial y las alertas (fechas en ISO; "to" no incluido). */
export interface HistoryQuery {
  from?: string
  to?: string
  resourceId?: number
  minMinutes?: number
}

function historyParams(f?: HistoryQuery): string {
  if (!f) return ''
  const p = new URLSearchParams()
  if (f.from) p.set('from', f.from)
  if (f.to) p.set('to', f.to)
  if (f.resourceId) p.set('resourceId', String(f.resourceId))
  if (f.minMinutes) p.set('minMinutes', String(f.minMinutes))
  const s = p.toString()
  return s ? `&${s}` : ''
}

export const api = {
  // Sesión
  authStatus: () => request<AuthStatus>('GET', '/api/auth/status'),
  setup: (username: string, password: string) => request<User>('POST', '/api/auth/setup', { username, password }),
  login: (username: string, password: string) => request<User>('POST', '/api/auth/login', { username, password }),
  logout: () => request<void>('POST', '/api/auth/logout'),
  changePassword: (currentPassword: string, newPassword: string) =>
    request<void>('POST', '/api/account/change-password', { currentPassword, newPassword }),

  // Monitoreo
  dashboard: () => request<Dashboard>('GET', '/api/dashboard'),
  resource: (id: number) => request<ResourceDetail>('GET', `/api/resources/${id}`),
  latency: (id: number, range: string) => request<LatencyPoint[]>('GET', `/api/resources/${id}/latency?range=${range}`),
  timeline: (range: string, resourceId?: number) =>
    request<Timeline[]>('GET', `/api/timeline?range=${range}${resourceId ? `&resourceId=${resourceId}` : ''}`),
  incidents: (openOnly = false, take = 200, filter?: HistoryQuery) =>
    request<Incident[]>('GET', `/api/incidents?openOnly=${openOnly}&take=${take}${historyParams(filter)}`),
  alerts: (activeOnly = false, take = 200, filter?: HistoryQuery) =>
    request<Alert[]>('GET', `/api/alerts?activeOnly=${activeOnly}&take=${take}${historyParams(filter)}`),
  briefFailures: (filter?: HistoryQuery, take = 300) =>
    request<BriefFailure[]>('GET', `/api/brief-failures?take=${take}${historyParams(filter)}`),
  acknowledge: (id: number) => request<Alert>('POST', `/api/alerts/${id}/ack`),
  runNow: () => request<void>('POST', '/api/monitor/run-now'),
  monitorStatus: () => request<MonitorStatus>('GET', '/api/monitor/status'),
  systemHealth,
  networkHealth: () => request<NetworkHealth>('GET', '/api/network/health'),
  updateSchedule: (s: { critical: number; high: number; medium: number; low: number }) => request<CheckSchedule>('PUT', '/api/monitor/schedule', s),

  // Inventario (Administrador)
  createResource: (input: ResourceInput) => request<{ id: number }>('POST', '/api/resources', input),
  updateResource: (id: number, input: ResourceInput) => request<void>('PUT', `/api/resources/${id}`, input),
  updateAlerting: (id: number, input: AlertingInput) => request<void>('PUT', `/api/resources/${id}/alerting`, input),
  deleteResource: (id: number) => request<void>('DELETE', `/api/resources/${id}`),

  // MonitoreoSIS (Administrador; las credenciales no se guardan)
  importPreview: (c: SisCredentials) => request<ImportPreview>('POST', '/api/import/monitoreosis/preview', c),
  importCommit: (c: SisCredentials) =>
    request<{ created: number; skipped: number; errors: string[] }>('POST', '/api/import/monitoreosis/commit', c),
  compare: (c: SisCredentials) => request<ComparisonReport>('POST', '/api/import/monitoreosis/compare', c),

  // Usuarios (Administrador)
  users: () => request<User[]>('GET', '/api/users'),
  createUser: (username: string, password: string, role: string) => request<User>('POST', '/api/users', { username, password, role }),
  deleteUser: (id: number) => request<void>('DELETE', `/api/users/${id}`),
}
