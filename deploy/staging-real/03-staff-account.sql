-- Staging chạy thật (docs/deploy-staging.md mục 12, bước 9): tạo dòng users cho Admin hoặc Staff thật, rồi chạy
-- scripts/link-cognito-user.sh <email> để tạo tài khoản Cognito (Cognito gửi mật khẩu tạm tới email) và ghi cognito_sub.
-- cognito_sub tạm là "pending:<email>" (cột bắt buộc, unique); script liên kết ghi đè bằng sub thật.
-- Admin, Staff không cần đồng ý chính sách như Member (giống staging_seed.sql). Đã có email đó thì không làm gì.
-- Biến psql bắt buộc: email, full_name, role (admin hoặc staff).
--   ... exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 \
--       -v email='ten@vi-du.vn' -v full_name='Họ Tên' -v role=admin < deploy/staging-real/03-staff-account.sql
\if :{?email}
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: thiếu -v email=...'; END $$;
\endif
\if :{?full_name}
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: thiếu -v full_name=...'; END $$;
\endif
\if :{?role}
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: thiếu -v role=admin hoặc -v role=staff'; END $$;
\endif
SELECT :'role' IN ('admin', 'staff') AS role_ok \gset
\if :role_ok
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: role phải là admin hoặc staff'; END $$;
\endif

BEGIN;
SELECT set_config('lovespot.actor_type', 'import', true) AS audit_actor,
       set_config('lovespot.reason', 'Tạo tài khoản ' || :'role' || ' (deploy/staging-real/03-staff-account.sql)', true) AS audit_reason \gset

-- Email viết thường như khi đăng nhập.
INSERT INTO users (id, cognito_sub, email, email_verified_at, full_name, role, status, created_at)
SELECT gen_random_uuid(), 'pending:' || lower(:'email'), lower(:'email'), now(), :'full_name', :'role', 'active', now()
WHERE NOT EXISTS (SELECT 1 FROM users WHERE email = lower(:'email'));
COMMIT;

SELECT email, role, status, cognito_sub FROM users WHERE email = lower(:'email');
