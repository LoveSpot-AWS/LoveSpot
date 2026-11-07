-- CHỈ DÙNG CHO MÁY LOCAL. Không chạy trên staging hay production.
-- Chạy sau migration và 002. Chạy lại nhiều lần được.
--
-- Tài khoản Staff, Admin để thử web quản trị. Lấy token: POST /api/dev/token {"sub":"dev-admin","email":"admin@lovespot.local"}.
-- Môi trường thật: chỉ Admin đầu tiên tạo bằng SQL; Staff do Admin tạo trên web quản trị (BR-ADM-01, module Admin).

INSERT INTO users (id, cognito_sub, email, full_name, role, status, created_at)
VALUES
    ('00000000-0000-0000-0000-000000000001', 'dev-admin', 'admin@lovespot.local', 'Dev Admin', 'admin', 'active', now()),
    ('00000000-0000-0000-0000-000000000002', 'dev-staff', 'staff@lovespot.local', 'Dev Staff', 'staff', 'active', now())
ON CONFLICT (id) DO NOTHING;

-- Phiên bản chính sách dữ liệu hiện hành (BR-ACC-02). Môi trường thật do Admin đặt (module Admin).
-- Web gửi phiên bản người dùng đã xem khi hoàn tất hồ sơ; khác giá trị này thì trả ACC_POLICY_VERSION_MISMATCH.
INSERT INTO system_settings (key, value, description, updated_at)
VALUES ('accounts.policy_version', '"dev-1"', 'Phiên bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02)', now())
ON CONFLICT (key) DO NOTHING;
