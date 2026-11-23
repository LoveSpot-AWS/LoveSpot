import { NavLink, Navigate, Outlet, useLocation } from 'react-router'
import { useSession } from '../auth/session'
import { canSee, navItems } from './navigation'

export function AdminLayout() {
  const { me, loading, signOut } = useSession()
  const location = useLocation()

  if (loading) {
    return <p className="page">Đang tải…</p>
  }
  if (!me) {
    return <Navigate to="/login" replace />
  }

  // Chặn cả khi gõ thẳng đường dẫn của mục không có quyền. Backend vẫn kiểm tra lại quyền.
  const current = navItems.find((item) => location.pathname.startsWith(item.path))
  if (current && !canSee(current, me.role)) {
    return <Navigate to="/" replace />
  }

  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="brand">Lovespot</div>
        <nav>
          {navItems
            .filter((item) => canSee(item, me.role))
            .map((item) => (
              <NavLink key={item.path} to={item.path} className="nav-link">
                {item.label}
              </NavLink>
            ))}
        </nav>
        <div className="sidebar-foot">
          <span>{me.role === 'admin' ? 'Admin' : 'Staff'}</span>
          <button type="button" onClick={() => void signOut()}>
            Đăng xuất
          </button>
        </div>
      </aside>
      <main className="page">
        <Outlet />
      </main>
    </div>
  )
}
