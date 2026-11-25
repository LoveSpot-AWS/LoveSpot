import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { formatTime } from '../moderation/types'
import { PlaceEditPanel } from './PlaceEditPanel'
import { mapLink, priceText, SOURCE, type AdminPlace, type Proposal } from './types'

/** Xem đủ thông tin quán chờ duyệt, rồi duyệt hoặc từ chối (từ chối bắt buộc lý do, BR-PLC-10). */
function ProposalReview({ proposal, onBack, onEdit }: { proposal: Proposal; onBack: () => void; onEdit: () => void }) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const place = useQuery({ queryKey: ['admin-place', proposal.id], queryFn: () => api<AdminPlace>(`/api/admin/places/${proposal.id}`) })

  const decide = useMutation({
    mutationFn: (approve: boolean) =>
      approve
        ? api(`/api/admin/place-proposals/${proposal.id}/approve`, { method: 'POST' })
        : api(`/api/admin/place-proposals/${proposal.id}/reject`, { method: 'POST', body: JSON.stringify({ reason: reason.trim() }) }),
    onSuccess: (_, approve) => {
      void queryClient.invalidateQueries({ queryKey: ['admin-proposals'] })
      void queryClient.invalidateQueries({ queryKey: ['admin-place', proposal.id] })
      setMessage({
        ok: true,
        text: approve
          ? `Đã duyệt ${proposal.name}: quán hiện cho mọi người, người đề xuất nhận thông báo.`
          : `Đã từ chối ${proposal.name}: người đề xuất nhận thông báo kèm lý do.`,
      })
    },
    onError: (e) => setMessage({ ok: false, text: (e as Error).message }),
  })

  const p = place.data
  const decided = message?.ok === true
  return (
    <section>
      <button type="button" onClick={onBack}>
        ← Địa điểm đề xuất
      </button>
      <h1>Đề xuất: {proposal.name}</h1>
      {message && (
        <p className={message.ok ? 'ok' : 'error'} role={message.ok ? 'status' : 'alert'}>
          {message.text}
        </p>
      )}
      {place.isPending && <p>Đang tải…</p>}
      {place.isError && <p className="error">{place.error.message}</p>}
      {p && (
        <div className="card-inline">
          <dl>
            <dt>Người đề xuất</dt>
            <dd>
              {proposal.proposerName ?? 'Tài khoản không còn'} ({SOURCE[proposal.source]}) · {formatTime(proposal.createdAt)}
            </dd>
            <dt>Tên quán</dt>
            <dd>{p.name}</dd>
            <dt>Địa chỉ</dt>
            <dd>
              {p.address} ·{' '}
              <a href={mapLink(p.lat, p.lng)} target="_blank" rel="noreferrer">
                Xem vị trí ({p.lat}, {p.lng})
              </a>
            </dd>
            <dt>Danh mục</dt>
            <dd>{p.categoryName ?? '—'}</dd>
            <dt>Giá</dt>
            <dd>{priceText(p.priceMin, p.priceMax)}</dd>
            <dt>Số điện thoại</dt>
            <dd>{p.phone ?? '—'}</dd>
            <dt>Giờ mở cửa</dt>
            <dd>{p.openHours ? <code>{JSON.stringify(p.openHours)}</code> : '—'}</dd>
            <dt>Tag</dt>
            <dd>{p.tags.length > 0 ? p.tags.map((t) => t.name).join(', ') : '—'}</dd>
          </dl>
          <div className="actions">
            <button type="button" onClick={onEdit} disabled={decided}>
              Sửa thông tin trước khi duyệt
            </button>
          </div>
        </div>
      )}

      {!decided && (
        <form className="card-inline" aria-label="Duyệt đề xuất" onSubmit={(e) => e.preventDefault()}>
          <label className="field">
            Lý do từ chối (bắt buộc khi từ chối; người đề xuất thấy lý do)
            <textarea value={reason} maxLength={1000} rows={2} onChange={(e) => setReason(e.target.value)} />
          </label>
          <div className="actions">
            <button type="button" className="primary" disabled={decide.isPending} onClick={() => decide.mutate(true)}>
              Duyệt
            </button>
            <button type="button" className="danger" disabled={!reason.trim() || decide.isPending} onClick={() => decide.mutate(false)}>
              Từ chối
            </button>
          </div>
        </form>
      )}
    </section>
  )
}

/**
 * UC-PLC-05 Duyệt địa điểm đề xuất (Staff; Admin kế thừa): hàng đợi quán Member, Shop đề xuất đang chờ, cũ trước. Quán chỉ hiện cho
 * người dùng sau khi duyệt (BR-PLC-02); người đề xuất nhận thông báo kết quả (BR-PLC-10).
 */
export function ProposalsPage() {
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<Proposal | null>(null)
  const [editing, setEditing] = useState(false)

  const proposals = useQuery({
    queryKey: ['admin-proposals', page],
    queryFn: () => api<PageResult<Proposal>>(`/api/admin/place-proposals?${new URLSearchParams({ page: String(page), pageSize: '20' })}`),
  })

  if (selected && editing) {
    return <PlaceEditPanel placeId={selected.id} backLabel="Đề xuất" onBack={() => setEditing(false)} />
  }
  if (selected) {
    return <ProposalReview proposal={selected} onBack={() => setSelected(null)} onEdit={() => setEditing(true)} />
  }

  return (
    <section>
      <h1>Địa điểm đề xuất</h1>
      <div className="filters">
        <p className="muted small">Quán Member, Shop đề xuất đang chờ duyệt, cũ trước. Chỉ hiện cho người dùng sau khi duyệt.</p>
        <button type="button" className="refresh" onClick={() => void proposals.refetch()} disabled={proposals.isFetching}>
          {proposals.isFetching ? 'Đang tải…' : 'Tải lại'}
        </button>
      </div>
      {proposals.isPending && <p>Đang tải…</p>}
      {proposals.isError && <p className="error">{proposals.error.message}</p>}
      {proposals.data && (
        <>
          <table aria-label="Danh sách đề xuất">
            <thead>
              <tr>
                <th>Gửi lúc</th>
                <th>Tên quán</th>
                <th>Địa chỉ</th>
                <th>Danh mục</th>
                <th>Người đề xuất</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {proposals.data.items.map((p) => (
                <tr key={p.id} data-testid="proposal-row">
                  <td>{formatTime(p.createdAt)}</td>
                  <td>{p.name}</td>
                  <td className="clip">{p.address}</td>
                  <td>{p.categoryName ?? '—'}</td>
                  <td>
                    {p.proposerName ?? '—'}
                    <div className="muted small">{SOURCE[p.source]}</div>
                  </td>
                  <td>
                    <button
                      type="button"
                      aria-label={`Xem đề xuất ${p.name}`}
                      onClick={() => {
                        setSelected(p)
                        setEditing(false)
                      }}
                    >
                      Xem
                    </button>
                  </td>
                </tr>
              ))}
              {proposals.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có đề xuất nào đang chờ.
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
            <button type="button" disabled={!proposals.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}
    </section>
  )
}
