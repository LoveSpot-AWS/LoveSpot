/**
 * Thông báo lỗi cho người dùng theo mã lỗi của API ("code" trong ProblemDetails). Không bao giờ hiện mã thô: mã chưa có trong bảng
 * thì dùng câu tiếng Việt máy chủ trả về (title), rồi tới câu mặc định của màn hình.
 */
import { ApiError } from './apiClient';

const MESSAGES: Record<string, string> = {
  // Chung
  NETWORK_DISCONNECTED: 'Không kết nối được máy chủ. Kiểm tra mạng rồi thử lại.',
  HTTP_401: 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.',
  AUTH_REQUIRED: 'Bạn cần đăng nhập để dùng chức năng này.',
  VALIDATION_FAILED: 'Thông tin chưa hợp lệ, vui lòng kiểm tra lại.',
  ACC_DEACTIVATED: 'Tài khoản đang tự khóa. Đăng nhập lại để mở.',
  ACC_RESTRICTED: 'Tài khoản đang bị khóa nên chưa dùng được chức năng này.',
  ACC_CONSENT_REQUIRED: 'Bạn cần đồng ý chính sách hiện hành trước.',
  ACC_DISABLED: 'Tài khoản đã bị vô hiệu.',
  // Địa điểm
  PLC_NOT_FOUND: 'Không tìm thấy địa điểm, hoặc địa điểm không còn hiển thị.',
  PLC_MEMBER_ONLY: 'Chỉ thành viên mới lưu được địa điểm.',
  // Kiểm duyệt
  MOD_APPEAL_PENDING: 'Bạn đã có một kháng nghị đang chờ xử lý cho xử phạt này.',
  MOD_APPEAL_LIMIT: 'Xử phạt này đã kháng nghị đủ 3 lần, không gửi thêm được.',
  MOD_SANCTION_NOT_FOUND: 'Không tìm thấy xử phạt.',
  MOD_SANCTION_NOT_ACTIVE: 'Xử phạt này không còn hiệu lực.',
  MOD_ALREADY_LIFTED: 'Xử phạt này đã được gỡ.',
  // Plan
  AI_PLAN_NOT_FOUND: 'Không tìm thấy plan.',
  AI_PLAN_READ_ONLY: 'Couple đã kết thúc, plan chung chỉ còn xem.',
  AI_SHARE_CREATOR_ONLY: 'Chỉ người tạo plan được bật hoặc tắt chia sẻ.',
  AI_ITEM_HAS_BOOKING: 'Chặng đã có đơn đặt chỗ nên không xóa hoặc đổi địa điểm được.',
  AI_PLAN_NEEDS_ITEM: 'Plan cần ít nhất một chặng; muốn bỏ hết thì xóa cả plan.',
  AI_PLAN_TOO_MANY_ITEMS: 'Plan có tối đa 10 chặng.',
  AI_INVALID_PLACE: 'Địa điểm không tồn tại hoặc chưa hoạt động.',
  AI_INVALID_ORDER: 'Thứ tự chặng đã thay đổi ở nơi khác. Tải lại plan rồi thử lại.',
  AI_NO_COUPLE: 'Bạn chưa có Couple nên không tạo plan chung được.',
  // Tài khoản
  ACC_PENDING_PAYMENT: 'Bạn còn một thanh toán gói đang chờ xử lý. Chờ thanh toán xong rồi thử lại.',
  ACC_SHOP_HAS_UPCOMING_BOOKINGS: 'Quán còn đơn đặt chỗ của khách sắp tới, chưa thực hiện được.',
  ACC_POLICY_VERSION_MISMATCH: 'Chính sách vừa có phiên bản mới. Tải lại trang để xem và đồng ý.',
  // Bảng tin
  SOC_INVALID_CURSOR: 'Không tải thêm được bài. Tải lại bảng tin.'
};

export function errorText(err: unknown, fallback = 'Đã có lỗi xảy ra. Vui lòng thử lại.'): string {
  if (err instanceof ApiError) {
    const byCode = err.errorCode ? MESSAGES[err.errorCode] : undefined;
    if (byCode) return byCode;
    // Lỗi kiểm dữ liệu: câu của từng trường (tiếng Việt từ máy chủ).
    if (err.message && !/^[A-Z_0-9]+$/.test(err.message)) return err.message;
    return fallback;
  }
  if (err instanceof Error && err.message && !/^[A-Z_0-9]+$/.test(err.message)) return err.message;
  return fallback;
}

export function errorCode(err: unknown): string | undefined {
  return err instanceof ApiError ? err.errorCode : undefined;
}
