// Modelos que envía la API (mismos nombres que los DTOs del backend, en camelCase).

export type Status = 'Pending' | 'Up' | 'Slow' | 'Suspect' | 'Down' | 'Recovering' | 'Paused'
export type Kind = 'Server' | 'Website' | 'Database'
export type Priority = 'Low' | 'Medium' | 'High' | 'Critical'
export type DiagnosisLevel = 'Ok' | 'Info' | 'Warning' | 'Problem' | 'Unknown'
export type Role = 'Admin' | 'Viewer'

export interface Probe {
  kind: 'Icmp' | 'Tcp' | 'Http'
  port: number | null
  url: string | null
  expectedStatusCode: number | null
  expectedContent: string | null
  isCritical: boolean
  timeoutSeconds: number
  label: string
}

export interface ProbeOutcome {
  kind: string
  label: string
  success: boolean
  failure: string
  detail: string | null
  latencyMs: number | null
  httpStatusCode: number | null
}

export interface Diagnosis {
  level: DiagnosisLevel
  headline: string
  happened: string[]
  notHappened: string[]
  likelyCause: string | null
}

export interface ResourceStatus {
  id: number
  name: string
  host: string
  kind: Kind
  group: string | null
  isActive: boolean
  status: Status
  statusSince: string
  lastCheckedAt: string | null
  lastLatencyMs: number | null
  lastSummary: string | null
  probes: Probe[]
  parentId: number | null
  parentName: string | null
  priority: Priority
  bellEnabled: boolean
  mutedUntil: string | null
  onCallNote: string | null
  lastProbes: ProbeOutcome[]
  dependsOnId: number | null
  dependsOnName: string | null
  pendingPermission: boolean
  diagnosis: Diagnosis | null
}

export interface Dashboard {
  generatedAt: string
  total: number
  up: number
  slow: number
  down: number
  confirming: number
  pending: number
  paused: number
  availability24h: number | null
  openIncidents: number
  activeAlerts: number
  unacknowledgedAlerts: number
  resources: ResourceStatus[]
}

export interface Check {
  checkedAt: string
  outcome: string
  latencyMs: number | null
  summary: string
}

export interface LatencyPoint {
  at: string
  avgMs: number | null
  maxMs: number | null
  checks: number
  failures: number
}

export interface Incident {
  id: number
  /** null si el recurso se borró del inventario (la caída se conserva). */
  resourceId: number | null
  resourceName: string
  resourceHost: string | null
  startedAt: string
  endedAt: string | null
  durationSeconds: number
  cause: string
  isOpen: boolean
  /** Qué respondió al volver. */
  recoverySummary: string | null
  resourceDeleted: boolean
}

/** Falló y se recuperó sola antes de confirmarse como caída (últimos 7 días). */
export interface BriefFailure {
  resourceId: number
  resourceName: string
  resourceHost: string
  startedAt: string
  recoveredAt: string
  durationSeconds: number
  failures: number
  cause: string
  recoverySummary: string
}

export interface Alert {
  id: number
  resourceId: number
  resourceName: string
  incidentId: number
  priority: Priority
  color: 'Green' | 'Yellow' | 'Orange' | 'Red' | 'DarkRed'
  title: string
  message: string
  createdAt: string
  acknowledgedAt: string | null
  acknowledgedBy: string | null
  resolvedAt: string | null
  desktopNotification: boolean
  sound: boolean
  repeatUntilAcknowledged: boolean
}

export interface ResourceDetail {
  resource: ResourceStatus
  availability: { last24h: number | null; last7d: number | null; last30d: number | null }
  recentChecks: Check[]
  incidents: Incident[]
  alerts: Alert[]
  children: ResourceStatus[]
}

export interface Timeline {
  resourceId: number
  from: string
  to: string
  observedFrom: string | null
  down: { start: string; end: string | null }[]
}

export interface User {
  id: number
  username: string
  role: Role
  createdAt?: string
  lastLoginAt?: string | null
  isLocked?: boolean
}

export interface AuthStatus {
  setupRequired: boolean
  authenticated: boolean
  user: { id: number; username: string; role: Role } | null
}

export interface CheckSchedule {
  critical: number
  high: number
  medium: number
  low: number
  optionsSeconds: number[]
  minSeconds: number
  maxSeconds: number
}

export interface MonitorStatus {
  networkAvailable: boolean | null
  /** Fallan muchos recursos a la vez: parece la red de este equipo y no se declaran caídas. */
  localProblem: { failing: number; checked: number } | null
  lastCheckStartedAt: string | null
  activeResources: number
  /** Cada cuánto se revisa un recurso según su prioridad (segundos). */
  schedule: CheckSchedule
  policy: {
    checkIntervalSeconds: number
    retryIntervalSeconds: number
    failuresToConfirmDown: number
    successesToConfirmUp: number
    slowThresholdMs: number
  }
}

export interface ImportItem {
  key: string
  kind: Kind
  name: string
  host: string
  parentName: string | null
  probes: string[]
  action: 'New' | 'Duplicate' | 'Skip'
  note: string | null
}

export interface ImportPreview {
  items: ImportItem[]
  toCreate: number
  duplicates: number
  skipped: number
}

export interface ComparisonRow {
  name: string
  kind: string
  monitoreoSis: string
  monitoreoSisDetail: string | null
  cosmos: string
  cosmosDiagnosis: string | null
  agree: boolean
  verdict: string | null
}

export interface ComparisonReport {
  generatedAt: string
  total: number
  agree: number
  disagree: number
  rows: ComparisonRow[]
}

// ---- Formularios ----

export interface ProbeInput {
  kind: 'Icmp' | 'Tcp' | 'Http'
  port?: number | null
  url?: string | null
  expectedStatusCode?: number | null
  isCritical?: boolean | null
  timeoutSeconds?: number | null
  expectedContent?: string | null
}

export interface AlertingInput {
  priority: Priority
  bellEnabled: boolean
  mutedUntil?: string | null
  onCallNote?: string | null
}

export interface ResourceInput {
  name: string
  host: string
  kind: Kind
  group: string | null
  isActive: boolean
  probes: ProbeInput[]
  parentId: number | null
  dependsOnId: number | null
  alerting: AlertingInput
}

/** Red de la empresa vista desde este equipo (DNS, internet, certificados, publicación en internet). */
export interface NetworkHealth {
  checkedAt: string | null
  localNetwork: boolean
  dns: {
    state: 'Ok' | 'Partial' | 'Down' | 'Unknown'
    testName: string | null
    servers: { server: string; ok: boolean; latencyMs: number | null }[]
    detail: string
    since: string | null
  }
  internet: { state: 'Ok' | 'Down' | 'Unknown' | 'Disabled'; detail: string; since: string | null }
  sitesCheckedAt: string | null
  publication: { resourceId: number; name: string; host: string; state: 'Public' | 'InternalOnly' | 'PrivateIp' | 'Unknown'; publicAddress: string | null }[]
  certificates: {
    resourceId: number
    name: string
    url: string
    state: 'Ok' | 'Expiring' | 'Critical' | 'Expired' | 'NameMismatch' | 'Error'
    notAfter: string | null
    daysLeft: number | null
    subject: string | null
    error: string | null
  }[]
}
