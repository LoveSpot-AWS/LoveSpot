import { useLocation } from 'react-router'
import { useSession, type UserRole } from '../auth/session'
import { findItem, navItems } from '../app/navigation'

/** Ghi chú use case còn phải làm cho trang và vai trò hiện tại (xem SRS). */
export function NotBuiltYet({ path, role }: { path: string; role: UserRole | null }) {
  const item = navItems.find((n) => n.path === path)
  const useCases = item?.useCases[role ?? 'guest']
  if (!useCases) {
    return null
  }
  return <p className="note">Chưa làm. Use case: {useCases}</p>
}

/** Trang giữ chỗ cho mục chưa có màn hình thật. */
export function PlaceholderPage() {
  const { pathname } = useLocation()
  const { role } = useSession()
  const item = findItem(pathname)

  return (
    <section>
      <h1>{item?.label ?? 'Chưa có trang'}</h1>
      {item && <NotBuiltYet path={item.path} role={role} />}
    </section>
  )
}
