// Kiểu dữ liệu của API kiểm duyệt (/api/admin/reports, /appeals, /sanctions, /violation-types) và nhãn tiếng Việt.

export type UserLite = { id: string; fullName: string; avatarUrl: string | null }

export type TargetType = 'user' | 'post' | 'comment' | 'place' | 'message' | 'booking'
export type ReportStatus = 'open' | 'resolved' | 'rejected'
export type SanctionType = 'warning' | 'suspend' | 'ban'
export type Severity = 'low' | 'medium' | 'high' | 'critical'
export type LiftType = 'wrong_decision' | 'early_lift'

export type AdminReport = {
  id: string
  source: 'user' | 'system'
  targetType: TargetType
  targetId: string
  reason: string
  status: ReportStatus
  reporter: UserLite | null
  resolutionNote: string | null
  handledBy: string | null
  createdAt: string
  resolvedAt: string | null
}

export type Appeal = {
  id: string
  sanctionId: string
  userId: string
  content: string
  status: 'pending' | 'accepted' | 'rejected'
  response: string | null
  createdAt: string
  handledAt: string | null
}

export type Sanction = {
  id: string
  userId: string
  violationTypeId: number
  violationName: string
  type: SanctionType
  reason: string
  reportId: string | null
  startAt: string
  endAt: string | null
  liftedAt: string | null
  liftReason: string | null
  liftType: LiftType | null
  inEffect: boolean
  appealsUsed: number
  appeals: Appeal[]
}

export type ReportDetail = {
  report: AdminReport
  target: { type: TargetType; id: string; exists: boolean; summary: string | null; state: string | null }
  offender: {
    user: UserLite
    role: string
    status: string
    violationCount: number
    noShowCount: number
    shopCancelCount: number
  } | null
  context: { id: string; senderId: string; senderName: string; content: string | null; isDeleted: boolean; isReported: boolean; createdAt: string }[]
  sanctions: Sanction[]
}

export type AdminAppeal = Appeal & {
  user: UserLite | null
  userStatus: string | null
  sanction: Sanction | null
  canHandle: boolean
}

export type ViolationType = { id: number; name: string; severity: Severity; defaultAction: SanctionType }

export const TARGET: Record<TargetType, string> = {
  user: 'Người dùng',
  post: 'Bài viết',
  comment: 'Bình luận',
  place: 'Địa điểm',
  message: 'Tin nhắn',
  booking: 'Đơn đặt chỗ',
}

export const REPORT_STATUS: Record<ReportStatus, string> = { open: 'Chờ xử lý', resolved: 'Đã xử lý', rejected: 'Đã bác' }

export const SANCTION: Record<SanctionType, string> = { warning: 'Cảnh cáo', suspend: 'Khóa có thời hạn', ban: 'Ban vĩnh viễn' }

/** BR-MOD-07: Xử sai không tính vào số lần vi phạm, Gỡ sớm vẫn tính (BR-MOD-06). */
export const LIFT_TYPE: Record<LiftType, { label: string; hint: string }> = {
  wrong_decision: { label: 'Xử sai', hint: 'không tính vào số lần vi phạm' },
  early_lift: { label: 'Gỡ sớm', hint: 'vẫn tính vào số lần vi phạm' },
}

export const SEVERITY: Record<Severity, string> = { low: 'Thấp', medium: 'Trung bình', high: 'Cao', critical: 'Rất nghiêm trọng' }

export const ACCOUNT_STATUS: Record<string, string> = {
  active: 'Đang hoạt động',
  deactivated: 'Tự khóa',
  suspended: 'Bị khóa có thời hạn',
  banned: 'Bị ban',
  deleted: 'Đã xóa',
}

/** Trạng thái hiện tại của đối tượng bị báo cáo (tài khoản, bài, bình luận, địa điểm, đơn); không có thì hiện nguyên giá trị. */
export const TARGET_STATE: Record<string, string> = {
  ...ACCOUNT_STATUS,
  hidden: 'Đã ẩn',
  pending: 'Chờ duyệt',
  rejected: 'Bị từ chối',
  confirmed: 'Đã xác nhận',
  cancelled: 'Đã hủy',
  done: 'Khách đã đến',
  no_show: 'Khách không đến',
}

export const APPEAL_STATUS: Record<Appeal['status'], string> = { pending: 'Chờ xử lý', accepted: 'Đã chấp nhận', rejected: 'Đã từ chối' }

/** BR-MOD-13: mỗi xử phạt được kháng nghị tối đa 3 lần. */
export const MAX_APPEALS = 3

const dateTime = new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' })

/** Lưu UTC, hiển thị giờ Việt Nam (SRS mục 13). */
export function formatTime(value: string | null): string {
  return value ? dateTime.format(new Date(value)) : '—'
}

export function sanctionLabel(s: Sanction): string {
  const until = s.type === 'suspend' && s.endAt ? ` đến ${formatTime(s.endAt)}` : ''
  return `${SANCTION[s.type]}${until}`
}
