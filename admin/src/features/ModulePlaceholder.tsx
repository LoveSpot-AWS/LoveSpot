import { useLocation } from 'react-router'
import { navItems } from '../app/navigation'

// Trang giữ chỗ cho mục chưa làm; ghi use case tương ứng để team biết cần làm gì.
export function ModulePlaceholder() {
  const { pathname } = useLocation()
  const item = navItems.find((n) => pathname.startsWith(n.path))

  return (
    <section>
      <h1>{item?.label ?? 'Chưa có trang'}</h1>
      <p className="muted">Chưa làm. Use case: {item?.useCases ?? '—'} (xem SRS).</p>
    </section>
  )
}

export function HomePage() {
  return (
    <section>
      <h1>Quản trị Lovespot</h1>
      <p className="muted">Chọn một mục ở menu bên trái. Mục "Địa điểm" đã nối API thật để làm mẫu.</p>
    </section>
  )
}
