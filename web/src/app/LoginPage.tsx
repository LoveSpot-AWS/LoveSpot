import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router'
import { ApiError } from '../api/client'
import { useSession, type UserRole } from '../auth/session'

// Đăng nhập thử cho giai đoạn dựng khung. Thay bằng email, Google, Facebook khi UC-ACC-02 xong.
export function LoginPage() {
  const { role: current, devSignIn } = useSession()
  const [userId, setUserId] = useState('00000000-0000-0000-0000-000000000002')
  const [role, setRole] = useState<UserRole>('member')
  const [error, setError] = useState<string | null>(null)

  if (current) {
    return <Navigate to="/" replace />
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await devSignIn(userId, role)
    } catch (e) {
      setError(e instanceof ApiError ? `${e.code}: ${e.message}` : 'Không kết nối được backend.')
    }
  }

  return (
    <form onSubmit={onSubmit} className="card narrow">
      <h1>Đăng nhập</h1>
      <p className="muted">Đăng nhập thử (chỉ chạy khi backend ở môi trường Development).</p>
      <label>
        User ID
        <input value={userId} onChange={(e) => setUserId(e.target.value)} />
      </label>
      <label>
        Vai trò
        <select value={role} onChange={(e) => setRole(e.target.value as UserRole)}>
          <option value="member">Member</option>
          <option value="shop">Shop</option>
        </select>
      </label>
      <button type="submit" className="primary">
        Đăng nhập
      </button>
      {error && <p className="error">{error}</p>}
    </form>
  )
}
