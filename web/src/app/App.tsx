import { useQueryClient } from '@tanstack/react-query'
import { Navigate, Route, Routes } from 'react-router'
import { ErrorList, Loading } from '../components/ui'
import { AlertsPage } from '../features/alerts/AlertsPage'
import { AuthPage } from '../features/auth/AuthPage'
import { HistoryPage } from '../features/history/HistoryPage'
import { ImportPage } from '../features/import/ImportPage'
import { InventoryPage } from '../features/inventory/InventoryPage'
import { DashboardPage } from '../features/dashboard/DashboardPage'
import { ResourcePage } from '../features/resources/ResourcePage'
import { SettingsPage } from '../features/settings/SettingsPage'
import { ApiError } from '../lib/api'
import { LiveProvider } from '../lib/live'
import { AuthProvider, useAuthStatus } from './auth'
import { Shell } from './Shell'

export function App() {
  const queryClient = useQueryClient()
  const { data: status, error, isLoading } = useAuthStatus()

  if (isLoading) return <div className="grid min-h-dvh place-items-center"><Loading label="Abriendo el monitor…" /></div>
  if (error || !status)
    return (
      <div className="mx-auto max-w-[520px] px-6 py-24">
        <ErrorList messages={error instanceof ApiError ? error.messages : ['No se pudo contactar al Monitor de servidores.']} />
      </div>
    )

  if (status.setupRequired || !status.authenticated) {
    return <AuthPage setup={status.setupRequired} onDone={() => queryClient.invalidateQueries({ queryKey: ['auth'] })} />
  }

  return (
    <AuthProvider status={status}>
      <LiveProvider>
        <Routes>
          <Route element={<Shell />}>
            <Route index element={<DashboardPage />} />
            <Route path="recursos/:id" element={<ResourcePage />} />
            <Route path="alertas" element={<AlertsPage />} />
            <Route path="historial" element={<HistoryPage />} />
            <Route path="inventario" element={<InventoryPage />} />
            <Route path="importar" element={<ImportPage />} />
            <Route path="ajustes" element={<SettingsPage />} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </LiveProvider>
    </AuthProvider>
  )
}
