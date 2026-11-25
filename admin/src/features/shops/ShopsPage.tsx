import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { formatTime } from '../moderation/types'

/** GET /api/admin/shops: đơn đăng ký nhận quản lý địa điểm (BR-PLC-03). */
type AdminShop = {
  id: string
  businessName: string
  licenseNo: string
  status: 'pending' | 'approved' | 'rejected' | 'closed'
  rejectReason: string | null
  placeId: string
  placeName: string
  placeAddress: string
  placeStatus: string
  ownerUserId: string
  ownerName: string
  ownerEmail: string
  createdAt: string
  updatedAt: string | null
}

const STATUS: Record<AdminShop['status'], string> = {
  pending: 'Chờ duyệt',
  approved: 'Đã duyệt',
  rejected: 'Bị từ chối',
  closed: 'Đã đóng',
}

const PLACE_STATUS: Record<string, string> = { active: 'Đang hiện', hidden: 'Đã ẩn', pending: 'Chờ duyệt', rejected: 'Bị từ chối' }

/**
 * UC-PLC-07 Duyệt Shop (chỉ Admin): xem hồ sơ (doanh nghiệp, giấy phép, địa điểm, người đại diện), duyệt hoặc từ chối. Từ chối
 * bắt buộc lý do, Shop thấy lý do và nộp lại trên đơn cũ (BR-PLC-12); địa điểm mở lại cho Shop khác (BR-PLC-09). Shop nhận
 * thông báo kết quả (BR-PLC-10). Duyệt rồi quán mới nhận đặt chỗ (BR-PLC-05).
 */
export function ShopsPage() {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState('pending')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<AdminShop | null>(null)
  const [reason, setReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const shops = useQuery({
    queryKey: ['admin-shops', status, page],
    queryFn: () => api<PageResult<AdminShop>>(`/api/admin/shops?${new URLSearchParams({ status, page: String(page), pageSize: '20' })}`),
  })

  const decide = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) =>
      approve
        ? api<AdminShop>(`/api/admin/shops/${id}/approve`, { method: 'POST' })
        : api<AdminShop>(`/api/admin/shops/${id}/reject`, { method: 'POST', body: JSON.stringify({ reason: reason.trim() }) }),
    onSuccess: (shop, { approve }) => {
      setMessage({
        ok: true,
        text: approve
          ? `Đã duyệt ${shop.businessName}. Shop nhận thông báo và quán bắt đầu nhận đặt chỗ.`
          : `Đã từ chối ${shop.businessName}. Shop nhận thông báo kèm lý do.`,
      })
      setSelected(null)
      setReason('')
      void queryClient.invalidateQueries({ queryKey: ['admin-shops'] })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  return (
    <section>
      <h1>Duyệt Shop</h1>
      <div className="filters">
        <label>
          Trạng thái
          <select
            aria-label="Trạng thái"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value)
              setPage(1)
              setSelected(null)
            }}
          >
            {(Object.keys(STATUS) as AdminShop['status'][]).map((s) => (
              <option key={s} value={s}>
                {STATUS[s]}
              </option>
            ))}
          </select>
        </label>
        <button type="button" className="refresh" onClick={() => void shops.refetch()} disabled={shops.isFetching}>
          {shops.isFetching ? 'Đang tải…' : 'Tải lại'}
        </button>
      </div>

      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {shops.isPending && <p>Đang tải…</p>}
      {shops.isError && <p className="error">{shops.error.message}</p>}
      {shops.data && (
        <>
          <table aria-label="Danh sách đơn Shop">
            <thead>
              <tr>
                <th>Nộp lúc</th>
                <th>Doanh nghiệp</th>
                <th>Địa điểm</th>
                <th>Người đại diện</th>
                <th>Trạng thái</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {shops.data.items.map((s) => (
                <tr key={s.id} data-testid="shop-row">
                  <td>{formatTime(s.updatedAt ?? s.createdAt)}</td>
                  <td>
                    {s.businessName}
                    <div className="muted small">Giấy phép: {s.licenseNo}</div>
                  </td>
                  <td>
                    {s.placeName}
                    <div className="muted small">{s.placeAddress}</div>
                  </td>
                  <td>
                    {s.ownerName}
                    <div className="muted small">{s.ownerEmail}</div>
                  </td>
                  <td>
                    {STATUS[s.status]}
                    {s.rejectReason && <div className="muted small">Lý do: {s.rejectReason}</div>}
                  </td>
                  <td>
                    {s.status === 'pending' && (
                      <button
                        type="button"
                        aria-label={`Xem hồ sơ ${s.businessName}`}
                        onClick={() => {
                          setSelected(s)
                          setReason('')
                          setMessage(null)
                        }}
                      >
                        Xem hồ sơ
                      </button>
                    )}
                  </td>
                </tr>
              ))}
              {shops.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có đơn nào.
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
            <button type="button" disabled={!shops.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}

      {selected && (
        <form className="card-inline" aria-label="Hồ sơ Shop" onSubmit={(e) => e.preventDefault()}>
          <h2>Hồ sơ: {selected.businessName}</h2>
          <dl>
            <dt>Doanh nghiệp</dt>
            <dd>{selected.businessName}</dd>
            <dt>Số giấy phép</dt>
            <dd>{selected.licenseNo}</dd>
            <dt>Địa điểm nhận quản lý</dt>
            <dd>
              {selected.placeName} · {selected.placeAddress} ({PLACE_STATUS[selected.placeStatus] ?? selected.placeStatus})
            </dd>
            <dt>Người đại diện</dt>
            <dd>
              {selected.ownerName} · {selected.ownerEmail}
            </dd>
            <dt>Nộp lúc</dt>
            <dd>{formatTime(selected.updatedAt ?? selected.createdAt)}</dd>
          </dl>
          {selected.placeStatus !== 'active' && (
            <p className="error small" role="alert">
              Địa điểm đang không hoạt động: không duyệt được đơn này.
            </p>
          )}
          <label className="field">
            Lý do từ chối (bắt buộc khi từ chối; Shop thấy lý do và nộp lại được)
            <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={3} />
          </label>
          <div className="actions">
            <button
              type="button"
              className="primary"
              disabled={decide.isPending || selected.placeStatus !== 'active'}
              onClick={() => decide.mutate({ id: selected.id, approve: true })}
            >
              Duyệt
            </button>
            <button
              type="button"
              className="danger"
              disabled={!reason.trim() || decide.isPending}
              onClick={() => decide.mutate({ id: selected.id, approve: false })}
            >
              Từ chối
            </button>
            <button type="button" onClick={() => setSelected(null)}>
              Hủy
            </button>
          </div>
        </form>
      )}
    </section>
  )
}
