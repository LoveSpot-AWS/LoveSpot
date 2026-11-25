import type { AdminRole } from '../auth/session'

// Menu web quản trị (tài liệu kiến trúc, mục 5). Staff không thấy mục chỉ dành cho Admin.
export type NavItem = {
  path: string
  label: string
  roles: AdminRole[]
  useCases: string
}

export const navItems: NavItem[] = [
  { path: '/reports', label: 'Báo cáo, xử phạt', roles: ['staff', 'admin'], useCases: 'UC-MOD-02..05' },
  { path: '/appeals', label: 'Kháng nghị', roles: ['staff', 'admin'], useCases: 'UC-MOD-07' },
  { path: '/places', label: 'Địa điểm', roles: ['staff', 'admin'], useCases: 'UC-PLC-10, BR-PLC-15, BR-PLC-16' },
  { path: '/proposals', label: 'Địa điểm đề xuất', roles: ['staff', 'admin'], useCases: 'UC-PLC-05' },
  { path: '/shops', label: 'Duyệt Shop', roles: ['admin'], useCases: 'UC-PLC-07' },
  { path: '/packages', label: 'Gói và tham số', roles: ['admin'], useCases: 'UC-AI-06' },
  { path: '/users', label: 'Tài khoản và Staff', roles: ['admin'], useCases: 'UC-ADM-01' },
  { path: '/stats', label: 'Thống kê', roles: ['admin'], useCases: 'UC-ADM-02' },
  { path: '/audit', label: 'Nhật ký và khôi phục', roles: ['admin'], useCases: 'UC-ADM-03, UC-ADM-04' },
]

export function canSee(item: NavItem, role: AdminRole) {
  return item.roles.includes(role)
}
