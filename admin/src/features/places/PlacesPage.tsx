import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { PlaceEditPanel } from './PlaceEditPanel'
import { PlaceImagesPanel } from './PlaceImagesPanel'
import { PLACE_STATUS, type AdminPlace, type PlaceStatus } from './types'

/**
 * Địa điểm (Staff; Admin kế thừa): tìm quán mọi trạng thái, lọc trạng thái; sửa, ẩn, hiện (BR-PLC-15, BR-PLC-16); quản lý ảnh
 * (UC-PLC-10, BR-PLC-24). Quán chờ duyệt xử lý ở mục Địa điểm đề xuất (UC-PLC-05).
 */
export function PlacesPage() {
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<{ place: AdminPlace; mode: 'edit' | 'images' } | null>(null)

  const places = useQuery({
    queryKey: ['admin-places', q, status, page],
    queryFn: () =>
      api<PageResult<AdminPlace>>(
        `/api/admin/places?${new URLSearchParams({
          ...(q.trim() ? { q: q.trim() } : {}),
          ...(status ? { status } : {}),
          page: String(page),
          pageSize: '20',
        })}`,
      ),
  })

  if (selected?.mode === 'images') {
    return <PlaceImagesPanel place={selected.place} onBack={() => setSelected(null)} />
  }
  if (selected?.mode === 'edit') {
    return <PlaceEditPanel placeId={selected.place.id} backLabel="Danh sách quán" onBack={() => setSelected(null)} />
  }

  return (
    <section>
      <h1>Địa điểm</h1>
      <div className="filters">
        <label>
          Tìm
          <input
            aria-label="Tìm quán"
            placeholder="Tìm theo tên quán"
            value={q}
            onChange={(e) => {
              setQ(e.target.value)
              setPage(1)
            }}
          />
        </label>
        <label>
          Trạng thái
          <select
            aria-label="Trạng thái"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value)
              setPage(1)
            }}
          >
            <option value="">Tất cả</option>
            {(Object.keys(PLACE_STATUS) as PlaceStatus[]).map((s) => (
              <option key={s} value={s}>
                {PLACE_STATUS[s]}
              </option>
            ))}
          </select>
        </label>
      </div>
      {places.isPending && <p>Đang tải…</p>}
      {places.isError && <p className="error">{places.error.message}</p>}
      {places.data && (
        <>
          <table aria-label="Danh sách quán">
            <thead>
              <tr>
                <th>Tên</th>
                <th>Địa chỉ</th>
                <th>Danh mục</th>
                <th>Trạng thái</th>
                <th>Ảnh</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {places.data.items.map((p) => (
                <tr key={p.id} data-testid="place-row">
                  <td>
                    {p.name}
                    {p.shop && <div className="muted small">Shop: {p.shop.businessName}</div>}
                  </td>
                  <td className="clip">{p.address}</td>
                  <td>{p.categoryName ?? '—'}</td>
                  <td>
                    {p.status === 'hidden' ? <span className="badge danger">{PLACE_STATUS[p.status]}</span> : PLACE_STATUS[p.status]}
                    {p.statusReason && <div className="muted small">Lý do: {p.statusReason}</div>}
                  </td>
                  <td>{p.images.length > 0 ? `${p.images.length} ảnh` : <span className="muted">Chưa có</span>}</td>
                  <td>
                    <span className="actions">
                      <button type="button" onClick={() => setSelected({ place: p, mode: 'edit' })} aria-label={`Sửa ${p.name}`}>
                        Sửa
                      </button>
                      <button type="button" onClick={() => setSelected({ place: p, mode: 'images' })} aria-label={`Quản lý ảnh ${p.name}`}>
                        Quản lý ảnh
                      </button>
                    </span>
                  </td>
                </tr>
              ))}
              {places.data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="muted">
                    Không có quán nào.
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
            <button type="button" disabled={!places.data.hasMore} onClick={() => setPage(page + 1)}>
              Trang sau
            </button>
          </div>
        </>
      )}
    </section>
  )
}
