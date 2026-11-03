import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router'
import { ApiError } from '../api/client'
import { useSession, type AdminRole } from '../auth/session'

// Đăng nhập thử cho giai đoạn dựng khung. Thay bằng email và mật khẩu khi UC-ACC-02 xong.
export function LoginPage() {
  const { me, devSignIn, error } = useSession()
  const [userId, setUserId] = useState('00000000-0000-0000-0000-000000000001')
  const [role, setRole] = useState<AdminRole>('admin')
  const [submitError, setSubmitError] = useState<string | null>(null)

  if (me) {
    return <Navigate to="/" replace />
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setSubmitError(null)
    try {
      await devSignIn(userId, role)
    } catch (e) {
      setSubmitError(e instanceof ApiError ? `${e.code}: ${e.message}` : 'Không kết nối được backend.')
    }
  }

  return (
    <div className="login">
      <form onSubmit={onSubmit} className="card">
        <h1>Lovespot – Quản trị</h1>
        <p className="muted">Đăng nhập thử (chỉ chạy khi backend ở môi trường Development).</p>
        <label>
          User ID
          <input value={userId} onChange={(e) => setUserId(e.target.value)} />
        </label>
        <label>
          Vai trò
          <select value={role} onChange={(e) => setRole(e.target.value as AdminRole)}>
            <option value="admin">Admin</option>
            <option value="staff">Staff</option>
          </select>
        </label>
        <button type="submit">Đăng nhập</button>
        {(submitError || error) && <p className="error">{submitError ?? error?.message}</p>}
      </form>
    </div>
  )
}
