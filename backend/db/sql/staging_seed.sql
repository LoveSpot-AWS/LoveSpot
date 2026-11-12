-- Dữ liệu thử cho môi trường Staging (chế độ Demo), để nhóm vào là thấy. KHÔNG chạy trên Production.
-- Chạy sau migration, 001, 002. Chạy lại nhiều lần được (id cố định, ON CONFLICT DO NOTHING).
-- Container migrate chỉ chạy file này khi SEED_STAGING=true.
--
-- Tài khoản demo (đăng nhập ở web bằng email + mã truy cập Demo__AccessCode; "sub" của token là email viết thường):
--   an.demo@lovespot.vn     Member (Nữ)
--   binh.demo@lovespot.vn   Member (Nam)
--   quan.demo@lovespot.vn   Shop đã duyệt (quán hư cấu "Quán Thử LoveSpot")
--   staff.demo@lovespot.vn  Staff
--   admin.demo@lovespot.vn  Admin
-- Địa điểm: một số quán có thật ở TP.HCM, tọa độ gần đúng, giá tham khảo; không gắn review hay Shop cho quán có thật.
-- Review mẫu chỉ viết cho quán hư cấu.

BEGIN;
-- Nhật ký ghi người thực hiện là script nạp dữ liệu (BR-ADM-03).
SELECT set_config('lovespot.actor_type', 'import', true), set_config('lovespot.reason', 'staging seed', true);

-- Tham số
INSERT INTO system_settings (key, value, description, updated_at) VALUES
  ('accounts.policy_version', '"staging-1"', 'Phiên bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02)', now()),
  ('accounts.policy_url', '"https://example.com/lovespot/policy/staging-1"', 'URL văn bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02)', now())
ON CONFLICT (key) DO NOTHING;

-- Danh mục, tag
INSERT INTO categories (name, created_at) VALUES
  ('Nhà hàng', now()), ('Cà phê', now()), ('Quán bar', now()), ('Ẩm thực đường phố', now())
ON CONFLICT (name) DO NOTHING;

INSERT INTO tags (name, type, created_at) VALUES
  ('Lãng mạn', 'place', now()), ('Yên tĩnh', 'place', now()), ('View đẹp', 'place', now()), ('Ngoài trời', 'place', now()),
  ('Cà phê', 'interest', now()), ('Ẩm thực', 'interest', now()), ('Âm nhạc', 'interest', now())
ON CONFLICT (type, name) DO NOTHING;

-- Địa điểm TP.HCM (tọa độ gần đúng)
INSERT INTO places (id, external_id, name, address, lat, lng, category_id, price_min, price_max, open_hours, source, status, source_updated_at, created_at)
SELECT v.id::uuid, v.ext, v.name, v.address, v.lat, v.lng, c.id, v.pmin, v.pmax, v.hours::jsonb, 'imported', 'active', now(), now() - (v.age || ' days')::interval
FROM (VALUES
  ('5a000000-0000-4000-8000-000000000001', 'staging-hcm-001', 'Nhà hàng Ngon', '160 Pasteur, Bến Nghé, Quận 1, TP.HCM', 10.778700, 106.698900, 'Nhà hàng', 80000, 250000, '{"daily":"07:00-22:00"}', 12),
  ('5a000000-0000-4000-8000-000000000002', 'staging-hcm-002', 'The Workshop Coffee', '27 Ngô Đức Kế, Bến Nghé, Quận 1, TP.HCM', 10.774100, 106.704700, 'Cà phê', 60000, 150000, '{"daily":"08:00-21:00"}', 11),
  ('5a000000-0000-4000-8000-000000000003', 'staging-hcm-003', 'Cộng Cà Phê Lý Tự Trọng', '26 Lý Tự Trọng, Bến Nghé, Quận 1, TP.HCM', 10.781000, 106.704600, 'Cà phê', 40000, 90000, '{"daily":"07:00-23:00"}', 10),
  ('5a000000-0000-4000-8000-000000000004', 'staging-hcm-004', 'Bánh Mì Huỳnh Hoa', '26 Lê Thị Riêng, Phạm Ngũ Lão, Quận 1, TP.HCM', 10.771000, 106.692600, 'Ẩm thực đường phố', 60000, 120000, '{"daily":"14:30-23:00"}', 9),
  ('5a000000-0000-4000-8000-000000000005', 'staging-hcm-005', 'Chill Skybar', 'Tầng 26, AB Tower, 76A Lê Lai, Quận 1, TP.HCM', 10.771300, 106.696100, 'Quán bar', 300000, 900000, '{"daily":"17:30-02:00"}', 8),
  ('5a000000-0000-4000-8000-000000000006', 'staging-hcm-006', 'Phở Hòa Pasteur', '260C Pasteur, Võ Thị Sáu, Quận 3, TP.HCM', 10.789000, 106.689600, 'Nhà hàng', 75000, 120000, '{"daily":"06:00-22:00"}', 7),
  ('5a000000-0000-4000-8000-000000000007', 'staging-hcm-007', 'Ốc Oanh', '534 Vĩnh Khánh, Phường 8, Quận 4, TP.HCM', 10.760900, 106.703000, 'Ẩm thực đường phố', 100000, 300000, '{"daily":"16:00-23:30"}', 6),
  ('5a000000-0000-4000-8000-000000000008', 'staging-hcm-008', 'The Deck Saigon', '38 Nguyễn Ư Dĩ, Thảo Điền, TP. Thủ Đức, TP.HCM', 10.806300, 106.739300, 'Nhà hàng', 400000, 1200000, '{"daily":"11:00-23:00"}', 5),
  ('5a000000-0000-4000-8000-000000000009', 'staging-hcm-009', 'Cơm Tấm Ba Ghiền', '84 Đặng Văn Ngữ, Phường 10, Phú Nhuận, TP.HCM', 10.796400, 106.670400, 'Ẩm thực đường phố', 60000, 120000, '{"daily":"07:00-21:00"}', 4),
  ('5a000000-0000-4000-8000-000000000010', 'staging-hcm-010', 'L''Usine Lê Lợi', '70B Lê Lợi, Bến Thành, Quận 1, TP.HCM', 10.773300, 106.700600, 'Cà phê', 80000, 250000, '{"daily":"07:30-22:00"}', 3),
  -- Quán hư cấu cho tài khoản Shop demo
  ('5a000000-0000-4000-8000-000000000099', 'staging-demo-shop', 'Quán Thử LoveSpot (demo)', '1 Đường Thử Nghiệm, Quận 1, TP.HCM', 10.775500, 106.701500, 'Cà phê', 50000, 150000, '{"daily":"08:00-22:00"}', 1)
) AS v(id, ext, name, address, lat, lng, category, pmin, pmax, hours, age)
JOIN categories c ON c.name = v.category
ON CONFLICT DO NOTHING;

INSERT INTO place_tags (place_id, tag_id, created_at)
SELECT p.id, t.id, now()
FROM (VALUES
  ('5a000000-0000-4000-8000-000000000005', 'View đẹp'), ('5a000000-0000-4000-8000-000000000005', 'Lãng mạn'),
  ('5a000000-0000-4000-8000-000000000008', 'Ngoài trời'), ('5a000000-0000-4000-8000-000000000008', 'Lãng mạn'),
  ('5a000000-0000-4000-8000-000000000002', 'Yên tĩnh'), ('5a000000-0000-4000-8000-000000000099', 'Yên tĩnh')
) AS v(place, tag)
JOIN places p ON p.id = v.place::uuid
JOIN tags t ON t.name = v.tag AND t.type = 'place'
ON CONFLICT DO NOTHING;

-- Tài khoản demo
INSERT INTO users (id, cognito_sub, email, email_verified_at, full_name, gender_id, birth_date, bio, role, status, created_at)
SELECT v.id::uuid, v.email, v.email, now(), v.name,
       (SELECT id FROM genders WHERE name = v.gender), v.birth::date, v.bio, v.role, 'active', now()
FROM (VALUES
  ('5b000000-0000-4000-8000-000000000001', 'an.demo@lovespot.vn', 'An (demo)', 'Nữ', '1999-03-14', 'Thích cà phê yên tĩnh và ngắm hoàng hôn.', 'member'),
  ('5b000000-0000-4000-8000-000000000002', 'binh.demo@lovespot.vn', 'Bình (demo)', 'Nam', '1997-09-02', 'Mê ẩm thực đường phố Sài Gòn.', 'member'),
  ('5b000000-0000-4000-8000-000000000003', 'quan.demo@lovespot.vn', 'Chủ quán (demo)', NULL, NULL, NULL, 'shop'),
  ('5b000000-0000-4000-8000-000000000004', 'staff.demo@lovespot.vn', 'Staff (demo)', NULL, NULL, NULL, 'staff'),
  ('5b000000-0000-4000-8000-000000000005', 'admin.demo@lovespot.vn', 'Admin (demo)', NULL, NULL, NULL, 'admin')
) AS v(id, email, name, gender, birth, bio, role)
ON CONFLICT DO NOTHING;

-- Member: giới tính muốn tìm, sở thích, gói Free; Member và Shop: đồng ý chính sách hiện hành.
INSERT INTO user_seeking_genders (user_id, gender_id, created_at)
SELECT v.u::uuid, g.id, now()
FROM (VALUES ('5b000000-0000-4000-8000-000000000001', 'Nam'), ('5b000000-0000-4000-8000-000000000002', 'Nữ')) AS v(u, gender)
JOIN genders g ON g.name = v.gender
ON CONFLICT DO NOTHING;

INSERT INTO user_interests (user_id, tag_id, created_at)
SELECT v.u::uuid, t.id, now()
FROM (VALUES ('5b000000-0000-4000-8000-000000000001', 'Cà phê'), ('5b000000-0000-4000-8000-000000000002', 'Ẩm thực')) AS v(u, tag)
JOIN tags t ON t.name = v.tag AND t.type = 'interest'
ON CONFLICT DO NOTHING;

INSERT INTO consents (id, user_id, policy_version, created_at)
SELECT v.id::uuid, v.u::uuid, (SELECT value #>> '{}' FROM system_settings WHERE key = 'accounts.policy_version'), now()
FROM (VALUES
  ('5c000000-0000-4000-8000-000000000001', '5b000000-0000-4000-8000-000000000001'),
  ('5c000000-0000-4000-8000-000000000002', '5b000000-0000-4000-8000-000000000002'),
  ('5c000000-0000-4000-8000-000000000003', '5b000000-0000-4000-8000-000000000003')
) AS v(id, u)
ON CONFLICT DO NOTHING;

INSERT INTO subscriptions (id, user_id, package_id, start_at, end_at, status, created_at)
SELECT v.id::uuid, v.u::uuid, (SELECT (value #>> '{}')::int FROM system_settings WHERE key = 'billing.free_package_id'), now(), NULL, 'active', now()
FROM (VALUES
  ('5d000000-0000-4000-8000-000000000001', '5b000000-0000-4000-8000-000000000001'),
  ('5d000000-0000-4000-8000-000000000002', '5b000000-0000-4000-8000-000000000002')
) AS v(id, u)
ON CONFLICT DO NOTHING;

-- Shop demo đã duyệt cho quán hư cấu
INSERT INTO shops (id, owner_user_id, place_id, business_name, license_no, status, deposit_required, approved_by, approved_at, created_at)
VALUES ('5e000000-0000-4000-8000-000000000001', '5b000000-0000-4000-8000-000000000003', '5a000000-0000-4000-8000-000000000099',
        'Quán Thử LoveSpot (demo)', 'DEMO-0001', 'approved', false, '5b000000-0000-4000-8000-000000000005', now(), now())
ON CONFLICT DO NOTHING;

-- Review mẫu (chỉ cho quán hư cấu) và lượt lưu, để thấy sao (BR-PLC-19) và quán nổi bật (BR-PLC-20)
INSERT INTO posts (id, user_id, place_id, post_type, content, rating, status, created_at)
VALUES
  ('5f000000-0000-4000-8000-000000000001', '5b000000-0000-4000-8000-000000000001', '5a000000-0000-4000-8000-000000000099',
   'review', 'Không gian yên tĩnh, hợp để trò chuyện. (review demo)', 5, 'visible', now() - interval '2 days'),
  ('5f000000-0000-4000-8000-000000000002', '5b000000-0000-4000-8000-000000000002', '5a000000-0000-4000-8000-000000000099',
   'review', 'Đồ uống ổn, phục vụ nhanh. (review demo)', 4, 'visible', now() - interval '1 day')
ON CONFLICT DO NOTHING;

INSERT INTO saved_places (user_id, place_id, created_at) VALUES
  ('5b000000-0000-4000-8000-000000000001', '5a000000-0000-4000-8000-000000000002', now() - interval '3 days'),
  ('5b000000-0000-4000-8000-000000000001', '5a000000-0000-4000-8000-000000000008', now() - interval '2 days'),
  ('5b000000-0000-4000-8000-000000000002', '5a000000-0000-4000-8000-000000000008', now() - interval '1 day')
ON CONFLICT DO NOTHING;

COMMIT;
