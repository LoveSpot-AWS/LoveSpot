import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'

type PlaceSummary = {
  id: string
  name: string
  address: string
  lat: number
  lng: number
  categoryName: string | null
  priceMin: number | null
  priceMax: number | null
}

// Mẫu gọi API đầu-cuối: GET /api/places (UC-PLC-01).
// Hàng chờ duyệt địa điểm đề xuất (UC-PLC-05) sẽ thêm ở đây khi có API /api/admin/places.
export function PlacesPage() {
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)

  const places = useQuery({
    queryKey: ['places', q, page],
    queryFn: () =>
      api<PageResult<PlaceSummary>>(`/api/places?${new URLSearchParams({ q, page: String(page), pageSize: '20' })}`),
  })

  return (
    <section>
      <h1>Địa điểm</h1>
      <input
        placeholder="Tìm theo tên hoặc địa chỉ"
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
                <th>Giá (đ)</th>
              </tr>
            </thead>
            <tbody>
              {places.data.items.map((p) => (
                <tr key={p.id}>
                  <td>{p.name}</td>
                  <td>{p.address}</td>
                  <td>{p.categoryName ?? '—'}</td>
                  <td>{p.priceMin != null ? `${p.priceMin.toLocaleString('vi-VN')}–${(p.priceMax ?? p.priceMin).toLocaleString('vi-VN')}` : '—'}</td>
                </tr>
              ))}
              {places.data.items.length === 0 && (
                <tr>
                  <td colSpan={4} className="muted">
                    Chưa có địa điểm nào.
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
