import { useQuery, useQueryClient } from '@tanstack/react-query'
import { createContext, useContext, type ReactNode } from 'react'
import { api } from '../lib/api'
import type { AuthStatus } from '../lib/types'

interface AuthValue {
  user: AuthStatus['user']
  isAdmin: boolean
  refresh: () => Promise<void>
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthValue>({ user: null, isAdmin: false, refresh: async () => {}, logout: async () => {} })

export const useAuth = () => useContext(AuthContext)

export function useAuthStatus() {
  return useQuery({ queryKey: ['auth'], queryFn: api.authStatus, staleTime: 60_000 })
}

export function AuthProvider({ status, children }: { status: AuthStatus; children: ReactNode }) {
  const queryClient = useQueryClient()
  const refresh = async () => {
    await queryClient.invalidateQueries({ queryKey: ['auth'] })
  }
  const logout = async () => {
    await api.logout()
    queryClient.clear()
    await queryClient.invalidateQueries({ queryKey: ['auth'] })
  }
  return (
    <AuthContext.Provider value={{ user: status.user, isAdmin: status.user?.role === 'Admin', refresh, logout }}>
      {children}
    </AuthContext.Provider>
  )
}
