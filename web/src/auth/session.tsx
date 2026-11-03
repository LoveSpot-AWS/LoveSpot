import { createContext, useContext, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { api, setAccessToken } from '../api/client'

// Web người dùng dùng chung cho Member và Shop; vai trò quyết định menu (tài liệu kiến trúc, mục 5).
// role = null nghĩa là Guest: chỉ xem địa điểm, bản đồ, bài đăng (BR-ACC-01).
export type UserRole = 'member' | 'shop'

type Session = {
  role: UserRole | null
  devSignIn: (userId: string, role: UserRole) => Promise<void>
  signOut: () => void
}

const SessionContext = createContext<Session | null>(null)

export function SessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [role, setRole] = useState<UserRole | null>(null)

  // Đăng nhập thử bằng /api/dev/token (chỉ có ở backend Development).
  // Thay bằng email, Google, Facebook khi UC-ACC-02 xong.
  async function devSignIn(userId: string, nextRole: UserRole) {
    const { accessToken } = await api<{ accessToken: string }>('/api/dev/token', {
      method: 'POST',
      body: JSON.stringify({ userId, role: nextRole }),
    })
    setAccessToken(accessToken)
    setRole(nextRole)
  }

  function signOut() {
    setAccessToken(null)
    setRole(null)
    queryClient.clear()
  }

  return <SessionContext.Provider value={{ role, devSignIn, signOut }}>{children}</SessionContext.Provider>
}

export function useSession() {
  const session = useContext(SessionContext)
  if (!session) {
    throw new Error('useSession phải nằm trong SessionProvider')
  }
  return session
}
