import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { useSession } from '../../auth/session'
import { ACCOUNT_STATUS, formatTime } from '../moderation/types'
import { ROLE, UserDetailPanel, type UserDetail } from './UserDetailPanel'

type AdminUser = { id: string; email: string; fullName: string; phone: string | null; role: UserDetail['role']; status: string; createdAt: string }

/**
 * UC-ADM-01 Quản lý tài khoản và Staff (chỉ Admin): tìm theo tên, email, số điện thoại; lọc vai trò, trạng thái; xem chi tiết.
 * Tạo Staff: hệ thống tạo tài khoản đăng nhập và gửi mật khẩu tạm, Staff đổi mật khẩu ở lần đầu (BR-ADM-13).
 */
export function UsersPage() {
  const { me } = useSession()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [role, setRole] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const [email, setEmail] = useState('')
  const [fullName, setFullName] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const users = useQuery({
    queryKey: ['admin-users', q, role, status, page],
    queryFn: () =>
      api<PageResult<AdminUser>>(
        `/api/admin/users?${new URLSearchParams({
          ...(q.trim() ? { q: q.trim() } : {}),
          ...(role ? { role } : {}),
          ...(status ? { status } : {}),
          page: String(page),
          pageSize: '20',
        })}`,
      ),
  })

  const create = useMutation({
    mutationFn: () => api<UserDetail>('/api/admin/staff', { method: 'POST', body: JSON.stringify({ email: email.trim(), fullName: fullName.trim() }) }),
    onSuccess: (u) => {
      setMessage({ ok: true, text: `Đã tạo Staff ${u.fullName}. Mật khẩu tạm được gửi tới ${u.email}; Staff đổi mật khẩu ở lần đăng nhập đầu.` })
      setCreating(false)
      setEmail('')
      setFullName('')
      void queryClient.invalidateQueries({ queryKey: ['admin-users'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  if (selected && me) {
    return <UserDetailPanel userId={selected} myId={me.userId} onBack={() => setSelected(null)} />
  }

  const filter = (set: (v: string) => void) => (value: string) => {
    set(value)
    setPage(1)
  }

  return (
    <section>
      <h1>Tài khoản và Staff</h1>
      <div className="filters">
        <label>
          Tìm
          <input aria-label="Tìm tài khoản" placeholder="Tên, email hoặc số điện thoại" value={q} onChange={(e) => filter(setQ)(e.target.value)} />
        </label>
        <label>
          Vai trò
          <select aria-label="Vai trò" value={role} onChange={(e) => filter(setRole)(e.target.value)}>
            <option value="">Tất cả</option>
            {Object.entries(ROLE).map(([k, v]) => (
              <option key={k} value={k}>
                {v}
              </option>
            ))}
          </select>
        </label>
        <label>
          Trạng thái
          <select aria-label="Trạng thái" value={status} onChange={(e) => filter(setStatus)(e.target.value)}>
            <option value="">Tất cả</option>
            {['active', 'deactivated', 'suspended', 'banned'].map((s) => (
              <option key={s} value={s}>
                {ACCOUNT_STATUS[s]}
              </option>
            ))}
          </select>
        </label>
        <button type="button" className="refresh" onClick={() => setCreating(true)}>
          Tạo Staff
        </button>
      </div>

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {creating && (
        <form
          className="card-inline"
          aria-label="Tạo Staff"
          onSubmit={(e) => {
            e.preventDefault()
            create.mutate()
          }}
        >
          <h2>Tạo Staff</h2>
          <p className="muted small">Hệ thống tạo tài khoản đăng nhập và gửi mật khẩu tạm qua email (BR-ADM-13).</p>
          <div className="inline-form">
            <label className="field">
              Email
              <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} />
            </label>
            <label className="field">
              Họ tên
              <input value={fullName} maxLength={100} onChange={(e) => setFullName(e.target.value)} />
            </label>
          </div>
          <div className="actions">
            <button type="submit" className="primary" disabled={!email.trim() || !fullName.trim() || create.isPending}>
              Tạo và gửi mật khẩu tạm
            </button>
            <button type="button" onClick={() => setCreating(false)}>
              Hủy
            </button>
          </div>
        </form>
      )}

      {users.isPending && <p>Đang tải…</p>}
      {users.isError && <p className="error">{users.error.message}</p>}
      {users.data && (
        <>
          <table aria-label="Danh sách tài khoản">
            <thead>
              <tr>
                <th>Họ tên</th>
                <th>Email</th>
                <th>Vai trò</th>
                <th>Trạng thái</th>
                <th>Tạo lúc</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {users.data.items.map((u) => (
                <tr key={u.id} data-testid="user-row">
                  <td>{u.fullName}</td>
                  <td>{u.email}</td>
                  <td>{ROLE[u.role]}</td>
                  <td>{ACCOUNT_STATUS[u.status] ?? u.status}</td>
                  <td>{formatTime(u.createdAt)}</td>
                  <td>
                    <button type="button" aria-label={`Xem tài khoản ${u.email}`} onClick={() => setSelected(u.id)}>
                      Xem
                    </button>
                  </td>
                </tr>
              ))}
              {users.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có tài khoản nào.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
          <div className="pager">
            <button type="button" disabled={page === 1} onClick={() => setPage(page - 1)}>
              Trang trước
            </button>
            <span>Trang {page}</span>
            <button type="button" disabled={!users.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}
    </section>
  )
}
