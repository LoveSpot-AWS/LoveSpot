import type { UserRole } from '../auth/session'

// Menu web người dùng (tài liệu kiến trúc, mục 5).
// guest = Guest xem được; roles = vai trò đã đăng nhập thấy mục này.
export type NavItem = {
  path: string
  label: string
  guest: boolean
  roles: UserRole[]
  useCases: Record<UserRole | 'guest', string>
}

export const navItems: NavItem[] = [
  {
    path: '/',
    label: 'Khám phá',
    guest: true,
    roles: ['member', 'shop'],
    useCases: { guest: 'UC-PLC-01, UC-PLC-02', member: 'UC-PLC-01..04, UC-AI-01..03', shop: 'UC-PLC-01..04, UC-PLC-06, UC-PLC-08' },
  },
  {
    path: '/matching',
    label: 'Ghép đôi',
    guest: false,
    roles: ['member'], // Shop không ghép đôi (BR-ACC-05)
    useCases: { guest: '', member: 'UC-MAT-01..12', shop: '' },
  },
  {
    path: '/feed',
    label: 'Bảng tin',
    guest: true,
    roles: ['member', 'shop'],
    useCases: { guest: 'UC-SOC-01', member: 'UC-SOC-01..11', shop: 'UC-SOC-01, UC-SOC-03..11' },
  },
  {
    path: '/messages',
    label: 'Tin nhắn',
    guest: false,
    roles: ['member', 'shop'],
    useCases: { guest: '', member: 'UC-MSG-01, UC-MSG-02, UC-MSG-04', shop: 'UC-MSG-03, UC-MSG-04' },
  },
  {
    path: '/bookings',
    label: 'Đặt chỗ',
    guest: false,
    roles: ['member', 'shop'],
    useCases: { guest: '', member: 'UC-BKG-01, UC-BKG-02', shop: 'UC-BKG-03..05' },
  },
  {
    path: '/account',
    label: 'Tài khoản',
    guest: false,
    roles: ['member', 'shop'],
    useCases: { guest: '', member: 'UC-ACC-04..07, UC-AI-04..05', shop: 'UC-ACC-04..07, UC-AI-04..05' },
  },
]

export function canSee(item: NavItem, role: UserRole | null) {
  return role === null ? item.guest : item.roles.includes(role)
}

export function findItem(pathname: string) {
  // '/' chỉ khớp đúng trang chủ; mục khác khớp theo tiền tố.
  return navItems.find((item) => (item.path === '/' ? pathname === '/' : pathname.startsWith(item.path)))
}
