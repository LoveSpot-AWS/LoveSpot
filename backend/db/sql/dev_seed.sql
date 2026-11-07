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
