import type { ComponentType } from 'react'
import { createBrowserRouter } from 'react-router'
import { AdminLayout } from './AdminLayout'
import { LoginPage } from './LoginPage'
import { navItems } from './navigation'
import { HomePage, ModulePlaceholder } from '../features/ModulePlaceholder'
import { PlacesPage } from '../features/places/PlacesPage'
import { ProposalsPage } from '../features/places/ProposalsPage'
import { AppealsPage } from '../features/moderation/AppealsPage'
import { ReportsPage } from '../features/moderation/ReportsPage'
import { PackagesPage } from '../features/packages/PackagesPage'
import { ShopsPage } from '../features/shops/ShopsPage'
import { AuditPage } from '../features/audit/AuditPage'
import { StatsPage } from '../features/stats/StatsPage'
import { UsersPage } from '../features/users/UsersPage'

// Trang đã làm thì gắn ở đây; mục còn lại dùng trang giữ chỗ.
const pages: Record<string, ComponentType> = {
  '/reports': ReportsPage,
  '/appeals': AppealsPage,
  '/places': PlacesPage,
  '/proposals': ProposalsPage,
  '/shops': ShopsPage,
  '/packages': PackagesPage,
  '/users': UsersPage,
  '/stats': StatsPage,
  '/audit': AuditPage,
}

// Phục vụ dưới /admin (Caddy chuyển /admin* sang image admin; vite base '/admin/').
export const router = createBrowserRouter([
  { path: '/login', Component: LoginPage },
  {
    path: '/',
    Component: AdminLayout,
    children: [
      { index: true, Component: HomePage },
      ...navItems.map((item) => ({
        path: item.path.slice(1),
        Component: pages[item.path] ?? ModulePlaceholder,
      })),
    ],
  },
], { basename: '/admin' })
