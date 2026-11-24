import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import {
  ACCOUNT_STATUS,
  APPEAL_STATUS,
  formatTime,
  MAX_APPEALS,
  sanctionLabel,
  type AdminAppeal,
} from './types'

/**
 * UC-MOD-07: hàng đợi kháng nghị (cũ trước). Chấp nhận thì gỡ xử phạt theo UC-MOD-05 (BR-MOD-07); từ chối bắt buộc lý do,
 * người kháng nghị thấy lý do (BR-MOD-16). Kháng nghị khóa có thời hạn do Staff xử lý, ban vĩnh viễn do Admin (BR-MOD-10).
 */
export function AppealsPage() {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState('pending')
  const [page, setPage] = useState(1)
  const [handling, setHandling] = useState<AdminAppeal | null>(null)
  const [response, setResponse] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const appeals = useQuery({
    queryKey: ['admin-appeals', status, page],
    queryFn: () =>
      api<PageResult<AdminAppeal>>(`/api/admin/appeals?${new URLSearchParams({ status, page: String(page), pageSize: '20' })}`),
  })

  const decide = useMutation({
    mutationFn: ({ id, accept }: { id: string; accept: boolean }) =>
      api(`/api/admin/appeals/${id}/${accept ? 'accept' : 'reject'}`, {
        method: 'POST',
        body: JSON.stringify({ response: response.trim() || null }),
      }),
    onSuccess: (_, { accept }) => {
      setMessage({ ok: true, text: accept ? 'Đã chấp nhận kháng nghị, xử phạt đã được gỡ.' : 'Đã từ chối kháng nghị.' })
      setHandling(null)
      setResponse('')
      void queryClient.invalidateQueries({ queryKey: ['admin-appeals'] })
      void queryClient.invalidateQueries({ queryKey: ['user-sanctions'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  return (
    <section>
      <h1>Kháng nghị</h1>
      <div className="filters">
        <label>
          Trạng thái
          <select
            aria-label="Trạng thái"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value)
              setPage(1)
              setHandling(null)
            }}
          >
            <option value="pending">Chờ xử lý</option>
            <option value="accepted">Đã chấp nhận</option>
            <option value="rejected">Đã từ chối</option>
            <option value="all">Tất cả</option>
          </select>
        </label>
        <button type="button" className="refresh" onClick={() => void appeals.refetch()} disabled={appeals.isFetching}>
          {appeals.isFetching ? 'Đang tải…' : 'Tải lại'}
        </button>
      </div>

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {appeals.isPending && <p>Đang tải…</p>}
      {appeals.isError && <p className="error">{appeals.error.message}</p>}
      {appeals.data && (
        <>
          <table aria-label="Danh sách kháng nghị">
            <thead>
              <tr>
                <th>Gửi lúc</th>
                <th>Người kháng nghị</th>
                <th>Xử phạt</th>
                <th>Nội dung kháng nghị</th>
                <th>Kết quả</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {appeals.data.items.map((a) => (
                <tr key={a.id} data-testid="appeal-row">
                  <td>{formatTime(a.createdAt)}</td>
                  <td>
                    {a.user?.fullName ?? <span className="muted">Đã xóa tài khoản</span>}
                    {a.userStatus && <div className="muted small">{ACCOUNT_STATUS[a.userStatus] ?? a.userStatus}</div>}
                  </td>
                  <td>
                    {a.sanction ? (
                      <>
                        {sanctionLabel(a.sanction)}
                        <div className="muted small">
                          {a.sanction.violationName}: {a.sanction.reason}
                        </div>
                        <div className="muted small">
                          Lần kháng nghị {a.sanction.appealsUsed}/{MAX_APPEALS}
                        </div>
                      </>
                    ) : (
                      '—'
                    )}
                  </td>
                  <td className="clip">{a.content}</td>
                  <td>
                    {APPEAL_STATUS[a.status]}
                    {a.response && <div className="muted small">{a.response}</div>}
                    {a.handledAt && <div className="muted small">{formatTime(a.handledAt)}</div>}
                  </td>
                  <td>
                    {a.status === 'pending' &&
                      (a.canHandle ? (
                        <button
                          type="button"
                          aria-label={`Xử lý kháng nghị của ${a.user?.fullName ?? 'người dùng'}`}
                          onClick={() => {
                            setHandling(a)
                            setResponse('')
                            setMessage(null)
                          }}
                        >
                          Xử lý
                        </button>
                      ) : (
                        <span className="muted small">Chỉ Admin xử lý (ban vĩnh viễn)</span>
                      ))}
                  </td>
                </tr>
              ))}
              {appeals.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có kháng nghị nào.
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
            <button type="button" disabled={!appeals.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}

      {handling && (
        <form className="card-inline" aria-label="Xử lý kháng nghị" onSubmit={(e) => e.preventDefault()}>
          <h2>Kháng nghị của {handling.user?.fullName ?? 'người dùng'}</h2>
          <p>{handling.content}</p>
          <label className="field">
            Phản hồi cho người kháng nghị (bắt buộc khi từ chối)
            <textarea value={response} onChange={(e) => setResponse(e.target.value)} maxLength={2000} rows={3} />
          </label>
          <div className="actions">
            <button
              type="button"
              className="primary"
              disabled={decide.isPending}
              onClick={() => decide.mutate({ id: handling.id, accept: true })}
            >
              Chấp nhận, gỡ xử phạt
            </button>
            <button
              type="button"
              className="danger"
              disabled={!response.trim() || decide.isPending}
              onClick={() => decide.mutate({ id: handling.id, accept: false })}
            >
              Từ chối
            </button>
            <button type="button" onClick={() => setHandling(null)}>
              Hủy
            </button>
          </div>
        </form>
      )}
    </section>
  )
}
