import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { PlaceImagesPanel } from './PlaceImagesPanel'

/** GET /api/admin/places: mọi trạng thái (BR-PLC-15), kể cả quán đang ẩn. */
type AdminPlace = {
  id: string
  name: string
  address: string
  categoryName: string | null
  status: 'pending' | 'active' | 'hidden' | 'rejected'
  images: string[]
}

const STATUS: Record<AdminPlace['status'], string> = {
  pending: 'Chờ duyệt',
  active: 'Đang hiện',
  hidden: 'Đã ẩn',
  rejected: 'Bị từ chối',
}

// UC-PLC-10: tìm quán rồi quản lý ảnh (BR-PLC-24).
export function PlacesPage() {
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<AdminPlace | null>(null)

  const places = useQuery({
    queryKey: ['admin-places', q, page],
    queryFn: () =>
      api<PageResult<AdminPlace>>(
        `/api/admin/places?${new URLSearchParams({ ...(q.trim() ? { q: q.trim() } : {}), page: String(page), pageSize: '20' })}`,
      ),
  })

  if (selected) {
    return <PlaceImagesPanel place={selected} onBack={() => setSelected(null)} />
  }

  return (
    <section>
      <h1>Địa điểm</h1>
      <input
        aria-label="Tìm quán"
        placeholder="Tìm theo tên quán"
        value={q}
        onChange={(e) => {
          setQ(e.target.value)
          setPage(1)
        }}
      />
      {places.isPending && <p>Đang tải…</p>}
      {places.isError && <p className="error">{places.error.message}</p>}
      {places.data && (
        <>
          <table>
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
                <tr key={p.id}>
                  <td>{p.name}</td>
                  <td>{p.address}</td>
                  <td>{p.categoryName ?? '—'}</td>
                  <td>{STATUS[p.status]}</td>
                  <td>{p.images.length > 0 ? `${p.images.length} ảnh` : <span className="muted">Chưa có</span>}</td>
                  <td>
                    <button type="button" onClick={() => setSelected(p)} aria-label={`Quản lý ảnh ${p.name}`}>
                      Quản lý ảnh
                    </button>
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
