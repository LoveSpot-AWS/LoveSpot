import { createContext, useContext, useState, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, setAccessToken } from '../api/client'

export type AdminRole = 'staff' | 'admin'

type Me = { userId: string; role: AdminRole }

type Session = {
  me: Me | null
  loading: boolean
  error: Error | null
  devSignIn: (userId: string, role: AdminRole) => Promise<void>
  signOut: () => void
}

const SessionContext = createContext<Session | null>(null)

export function SessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [hasToken, setHasToken] = useState(false)

  // /api/admin/me chỉ trả về khi token có vai trò staff hoặc admin.
  const meQuery = useQuery({
    queryKey: ['admin-me'],
    queryFn: () => api<Me>('/api/admin/me'),
    enabled: hasToken,
    retry: false,
  })

  // Đăng nhập thử bằng /api/dev/token (chỉ có ở môi trường Development).
  // Thay bằng màn hình đăng nhập thật khi UC-ACC-02 xong.
  async function devSignIn(userId: string, role: AdminRole) {
    const { accessToken } = await api<{ accessToken: string }>('/api/dev/token', {
      method: 'POST',
      body: JSON.stringify({ userId, role }),
    })
    setAccessToken(accessToken)
    setHasToken(true)
    await queryClient.invalidateQueries({ queryKey: ['admin-me'] })
  }

  function signOut() {
    setAccessToken(null)
    setHasToken(false)
    queryClient.clear()
  }

  const value: Session = {
    me: hasToken ? meQuery.data ?? null : null,
    loading: hasToken && meQuery.isPending,
    error: hasToken ? meQuery.error : null,
    devSignIn,
    signOut,
  }

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>
}

export function useSession() {
  const session = useContext(SessionContext)
  if (!session) {
    throw new Error('useSession phải nằm trong SessionProvider')
  }
  return session
}
