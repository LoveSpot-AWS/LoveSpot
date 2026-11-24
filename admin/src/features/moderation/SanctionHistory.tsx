import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { formatTime, LIFT_TYPE, sanctionLabel, type LiftType, type Sanction } from './types'

/**
 * Lịch sử xử phạt của một tài khoản (BR-MOD-07: không bị xóa) và gỡ xử phạt (UC-MOD-05): bắt buộc chọn loại gỡ (Xử sai hoặc Gỡ
 * sớm) và nhập lý do, giữ quyết định gốc. Ban vĩnh viễn chỉ Admin gỡ (API kiểm lại).
 */
export function SanctionHistory({ userId, isAdmin }: { userId: string; isAdmin: boolean }) {
  const queryClient = useQueryClient()
  const [lifting, setLifting] = useState<string | null>(null)
  const [reason, setReason] = useState('')
  const [liftType, setLiftType] = useState<LiftType | ''>('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const sanctions = useQuery({
    queryKey: ['user-sanctions', userId],
    queryFn: () => api<Sanction[]>(`/api/admin/users/${userId}/sanctions`),
  })

  const lift = useMutation({
    mutationFn: (id: string) =>
      api<Sanction>(`/api/admin/sanctions/${id}/lift`, {
        method: 'POST',
        body: JSON.stringify({ liftType, reason: reason.trim() }),
      }),
    onSuccess: () => {
      setLifting(null)
      setReason('')
      setLiftType('')
      setMessage({ ok: true, text: 'Đã gỡ xử phạt.' })
      void queryClient.invalidateQueries({ queryKey: ['user-sanctions', userId] })
      void queryClient.invalidateQueries({ queryKey: ['admin-report'] })
      void queryClient.invalidateQueries({ queryKey: ['admin-appeals'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  if (sanctions.isPending) return <p>Đang tải…</p>
  if (sanctions.isError) return <p className="error">{sanctions.error.message}</p>

  return (
    <div>
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {sanctions.data.length === 0 ? (
        <p className="muted">Chưa bị xử phạt lần nào.</p>
      ) : (
        <table aria-label="Lịch sử xử phạt">
          <thead>
            <tr>
              <th>Thời điểm</th>
              <th>Mức</th>
              <th>Loại lỗi</th>
              <th>Lý do</th>
              <th>Hiện trạng</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {sanctions.data.map((s) => (
              <tr key={s.id} data-testid="sanction-row">
                <td>{formatTime(s.startAt)}</td>
                <td>{sanctionLabel(s)}</td>
                <td>{s.violationName}</td>
                <td>{s.reason}</td>
                <td>
                  {s.liftedAt ? (
                    <>
                      {s.liftType ? LIFT_TYPE[s.liftType].label : 'Đã gỡ'} {formatTime(s.liftedAt)}
                      {s.liftType && <div className="muted small">{LIFT_TYPE[s.liftType].hint}</div>}
                      <div className="muted small">Lý do gỡ: {s.liftReason}</div>
                    </>
                  ) : s.inEffect ? (
                    <span className="badge danger">Đang hiệu lực</span>
                  ) : (
                    <span className="muted">Đã hết hạn</span>
                  )}
                  {s.appealsUsed > 0 && <div className="muted small">Kháng nghị: {s.appealsUsed} lần</div>}
                </td>
                <td>
                  {!s.liftedAt && s.inEffect && (
                    <button
                      type="button"
                      disabled={s.type === 'ban' && !isAdmin}
                      title={s.type === 'ban' && !isAdmin ? 'Chỉ Admin gỡ ban vĩnh viễn' : undefined}
                      onClick={() => {
                        setLifting(s.id)
                        setLiftType('')
                        setMessage(null)
                      }}
                    >
                      Gỡ xử phạt
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {lifting && (
        <form
          className="card-inline"
          aria-label="Gỡ xử phạt"
          onSubmit={(e) => {
            e.preventDefault()
            lift.mutate(lifting)
          }}
        >
          <fieldset className="choice">
            <legend>Loại gỡ (bắt buộc)</legend>
            {(Object.keys(LIFT_TYPE) as LiftType[]).map((t) => (
              <label key={t} className="check">
                <input type="radio" name="lift-type" value={t} checked={liftType === t} onChange={() => setLiftType(t)} />
                {LIFT_TYPE[t].label} ({LIFT_TYPE[t].hint})
              </label>
            ))}
          </fieldset>
          <label className="field">
            Lý do gỡ (bắt buộc, ghi vào lịch sử xử phạt)
            <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} required />
          </label>
          <div className="actions">
            <button type="submit" className="primary" disabled={!liftType || !reason.trim() || lift.isPending}>
              Xác nhận gỡ
            </button>
            <button
              type="button"
              onClick={() => {
                setLifting(null)
                setLiftType('')
              }}
            >
              Hủy
            </button>
          </div>
        </form>
      )}
    </div>
  )
}
