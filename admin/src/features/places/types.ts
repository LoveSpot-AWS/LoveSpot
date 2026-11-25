// Kiểu dữ liệu của /api/admin/places và /api/admin/place-proposals (BR-PLC-15, BR-PLC-16, UC-PLC-05).

export type Named = { id: number; name: string }

export type PlaceStatus = 'pending' | 'active' | 'hidden' | 'rejected'

/** GET /api/admin/places, /api/admin/places/{id}: mọi trạng thái (BR-PLC-15). */
export type AdminPlace = {
  id: string
  name: string
  address: string
  lat: number
  lng: number
  categoryId: number
  categoryName: string | null
  priceMin: number | null
  priceMax: number | null
  phone: string | null
  openHours: Record<string, unknown> | null
  status: PlaceStatus
  source: 'imported' | 'user' | 'shop'
  images: string[]
  tags: Named[]
  shop: { id: string; businessName: string } | null
  statusReason: string | null
  updatedAt: string | null
}

/** GET /api/admin/place-proposals: hàng đợi chờ duyệt, cũ trước. */
export type Proposal = {
  id: string
  name: string
  address: string
  lat: number
  lng: number
  categoryId: number
  categoryName: string | null
  source: 'user' | 'shop'
  status: PlaceStatus
  rejectReason: string | null
  createdBy: string | null
  createdAt: string
  proposerName: string | null
}

export const PLACE_STATUS: Record<PlaceStatus, string> = {
  pending: 'Chờ duyệt',
  active: 'Đang hiện',
  hidden: 'Đã ẩn',
  rejected: 'Bị từ chối',
}

export const SOURCE: Record<AdminPlace['source'], string> = {
  imported: 'Dữ liệu nạp sẵn',
  user: 'Member đề xuất',
  shop: 'Shop đề xuất',
}

const money = new Intl.NumberFormat('vi-VN')

export function priceText(min: number | null, max: number | null): string {
  if (min === null && max === null) return '—'
  if (min !== null && max !== null && max > min) return `${money.format(min)} – ${money.format(max)} đ`
  return `${money.format(min ?? max ?? 0)} đ`
}

/** Mở tọa độ trên Google Maps để Staff đối chiếu vị trí (không gửi dữ liệu nào khác). */
export const mapLink = (lat: number, lng: number) => `https://www.google.com/maps?q=${lat},${lng}`
