import { NavLink, Outlet, useLocation, Link } from 'react-router'
import { useSession } from '../auth/session'
import { canSee, findItem, navItems } from './navigation'

export function SiteLayout() {
  const { role, signOut } = useSession()
  const location = useLocation()
  const current = findItem(location.pathname)
  const blocked = current !== undefined && !canSee(current, role)

  return (
    <div className="site">
      <header className="topbar">
        <Link to="/" className="brand">
          Lovespot
        </Link>
        <nav>
          {navItems
            .filter((item) => canSee(item, role))
            .map((item) => (
              <NavLink key={item.path} to={item.path} end={item.path === '/'} className="nav-link">
                {item.label}
              </NavLink>
            ))}
        </nav>
        <div className="topbar-right">
          {role === null ? (
            <Link to="/login" className="button">
              Đăng nhập
            </Link>
          ) : (
            <>
              <span className="muted">{role === 'shop' ? 'Shop' : 'Member'}</span>
              <button type="button" onClick={signOut}>
                Đăng xuất
              </button>
            </>
          )}
        </div>
      </header>
      <main className="page">
        {/* Guest vào mục cần đăng nhập, hoặc Shop vào Ghép đôi. Backend vẫn kiểm tra quyền lại. */}
        {blocked ? <Blocked signedIn={role !== null} /> : <Outlet />}
      </main>
    </div>
  )
}

function Blocked({ signedIn }: { signedIn: boolean }) {
  return (
    <section className="card">
      {signedIn ? (
        <p>Tài khoản của bạn không dùng được chức năng này.</p>
      ) : (
        <>
          <p>Cần đăng nhập để dùng chức năng này.</p>
          <Link to="/login" className="button">
            Đăng nhập
          </Link>
        </>
      )}
    </section>
  )
}
