import type { ComponentType } from 'react'
import { createBrowserRouter } from 'react-router'
import { SiteLayout } from './SiteLayout'
import { LoginPage } from './LoginPage'
import { navItems } from './navigation'
import { PlaceholderPage } from '../features/NotBuiltYet'
import { ExplorePage } from '../features/places/ExplorePage'

// Trang đã làm thì gắn ở đây; mục còn lại dùng trang giữ chỗ.
const pages: Record<string, ComponentType> = {
  '/': ExplorePage,
}

export const router = createBrowserRouter([
  {
    path: '/',
    Component: SiteLayout,
    children: [
      { path: 'login', Component: LoginPage },
      ...navItems.map((item) =>
        item.path === '/'
          ? { index: true, Component: pages['/'] }
          : { path: item.path.slice(1), Component: pages[item.path] ?? PlaceholderPage },
      ),
    ],
  },
])
