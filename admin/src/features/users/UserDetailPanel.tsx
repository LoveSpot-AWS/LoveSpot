import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { SanctionHistory } from '../moderation/SanctionHistory'
import { ACCOUNT_STATUS, formatTime, SANCTION, SEVERITY, type SanctionType, type ViolationType } from '../moderation/types'

/** GET /api/admin/users/{id}. */
export type UserDetail = {
  id: string
  cognitoSub: string
  email: string
  fullName: string
  phone: string | null
  birthDate: string | null
  role: 'member' | 'shop' | 'staff' | 'admin'
  status: string
  deactivatedAt: string | null
  createdAt: string
  policyVersion: string | null
  violationCount: number
  subscription: { id: string; packageName: string; startAt: string; endAt: string | null } | null
  couple: { id: string; partnerId: string; startedAt: string | null } | null
  shop: { id: string; businessName: string; status: string; placeId: string } | null
}

export const ROLE: Record<UserDetail['role'], string> = { member: 'Member', shop: 'Shop', staff: 'Staff', admin: 'Admin' }

/**
 * UC-ADM-01 chi tiết tài khoản: thông tin, số lần vi phạm, lịch sử xử phạt. Staff: sửa tên, vô hiệu hoặc mở lại (BR-ADM-13);
 * Admin khác và chính mình thì không thao tác được. Member, Shop: Admin xử phạt trực tiếp, bắt buộc loại lỗi và lý do (BR-MOD-21).
 */
export function UserDetailPanel({ userId, myId, onBack }: { userId: string; myId: string; onBack: () => void }) {
  const queryClient = useQueryClient()
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [name, setName] = useState<string | null>(null)
  const [sanctioning, setSanctioning] = useState(false)
  const [violationId, setViolationId] = useState<number | ''>('')
  const [type, setType] = useState<SanctionType>('warning')
  const [days, setDays] = useState(7)
  const [reason, setReason] = useState('')

  const user = useQuery({ queryKey: ['admin-user', userId], queryFn: () => api<UserDetail>(`/api/admin/users/${userId}`) })
  const violations = useQuery({
    queryKey: ['violation-types'],
    queryFn: () => api<ViolationType[]>('/api/admin/violation-types'),
    enabled: sanctioning,
  })

  const refresh = (text: string) => {
    setMessage({ ok: true, text })
    void queryClient.invalidateQueries({ queryKey: ['admin-user', userId] })
    void queryClient.invalidateQueries({ queryKey: ['admin-users'] })
    void queryClient.invalidateQueries({ queryKey: ['user-sanctions', userId] })
  }
  const fail = (e: unknown) => setMessage({ ok: false, text: (e as Error).message })

  const staffAction = useMutation({
    mutationFn: (action: 'rename' | 'disable' | 'enable') =>
      action === 'rename'
        ? api<UserDetail>(`/api/admin/staff/${userId}`, { method: 'PATCH', body: JSON.stringify({ fullName: (name ?? '').trim() }) })
        : api<UserDetail>(`/api/admin/staff/${userId}/${action}`, { method: 'POST' }),
    onSuccess: (_, action) => {
      setName(null)
      refresh(action === 'rename' ? 'Đã đổi tên.' : action === 'disable' ? 'Đã vô hiệu Staff.' : 'Đã mở lại Staff.')
    },
    onError: fail,
  })

  const sanction = useMutation({
    mutationFn: () =>
      api(`/api/admin/users/${userId}/sanctions`, {
        method: 'POST',
        body: JSON.stringify({
          violationTypeId: violationId,
          type,
          durationDays: type === 'suspend' ? days : null,
          reason: reason.trim(),
        }),
      }),
    onSuccess: () => {
      setSanctioning(false)
      setReason('')
      setViolationId('')
      refresh('Đã xử phạt. Người bị phạt nhận thông báo.')
    },
    onError: fail,
  })

  if (user.isPending) return <p>Đang tải…</p>
  if (user.isError) return <p className="error">{user.error.message}</p>
  const u = user.data
  const isSelf = u.id === myId

  return (
    <section>
      <button type="button" onClick={onBack}>
        ← Danh sách tài khoản
      </button>
      <h1>
        {u.fullName} · {ROLE[u.role]}
      </h1>
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}

      <div className="card-inline">
        <dl>
          <dt>Email</dt>
          <dd>{u.email}</dd>
          <dt>Trạng thái</dt>
          <dd data-testid="user-status">{ACCOUNT_STATUS[u.status] ?? u.status}</dd>
          <dt>Tạo lúc</dt>
          <dd>{formatTime(u.createdAt)}</dd>
          {u.phone && (
            <>
              <dt>Số điện thoại</dt>
              <dd>{u.phone}</dd>
            </>
          )}
          {u.deactivatedAt && (
            <>
              <dt>Khóa từ</dt>
              <dd>{formatTime(u.deactivatedAt)}</dd>
            </>
          )}
          <dt>Phiên bản chính sách đã đồng ý</dt>
          <dd>{u.policyVersion ?? '—'}</dd>
          {(u.role === 'member' || u.role === 'shop') && (
            <>
              <dt>Số lần vi phạm</dt>
              <dd data-testid="user-violations">{u.violationCount}</dd>
            </>
          )}
          {u.subscription && (
            <>
              <dt>Gói đang dùng</dt>
              <dd>
                {u.subscription.packageName}
                {u.subscription.endAt ? ` đến ${formatTime(u.subscription.endAt)}` : ''}
              </dd>
            </>
          )}
          {u.couple && (
            <>
              <dt>Couple</dt>
              <dd>Từ {formatTime(u.couple.startedAt)}</dd>
            </>
          )}
          {u.shop && (
            <>
              <dt>Shop</dt>
              <dd>
                {u.shop.businessName} ({u.shop.status})
              </dd>
            </>
          )}
        </dl>
      </div>

      {u.role === 'staff' && (
        <div className="card-inline">
          <h2>Quản lý Staff</h2>
          <form
            className="inline-form"
            aria-label="Đổi tên Staff"
            onSubmit={(e) => {
              e.preventDefault()
              staffAction.mutate('rename')
            }}
          >
            <input aria-label="Họ tên Staff" value={name ?? u.fullName} maxLength={100} onChange={(e) => setName(e.target.value)} />
            <button type="submit" disabled={name === null || !name.trim() || name === u.fullName || staffAction.isPending}>
              Lưu tên
            </button>
          </form>
          <div className="actions">
            {u.status === 'deactivated' ? (
              <button type="button" className="primary" disabled={staffAction.isPending} onClick={() => staffAction.mutate('enable')}>
                Mở lại Staff
              </button>
            ) : (
              <button
                type="button"
                className="danger"
                disabled={staffAction.isPending}
                onClick={() => {
                  if (window.confirm(`Vô hiệu ${u.fullName}? Staff không đăng nhập được và không tự mở lại khi đăng nhập.`)) {
                    staffAction.mutate('disable')
                  }
                }}
              >
                Vô hiệu Staff
              </button>
            )}
          </div>
        </div>
      )}

      {u.role === 'admin' && (
        <p className="muted">
          {isSelf ? 'Đây là tài khoản của bạn.' : 'Tài khoản Admin.'} Admin không tạo, sửa, vô hiệu Admin khác và không tự vô hiệu mình;
          Admin mới do đội vận hành tạo (BR-ADM-13).
        </p>
      )}

      {(u.role === 'member' || u.role === 'shop') && (
        <div className="card-inline">
          <h2>Lịch sử xử phạt</h2>
          <SanctionHistory userId={u.id} isAdmin />
          {!sanctioning ? (
            <div className="actions">
              <button type="button" onClick={() => setSanctioning(true)}>
                Xử phạt trực tiếp
              </button>
            </div>
          ) : (
            <form
              className="sanction-form"
              aria-label="Xử phạt trực tiếp"
              onSubmit={(e) => {
                e.preventDefault()
                sanction.mutate()
              }}
            >
              <p className="muted small">Chỉ Admin xử phạt trực tiếp không qua báo cáo; bắt buộc loại lỗi và lý do (BR-MOD-21).</p>
              <label className="field">
                Loại lỗi
                <select
                  value={violationId}
                  onChange={(e) => {
                    const id = e.target.value === '' ? '' : Number(e.target.value)
                    setViolationId(id)
                    const v = violations.data?.find((x) => x.id === id)
                    if (v) setType(v.defaultAction)
                  }}
                >
                  <option value="">— Chọn loại lỗi —</option>
                  {violations.data?.map((v) => (
                    <option key={v.id} value={v.id}>
                      {v.name} ({SEVERITY[v.severity]}, mặc định {SANCTION[v.defaultAction].toLowerCase()})
                    </option>
                  ))}
                </select>
              </label>
              <label className="field">
                Mức xử phạt
                <select value={type} onChange={(e) => setType(e.target.value as SanctionType)}>
                  {(Object.keys(SANCTION) as SanctionType[]).map((s) => (
                    <option key={s} value={s}>
                      {SANCTION[s]}
                    </option>
                  ))}
                </select>
              </label>
              {type === 'suspend' && (
                <label className="field">
                  Số ngày khóa (1–365)
                  <input type="number" min={1} max={365} value={days} onChange={(e) => setDays(Number(e.target.value))} />
                </label>
              )}
              <label className="field">
                Lý do xử phạt (người bị phạt thấy)
                <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} />
              </label>
              <div className="actions">
                <button
                  type="submit"
                  className="primary"
                  disabled={violationId === '' || !reason.trim() || sanction.isPending}
                  onClick={(e) => {
                    if (type === 'ban' && !window.confirm(`Ban vĩnh viễn ${u.fullName}? Couple kết thúc và đơn chưa tới giờ bị hủy (BR-MOD-18).`)) {
                      e.preventDefault()
                    }
                  }}
                >
                  Xác nhận xử phạt
                </button>
                <button type="button" onClick={() => setSanctioning(false)}>
                  Hủy
                </button>
              </div>
            </form>
          )}
        </div>
      )}
    </section>
  )
}
