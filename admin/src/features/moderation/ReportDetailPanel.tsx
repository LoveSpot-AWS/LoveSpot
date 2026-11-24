import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import { SanctionHistory } from './SanctionHistory'
import {
  ACCOUNT_STATUS,
  formatTime,
  REPORT_STATUS,
  SANCTION,
  SEVERITY,
  TARGET,
  TARGET_STATE,
  type ReportDetail,
  type SanctionType,
  type TargetType,
  type ViolationType,
} from './types'

/** Đối tượng ẩn được khi xử lý: bài (ẩn), bình luận (xóa mềm), địa điểm (ẩn). Tin nhắn không ẩn (BR-MSG-06). */
const HIDE_LABEL: Partial<Record<TargetType, string>> = {
  post: 'Ẩn bài viết',
  comment: 'Xóa bình luận',
  place: 'Ẩn địa điểm',
}

/**
 * UC-MOD-02: xem báo cáo kèm người vi phạm, số lần vi phạm trước đó (BR-MOD-06), ngữ cảnh tin nhắn; xử lý (resolved) hoặc bác
 * (rejected), luôn có ghi chú kết quả (BR-MOD-16). UC-MOD-03, UC-MOD-04: xử phạt kèm khi xử lý; ban vĩnh viễn và loại lỗi rất
 * nghiêm trọng chỉ Admin (BR-MOD-03, BR-MOD-05). Báo cáo địa điểm: sửa hoặc ẩn địa điểm, không phạt ai (BR-MOD-02).
 */
export function ReportDetailPanel({ reportId, isAdmin, onBack }: { reportId: string; isAdmin: boolean; onBack: () => void }) {
  const queryClient = useQueryClient()
  const detail = useQuery({
    queryKey: ['admin-report', reportId],
    queryFn: () => api<ReportDetail>(`/api/admin/reports/${reportId}`),
  })
  const violations = useQuery({
    queryKey: ['violation-types'],
    queryFn: () => api<ViolationType[]>('/api/admin/violation-types'),
  })

  const [note, setNote] = useState('')
  const [hide, setHide] = useState(false)
  const [withSanction, setWithSanction] = useState(false)
  const [violationId, setViolationId] = useState<number | ''>('')
  const [type, setType] = useState<SanctionType>('warning')
  const [days, setDays] = useState(7)
  const [reason, setReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const done = (text: string) => (result: ReportDetail) => {
    queryClient.setQueryData(['admin-report', reportId], result)
    void queryClient.invalidateQueries({ queryKey: ['admin-reports'] })
    if (result.offender) void queryClient.invalidateQueries({ queryKey: ['user-sanctions', result.offender.user.id] })
    setMessage({ ok: true, text })
  }
  const fail = (e: unknown) => setMessage({ ok: false, text: (e as Error).message })

  const resolve = useMutation({
    mutationFn: () =>
      api<ReportDetail>(`/api/admin/reports/${reportId}/resolve`, {
        method: 'POST',
        body: JSON.stringify({
          note: note.trim(),
          hideContent: hide,
          sanction: withSanction
            ? { violationTypeId: violationId, type, durationDays: type === 'suspend' ? days : null, reason: reason.trim() }
            : null,
        }),
      }),
    onSuccess: done('Đã xử lý báo cáo.'),
    onError: fail,
  })
  const reject = useMutation({
    mutationFn: () =>
      api<ReportDetail>(`/api/admin/reports/${reportId}/reject`, { method: 'POST', body: JSON.stringify({ note: note.trim() }) }),
    onSuccess: done('Đã bác báo cáo.'),
    onError: fail,
  })

  if (detail.isPending) return <p>Đang tải…</p>
  if (detail.isError) return <p className="error">{detail.error.message}</p>

  const { report, target, offender, context, sanctions } = detail.data
  const open = report.status === 'open'
  const selectedViolation = violations.data?.find((v) => v.id === violationId)
  // BR-MOD-05: loại lỗi mặc định ban (rất nghiêm trọng) bị ban ngay, chỉ Admin.
  const adminOnly = type === 'ban' || selectedViolation?.defaultAction === 'ban'
  const sanctionReady = !withSanction || (violationId !== '' && reason.trim() !== '' && (!adminOnly || isAdmin))
  const busy = resolve.isPending || reject.isPending

  return (
    <section>
      <button type="button" onClick={onBack}>
        ← Danh sách báo cáo
      </button>
      <h1>
        Báo cáo {TARGET[report.targetType].toLowerCase()} · {REPORT_STATUS[report.status]}
      </h1>

      <div className="grid-2">
        <div className="card-inline">
          <h2>Báo cáo</h2>
          <dl>
            <dt>Nguồn</dt>
            <dd>{report.source === 'system' ? 'Hệ thống tự gắn cờ' : (report.reporter?.fullName ?? 'Người dùng đã xóa tài khoản')}</dd>
            <dt>Lý do</dt>
            <dd>{report.reason}</dd>
            <dt>Thời điểm</dt>
            <dd>{formatTime(report.createdAt)}</dd>
            {report.resolutionNote && (
              <>
                <dt>Ghi chú kết quả</dt>
                <dd>
                  {report.resolutionNote} <span className="muted small">({formatTime(report.resolvedAt)})</span>
                </dd>
              </>
            )}
          </dl>
        </div>

        <div className="card-inline">
          <h2>Đối tượng bị báo cáo</h2>
          {target.exists ? (
            <dl>
              <dt>{TARGET[target.type]}</dt>
              <dd data-testid="report-target">{target.summary ?? '—'}</dd>
              {target.state && (
                <>
                  <dt>Trạng thái</dt>
                  <dd>{TARGET_STATE[target.state] ?? target.state}</dd>
                </>
              )}
            </dl>
          ) : (
            <p className="muted">Đối tượng không còn tồn tại.</p>
          )}
          {target.type === 'place' && (
            <p className="muted small">
              Địa điểm sai thông tin: sửa ở mục Địa điểm hoặc ẩn khi xử lý; không xử phạt ai (BR-MOD-02).
            </p>
          )}
        </div>
      </div>

      {context.length > 0 && (
        <div className="card-inline">
          <h2>{target.type === 'booking' ? 'Trò chuyện giữa khách và quán' : 'Ngữ cảnh tin nhắn'}</h2>
          <ol className="messages">
            {context.map((m) => (
              <li key={m.id} className={m.isReported ? 'reported' : ''}>
                <span className="muted small">
                  {formatTime(m.createdAt)} · {m.senderName}
                  {m.isDeleted && ' · đã xóa'}
                </span>
                <div>{m.content ?? <span className="muted">(không có nội dung)</span>}</div>
              </li>
            ))}
          </ol>
        </div>
      )}

      {offender && (
        <div className="card-inline">
          <h2>Người vi phạm: {offender.user.fullName}</h2>
          <p>
            Vai trò {offender.role === 'shop' ? 'Shop' : 'Member'} · {ACCOUNT_STATUS[offender.status] ?? offender.status} ·{' '}
            <strong data-testid="violation-count">{offender.violationCount} lần vi phạm trước đó</strong>{' '}
            <span className="muted small">(trong khoảng đếm vi phạm Admin đặt, mặc định 12 tháng; không tính lần gỡ vì xử sai)</span>
            {offender.noShowCount > 0 && ` · ${offender.noShowCount} lần không đến`}
            {offender.shopCancelCount > 0 && ` · Shop hủy ${offender.shopCancelCount} đơn đã xác nhận`}
          </p>
          <SanctionHistory userId={offender.user.id} isAdmin={isAdmin} />
        </div>
      )}

      {sanctions.length > 0 && (
        <p className="muted">
          Xử phạt từ báo cáo này: {sanctions.map((s) => `${SANCTION[s.type]} (${s.violationName})`).join(', ')}.
        </p>
      )}

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}

      {open && (
        <form className="card-inline" aria-label="Xử lý báo cáo" onSubmit={(e) => e.preventDefault()}>
          <h2>Xử lý</h2>
          <label className="field">
            Ghi chú kết quả (bắt buộc; người báo cáo thấy ghi chú, không thấy hình phạt cụ thể)
            <textarea value={note} onChange={(e) => setNote(e.target.value)} maxLength={2000} rows={3} />
          </label>

          {HIDE_LABEL[target.type] && target.exists && (
            <label className="check">
              <input type="checkbox" checked={hide} onChange={(e) => setHide(e.target.checked)} />
              {HIDE_LABEL[target.type]}
            </label>
          )}

          {offender && (
            <label className="check">
              <input type="checkbox" checked={withSanction} onChange={(e) => setWithSanction(e.target.checked)} />
              Xử phạt {offender.user.fullName}
            </label>
          )}

          {withSanction && offender && (
            <fieldset className="sanction-form">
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
                  <option value="warning">{SANCTION.warning}</option>
                  <option value="suspend">{SANCTION.suspend}</option>
                  <option value="ban" disabled={!isAdmin}>
                    {SANCTION.ban}
                    {!isAdmin ? ' (chỉ Admin)' : ''}
                  </option>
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
              {adminOnly && !isAdmin && (
                <p className="error small" role="alert">
                  Ban vĩnh viễn và loại lỗi rất nghiêm trọng chỉ Admin xử lý (BR-MOD-03, BR-MOD-05). Chuyển báo cáo cho Admin.
                </p>
              )}
            </fieldset>
          )}

          <div className="actions">
            <button
              type="button"
              className="primary"
              disabled={!note.trim() || !sanctionReady || busy}
              onClick={() => {
                setMessage(null)
                resolve.mutate()
              }}
            >
              Xử lý báo cáo
            </button>
            <button
              type="button"
              className="danger"
              disabled={!note.trim() || withSanction || hide || busy}
              title={withSanction || hide ? 'Bác báo cáo thì không ẩn nội dung và không xử phạt' : undefined}
              onClick={() => {
                setMessage(null)
                reject.mutate()
              }}
            >
              Bác báo cáo (không vi phạm)
            </button>
          </div>
        </form>
      )}
    </section>
  )
}
