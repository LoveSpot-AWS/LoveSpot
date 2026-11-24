// Kiểu dữ liệu của /api/admin/audit-logs (UC-ADM-03, UC-ADM-04) và nhãn tiếng Việt.

export type AuditLog = {
  id: number
  table: string
  recordId: string | null
  action: 'insert' | 'update' | 'delete' | 'restore'
  actorType: string
  actorId: string | null
  actorName: string | null
  restoredFromLogId: number | null
  reason: string | null
  createdAt: string
  changedColumns: string[]
}

export type AuditLogDetail = AuditLog & {
  oldData: Record<string, unknown> | null
  newData: Record<string, unknown> | null
  restorable: boolean
  notRestorableReason: string | null
}

export type AuditTable = { table: string; restorable: boolean; notRestorableReason: string | null }

export type RestoreConflict = {
  id: string
  kind: 'modified_later' | 'unique' | 'parent_missing' | 'schema' | 'business'
  table: string
  recordId: string
  column: string | null
  message: string
  options: string[]
  current: unknown
  target: unknown
  laterLogIds: number[] | null
  resolution: string | null
}

export type RestoreStep = {
  table: string
  recordId: string
  sourceLogId: number
  operation: 'update' | 'insert'
  changes: { column: string; current: unknown; target: unknown }[]
  notRestored: string[]
  warnings: string[]
}

export type RestorePlan = { logId: number; planVersion: string; canExecute: boolean; steps: RestoreStep[]; conflicts: RestoreConflict[] }

export type Resolution = { conflictId: string; choice: string; value?: unknown }

export const ACTION: Record<AuditLog['action'], string> = { insert: 'Thêm', update: 'Sửa', delete: 'Xóa', restore: 'Khôi phục' }

export const ACTOR_TYPE: Record<string, string> = {
  user: 'Người dùng',
  system: 'Hệ thống',
  payment_gateway: 'Cổng thanh toán',
  import: 'Script nạp dữ liệu',
  ai: 'AI',
}

/** Các loại xung đột của BR-ADM-06. */
export const CONFLICT_KIND: Record<RestoreConflict['kind'], string> = {
  modified_later: 'Đã bị sửa tiếp',
  unique: 'Trùng giá trị duy nhất',
  parent_missing: 'Thiếu dữ liệu cha',
  schema: 'Đổi cấu trúc',
  business: 'Mâu thuẫn nghiệp vụ',
}

export const CHOICE: Record<string, string> = {
  restore: 'Lấy giá trị trong nhật ký',
  keep: 'Giữ giá trị hiện tại',
  set_value: 'Nhập giá trị khác',
  restore_parent: 'Khôi phục luôn dữ liệu cha',
  set_null: 'Bỏ liên kết (để trống)',
}

export function showJson(value: unknown): string {
  if (value === undefined) return '—'
  if (value === null) return 'null'
  return typeof value === 'string' ? value : JSON.stringify(value)
}
