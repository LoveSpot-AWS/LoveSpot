-- Staging chạy thật (docs/deploy-staging.md mục 12, bước 7): tham số và sở thích mà database sạch chưa có.
-- Trước đây staging_seed.sql tạo các dòng này cùng dữ liệu thử; staging chạy thật không chạy seed (SEED_STAGING=false).
-- Chạy lại được (ON CONFLICT DO NOTHING). Biến psql bắt buộc: policy_version, policy_url.
--   ... exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 \
--       -v policy_version='<phiên bản>' -v policy_url='<URL văn bản chính sách>' < deploy/staging-real/01-settings.sql
\if :{?policy_version}
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: thiếu -v policy_version=...'; END $$;
\endif
\if :{?policy_url}
\else
  DO $$ BEGIN RAISE EXCEPTION 'LỖI: thiếu -v policy_url=...'; END $$;
\endif

BEGIN;
-- Nhật ký ghi người thực hiện là script nạp dữ liệu (BR-ADM-03).
SELECT set_config('lovespot.actor_type', 'import', true) AS audit_actor,
       set_config('lovespot.reason', 'Staging chạy thật: tham số, sở thích (deploy/staging-real/01-settings.sql)', true) AS audit_reason \gset

-- BR-ACC-02: phiên bản và URL điều khoản, chính sách dữ liệu hiện hành. Thiếu thì hoàn tất hồ sơ trả SYS_SETTING_MISSING.
-- Đổi về sau: PUT /api/admin/settings/accounts.policy_version (Member phải đồng ý lại, BR-ADM-15).
INSERT INTO system_settings (key, value, description, updated_at) VALUES
  ('accounts.policy_version', to_jsonb(:'policy_version'::text), 'Phiên bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02)', now()),
  ('accounts.policy_url', to_jsonb(:'policy_url'::text), 'URL văn bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02)', now())
ON CONFLICT (key) DO NOTHING;

-- Sở thích để Member chọn khi hoàn tất hồ sơ. Tên trùng đúng tên đang dùng để khớp được (đếm trên dữ liệu v5, 23/11/2026):
--   backend chọn ứng viên: tên viết thường TRÙNG tên tag hoặc danh mục của quán (AiPlansRepository);
--   AI_service xếp hạng: tên viết thường NẰM TRONG category + cuisine + tags của venues_master.csv (ranking/topsis.py).
--   Cà phê, Bánh & tráng miệng: danh mục (938, 268 quán; AI_service ghi danh mục bằng tiếng Anh nên không khớp phía đó).
--   Món Việt, Món Hàn, Món Nhật, Pizza, Trà sữa: tag món ăn (backend 414, 25, 18, 1, 4 quán; AI_service 414, 25, 18, 51, 0).
--   Lãng mạn, View đẹp, Yên tĩnh, Riêng tư: tag không khí của AI_service (268, 263, 248, 252 quán); bộ nạp chỉ giữ tag món ăn
--   nên backend không có các tag này, chỉ AI_service dùng được.
-- Không dùng tên không khớp quán nào: Ẩm thực, Âm nhạc, Xem phim (danh sách dev), nhạc sống, rooftop, đồ ăn đường phố, bánh ngọt.
INSERT INTO tags (name, type, created_at) VALUES
  ('Cà phê', 'interest', now()), ('Bánh & tráng miệng', 'interest', now()), ('Trà sữa', 'interest', now()),
  ('Món Việt', 'interest', now()), ('Món Hàn', 'interest', now()), ('Món Nhật', 'interest', now()), ('Pizza', 'interest', now()),
  ('Lãng mạn', 'interest', now()), ('View đẹp', 'interest', now()), ('Yên tĩnh', 'interest', now()), ('Riêng tư', 'interest', now())
ON CONFLICT (type, name) DO NOTHING;
COMMIT;

SELECT key || ' = ' || (value #>> '{}') AS "tham số" FROM system_settings
WHERE key IN ('accounts.policy_version', 'accounts.policy_url') ORDER BY key;
SELECT count(*) AS "số sở thích" FROM tags WHERE type = 'interest';
