import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, type PageResult } from '../../api/client'
import { useSession } from '../../auth/session'
import { NotBuiltYet } from '../NotBuiltYet'

type PlaceSummary = {
  id: string
  name: string
  address: string
  categoryName: string | null
  priceMin: number | null
  priceMax: number | null
}

// Trang chủ: danh sách địa điểm nối API thật GET /api/places (UC-PLC-01, Guest xem được).
// Bản đồ, chỉ đường, AI gợi ý, plan làm sau.
export function ExplorePage() {
  const { role } = useSession()
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)

  const places = useQuery({
    queryKey: ['places', q, page],
    queryFn: () =>
      api<PageResult<PlaceSummary>>(`/api/places?${new URLSearchParams({ q, page: String(page), pageSize: '20' })}`),
  })

  return (
    <section>
      <h1>Khám phá</h1>
      <input
        className="search"
        placeholder="Tìm quán theo tên hoặc địa chỉ"
        value={q}
        onChange={(e) => {
          setQ(e.target.value)
          setPage(1)
        }}
      />
      {places.isPending && <p>Đang tải…</p>}
      {places.isError && <p className="error">Không tải được địa điểm: {places.error.message}</p>}
      {places.data && (
        <>
          <ul className="grid">
            {places.data.items.map((p) => (
              <li key={p.id} className="card">
                <strong>{p.name}</strong>
                <span className="muted">{p.address}</span>
                {p.categoryName && <span className="tag">{p.categoryName}</span>}
              </li>
            ))}
          </ul>
          {places.data.items.length === 0 && <p className="muted">Chưa có địa điểm nào.</p>}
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
      <NotBuiltYet path="/" role={role} />
    </section>
  )
}
