import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { api, ApiError, setTokenProvider } from '../api/client'
import {
  cognitoCompleteNewPassword,
  cognitoIdToken,
  cognitoSignIn,
  cognitoSignOut,
  configureCognito,
  type SignInStep,
} from './cognito'

export type AdminRole = 'staff' | 'admin'

type Me = { userId: string; role: AdminRole }

/** GET /api/auth/config: "cognito" (staging), "dev" (máy local, POST /api/dev/token), "demo" (không dùng ở web quản trị). */
type AuthConfig = { mode: 'cognito' | 'dev' | 'demo'; region?: string; userPoolId?: string; clientId?: string }

export const FORBIDDEN_MESSAGE = 'Tài khoản này không có quyền vào web quản trị (chỉ dành cho Staff và Admin).'

type Session = {
  mode: AuthConfig['mode'] | null
  me: Me | null
  loading: boolean
  /** Lỗi khi đọc phiên (ví dụ tài khoản không phải Staff, Admin). */
  error: string | null
  signIn: (email: string, password: string) => Promise<SignInStep>
  completeNewPassword: (password: string) => Promise<SignInStep>
  devSignIn: (sub: string, email: string) => Promise<void>
  signOut: () => Promise<void>
}

const SessionContext = createContext<Session | null>(null)

export function SessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [mode, setMode] = useState<AuthConfig['mode'] | null>(null)
  const [me, setMe] = useState<Me | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  /** signOutCognito = false: chỉ bỏ token khỏi web quản trị, giữ phiên Cognito (dùng chung với web người dùng cùng origin). */
  const clear = useCallback(
    async (signOutCognito: boolean) => {
      setTokenProvider(null)
      setMe(null)
      queryClient.clear()
      if (signOutCognito) await cognitoSignOut()
    },
    [queryClient],
  )

  /**
   * Sau khi có token: chỉ Staff, Admin đọc được /api/admin/me; vai khác (403) bị từ chối kèm thông báo. Phiên có sẵn lúc mở
   * trang (ví dụ Member đang đăng nhập web người dùng) thì không đăng xuất Cognito, để không làm mất phiên bên web người dùng.
   */
  const loadMe = useCallback(async (signOutOnFail: boolean) => {
    try {
      setMe(await api<Me>('/api/admin/me'))
      setError(null)
    } catch (e) {
      await clear(signOutOnFail)
      setError(
        e instanceof ApiError && (e.status === 403 || e.status === 401)
          ? FORBIDDEN_MESSAGE
          : 'Không đọc được thông tin tài khoản. Thử lại sau.',
      )
      throw e
    }
  }, [clear])

  useEffect(() => {
    let cancelled = false
    ;(async () => {
      try {
        const config = await api<AuthConfig>('/api/auth/config')
        if (cancelled) return
        setMode(config.mode)
        if (config.mode === 'cognito' && config.region && config.userPoolId && config.clientId) {
          configureCognito({ region: config.region, userPoolId: config.userPoolId, clientId: config.clientId })
          // Còn phiên Cognito (cùng pool với web người dùng): vào thẳng.
          if (await cognitoIdToken()) {
            setTokenProvider(cognitoIdToken)
            await loadMe(false).catch(() => undefined)
          }
        }
      } catch {
        if (!cancelled) setError('Không kết nối được máy chủ.')
      } finally {
        if (!cancelled) setLoading(false)
      }
    })()
    return () => {
      cancelled = true
    }
  }, [loadMe])

  async function afterCognito(step: SignInStep) {
    if (step === 'done') {
      setTokenProvider(cognitoIdToken)
      await loadMe(true)
    }
    return step
  }

  const value: Session = {
    mode,
    me,
    loading,
    error,
    signIn: async (email, password) => afterCognito(await cognitoSignIn(email, password)),
    completeNewPassword: async (password) => afterCognito(await cognitoCompleteNewPassword(password)),
    devSignIn: async (sub, email) => {
      const { accessToken } = await api<{ accessToken: string }>('/api/dev/token', {
        method: 'POST',
        body: JSON.stringify({ sub, email }),
      })
      setTokenProvider(async () => accessToken)
      await loadMe(false)
    },
    signOut: async () => {
      setError(null)
      await clear(true)
    },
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
