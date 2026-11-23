import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router'
import { ApiError } from '../api/client'
import { CognitoAuthError, PASSWORD_RULE } from '../auth/cognito'
import { useSession } from '../auth/session'

/**
 * Đăng nhập web quản trị. Staging: email và mật khẩu Cognito (cùng tài khoản với web Lovespot); Staff mới đặt mật khẩu mới ở lần
 * đầu (BR-ADM-13). Máy local (Auth:Mode = Dev): đăng nhập thử bằng sub của dev_seed (dev-admin, dev-staff).
 * Chỉ Staff, Admin vào được; vai khác báo không có quyền.
 */
export function LoginPage() {
  const session = useSession()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [needNewPassword, setNeedNewPassword] = useState(false)
  const [sub, setSub] = useState('dev-admin')
  const [devEmail, setDevEmail] = useState('admin@lovespot.local')
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  if (session.me) {
    return <Navigate to="/" replace />
  }

  async function run(work: () => Promise<unknown>) {
    setSubmitError(null)
    setBusy(true)
    try {
      await work()
    } catch (e) {
      // Lỗi quyền (403) đã có trong session.error.
      if (!(e instanceof ApiError)) {
        setSubmitError(e instanceof CognitoAuthError ? e.message : 'Không kết nối được máy chủ.')
      }
    } finally {
      setBusy(false)
    }
  }

  function onCognito(event: FormEvent) {
    event.preventDefault()
    void run(async () => {
      const step = needNewPassword
        ? await session.completeNewPassword(newPassword)
        : await session.signIn(email.trim().toLowerCase(), password)
      setNeedNewPassword(step === 'newPassword')
    })
  }

  function onDev(event: FormEvent) {
    event.preventDefault()
    void run(() => session.devSignIn(sub.trim(), devEmail.trim()))
  }

  const error = submitError ?? session.error

  return (
    <div className="login">
      {session.mode === 'cognito' ? (
        <form onSubmit={onCognito} className="card" aria-label="Đăng nhập">
          <h1>Lovespot – Quản trị</h1>
          <p className="muted">Dành cho Staff và Admin. Đăng nhập bằng tài khoản Lovespot.</p>
          {!needNewPassword ? (
            <>
              <label>
                Email
                <input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
              </label>
              <label>
                Mật khẩu
                <input
                  type="password"
                  autoComplete="current-password"
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                />
              </label>
            </>
          ) : (
            <label>
              Mật khẩu mới (lần đăng nhập đầu)
              <input
                type="password"
                autoComplete="new-password"
                required
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
              />
              <span className="muted small">{PASSWORD_RULE}</span>
            </label>
          )}
          <button type="submit" disabled={busy}>
            {needNewPassword ? 'Đặt mật khẩu và đăng nhập' : 'Đăng nhập'}
          </button>
          {error && <p className="error" role="alert">{error}</p>}
        </form>
      ) : session.mode === 'dev' ? (
        <form onSubmit={onDev} className="card" aria-label="Đăng nhập thử">
          <h1>Lovespot – Quản trị</h1>
          <p className="muted">Đăng nhập thử (chỉ máy local, backend ở chế độ Dev).</p>
          <label>
            Sub
            <input value={sub} onChange={(e) => setSub(e.target.value)} />
          </label>
          <label>
            Email
            <input value={devEmail} onChange={(e) => setDevEmail(e.target.value)} />
          </label>
          <button type="submit" disabled={busy}>
            Đăng nhập thử
          </button>
          {error && <p className="error" role="alert">{error}</p>}
        </form>
      ) : (
        <div className="card">
          <h1>Lovespot – Quản trị</h1>
          {session.loading ? (
            <p className="muted">Đang tải…</p>
          ) : (
            <p className="error" role="alert">{session.error ?? 'Môi trường này chưa hỗ trợ đăng nhập web quản trị.'}</p>
          )}
        </div>
      )}
    </div>
  )
}
