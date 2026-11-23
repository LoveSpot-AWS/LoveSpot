import React from 'react';
import { ArrowLeft } from 'lucide-react';

/**
 * Điều khoản sử dụng và chính sách dữ liệu, phiên bản staging-1 (BR-ACC-02). Đường dẫn #chinh-sach, xem được khi chưa đăng nhập,
 * khi đang hoàn tất hồ sơ hoặc đồng ý chính sách, và khi tài khoản bị khóa. Chữ chép NGUYÊN VĂN từ docs/policy/chinh-sach-staging-1.md
 * (e2e policy.spec.ts so từng dòng); chỉ đổi markdown thành thẻ. Đổi nội dung: sửa file .md, chép lại vào đây, tăng phiên bản
 * accounts.policy_version để người dùng đồng ý lại (BR-ADM-15).
 */

const DATA_ROWS: [string, string, string][] = [
  [
    'Tài khoản',
    'Email, mật khẩu (do Amazon Cognito lưu và mã hóa, Lovespot không thấy mật khẩu)',
    'Đăng nhập, gửi mã xác thực'
  ],
  [
    'Hồ sơ',
    'Họ tên, ngày sinh, giới tính, giới tính muốn tìm, sở thích, ảnh đại diện, giới thiệu',
    'Hiển thị hồ sơ, ghép đôi, gợi ý địa điểm phù hợp'
  ],
  [
    'Nội dung bạn tạo',
    'Bài viết, bình luận, tin nhắn, lịch trình hẹn hò, địa điểm đã lưu, đơn đặt chỗ',
    'Cung cấp các tính năng tương ứng'
  ],
  [
    'Yêu cầu gợi ý AI',
    'Khu vực, ngân sách, ghi chú bạn nhập, kết quả gợi ý',
    'Tạo gợi ý, chống spam, thống kê chất lượng gợi ý'
  ],
  [
    'Kỹ thuật',
    'Mã băm của địa chỉ IP (không lưu IP gốc), thời điểm truy cập, nhật ký thay đổi dữ liệu',
    'Chống lạm dụng, bảo mật, khắc phục sự cố'
  ]
];

const H2 = 'font-sans font-bold text-base sm:text-lg text-[#4D1F22] mt-8 mb-3';
const UL = 'list-disc pl-5 space-y-1.5';
const P = 'leading-relaxed';

interface PolicyPageProps {
  /** Nút quay lại (về trang trước hoặc trang chủ). */
  onBack: () => void;
}

export const PolicyPage: React.FC<PolicyPageProps> = ({ onBack }) => {
  return (
    <div className="bg-[#FFF9F7] min-h-screen">
      {/* pt-24, sm:pt-28: chừa chỗ cho thanh điều hướng cố định (như PlacesPage, LoveCornerPage). */}
      <article className="max-w-[820px] mx-auto px-4 sm:px-6 pt-24 sm:pt-28 pb-14 text-sm text-[#30282A]" data-testid="policy-page">
        <button
          type="button"
          onClick={onBack}
          className="inline-flex items-center gap-1.5 text-xs font-semibold text-[#B83E4D] hover:underline cursor-pointer mb-6"
        >
          <ArrowLeft className="w-3.5 h-3.5" /> Quay lại
        </button>

        <h1 className="font-sans font-bold text-xl sm:text-2xl text-[#4D1F22] leading-snug mb-2">
          Điều khoản sử dụng và Chính sách dữ liệu – Lovespot (bản thử nghiệm)
        </h1>
        <p className="text-xs text-[#7A5E61] mb-5">Phiên bản: staging-1 · Áp dụng từ: 23/11/2026</p>

        <p className={P}>
          Lovespot là dự án học tập của một nhóm sinh viên, đang chạy thử nghiệm. Dịch vụ miễn phí, có thể thay đổi hoặc dừng bất cứ lúc
          nào, và dữ liệu thử nghiệm có thể bị xóa khi hệ thống được làm mới. Vui lòng không dùng Lovespot cho việc quan trọng.
        </p>

        <h2 className={H2}>1. Ai được dùng</h2>
        <ul className={UL}>
          <li>Bạn phải từ đủ 18 tuổi trở lên mới được đăng ký tài khoản.</li>
          <li>Mỗi người chỉ dùng một tài khoản, thông tin đăng ký phải là của chính bạn.</li>
        </ul>

        <h2 className={H2}>2. Dữ liệu chúng tôi thu thập</h2>
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs sm:text-sm border border-[#EBDAD7]">
            <thead className="bg-[#F9EEEB] text-[#4D1F22]">
              <tr>
                <th className="p-2 border border-[#EBDAD7]">Nhóm dữ liệu</th>
                <th className="p-2 border border-[#EBDAD7]">Ví dụ</th>
                <th className="p-2 border border-[#EBDAD7]">Dùng để</th>
              </tr>
            </thead>
            <tbody>
              {DATA_ROWS.map(([group, example, purpose]) => (
                <tr key={group} className="align-top">
                  <td className="p-2 border border-[#EBDAD7] font-semibold">{group}</td>
                  <td className="p-2 border border-[#EBDAD7]">{example}</td>
                  <td className="p-2 border border-[#EBDAD7]">{purpose}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className={`${P} mt-3`}>
          Góc Tình Yêu (Tarot, Thần số học) tính toán ngay trên trình duyệt của bạn: tên và ngày sinh nhập vào đó không được gửi lên máy
          chủ và không được lưu. Kết quả chỉ mang tính giải trí.
        </p>

        <h2 className={H2}>3. Bên thứ ba xử lý dữ liệu</h2>
        <ul className={UL}>
          <li>
            <strong>Amazon Web Services</strong> (khu vực Singapore): lưu trữ hệ thống, cơ sở dữ liệu và tài khoản đăng nhập (Amazon
            Cognito).
          </li>
          <li>
            <strong>OpenRouter</strong> và nhà cung cấp mô hình ngôn ngữ: nhận yêu cầu gợi ý gồm khu vực, ngân sách, sở thích, ghi chú bạn
            nhập và danh sách quán ứng viên. Lovespot không gửi tên, email hay ngày sinh của bạn. Một số mô hình miễn phí có thể lưu yêu
            cầu để cải thiện mô hình, vì vậy <strong>đừng nhập thông tin cá nhân vào ô ghi chú khi dùng gợi ý AI</strong>.
          </li>
          <li>Dữ liệu bản đồ © OpenStreetMap contributors.</li>
        </ul>
        <p className={`${P} mt-3`}>Lovespot không bán dữ liệu của bạn và không dùng dữ liệu cho quảng cáo.</p>

        <h2 className={H2}>4. Ai thấy được thông tin của bạn</h2>
        <ul className={UL}>
          <li>Người dùng khác thấy hồ sơ công khai, bài viết và bình luận của bạn; người bạn đã chặn sẽ không thấy bạn.</li>
          <li>
            Tin nhắn chỉ hai bên trong cuộc trò chuyện thấy được. Nhân viên kiểm duyệt chỉ xem tin nhắn khi có báo cáo vi phạm liên quan.
          </li>
          <li>Quán (Shop) chỉ thấy thông tin cần cho đơn đặt chỗ của bạn tại quán đó.</li>
        </ul>

        <h2 className={H2}>5. Quyền của bạn</h2>
        <ul className={UL}>
          <li>Xem và sửa thông tin hồ sơ bất cứ lúc nào.</li>
          <li>
            Rút lại đồng ý với chính sách này: tài khoản sẽ không dùng được các tính năng cần dữ liệu cá nhân cho đến khi bạn đồng ý lại.
          </li>
          <li>
            Tự khóa tài khoản, hoặc xóa tài khoản. Khi xóa, thông tin cá nhân được ẩn danh hóa và nội dung của bạn bị gỡ; một số dữ liệu
            được giữ lại trong thời hạn cần thiết khi pháp luật yêu cầu hoặc để xử lý khiếu nại, như nhật ký thay đổi dữ liệu.
          </li>
          <li>Khi Lovespot thay đổi chính sách này, bạn sẽ được yêu cầu đọc và đồng ý lại.</li>
        </ul>

        <h2 className={H2}>6. Quy tắc cộng đồng</h2>
        <ul className={UL}>
          <li>
            Không đăng nội dung vi phạm pháp luật, quấy rối, lừa đảo, giả mạo người khác hoặc chia sẻ thông tin riêng tư của người khác.
          </li>
          <li>Vi phạm có thể bị cảnh cáo, khóa tạm thời hoặc khóa vĩnh viễn; bạn có thể gửi kháng nghị trong ứng dụng.</li>
        </ul>

        <h2 className={H2}>7. Bảo mật và lưu trữ</h2>
        <p className={P}>
          Kết nối luôn dùng HTTPS. Mật khẩu do Amazon Cognito quản lý. Dữ liệu được sao lưu định kỳ. Vì đây là bản thử nghiệm, chúng tôi
          không cam kết thời gian hoạt động liên tục.
        </p>
        <p className={`${P} mt-3`}>
          Lovespot cố gắng xử lý dữ liệu theo Luật Bảo vệ dữ liệu cá nhân 2025 và các văn bản hướng dẫn. Đây là dự án học tập, chưa phải
          dịch vụ thương mại.
        </p>

        <h2 className={H2}>8. Liên hệ</h2>
        <p className={P}>Câu hỏi về dữ liệu hoặc yêu cầu xóa dữ liệu: gửi email tới {'<EMAIL_LIEN_HE>'}.</p>
      </article>
    </div>
  );
};
