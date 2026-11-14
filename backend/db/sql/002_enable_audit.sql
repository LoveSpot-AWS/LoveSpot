-- Chạy SAU khi `dotnet ef database update` đã tạo bảng. Chạy lại nhiều lần được.
-- Thêm một dòng cho mỗi bảng nghiệp vụ mới (khóa uuid, số, chuỗi hay khóa ghép đều được).
-- BR-ADM-09: KHÔNG bật cho bảng vốn đã là nhật ký: swipes, reactions, messages, ai_requests, notifications
-- (và ai_chat_messages, cùng loại với messages).

-- Accounts
SELECT lovespot_enable_audit('users');
SELECT lovespot_enable_audit('genders');
SELECT lovespot_enable_audit('user_seeking_genders');
SELECT lovespot_enable_audit('user_interests');
SELECT lovespot_enable_audit('consents');
-- BR-ACC-19: chỉ chứa bản băm, không dữ liệu gốc.
SELECT lovespot_enable_audit('banned_identifiers');

-- Places
SELECT lovespot_enable_audit('categories');
SELECT lovespot_enable_audit('places');
SELECT lovespot_enable_audit('tags');
SELECT lovespot_enable_audit('place_tags');
SELECT lovespot_enable_audit('place_images');
SELECT lovespot_enable_audit('saved_places');
SELECT lovespot_enable_audit('shops');

-- Relationships (swipes không bật: BR-ADM-09)
SELECT lovespot_enable_audit('blocks');
SELECT lovespot_enable_audit('matches');
SELECT lovespot_enable_audit('couples');
SELECT lovespot_enable_audit('connections');
SELECT lovespot_enable_audit('follows');

-- Messaging (messages không bật: BR-ADM-09)
SELECT lovespot_enable_audit('conversations');

-- Social (reactions không bật: BR-ADM-09)
SELECT lovespot_enable_audit('posts');
SELECT lovespot_enable_audit('post_images');
SELECT lovespot_enable_audit('reaction_types');
SELECT lovespot_enable_audit('comments');
SELECT lovespot_enable_audit('saved_posts');
SELECT lovespot_enable_audit('mentions');

-- AiPlans (ai_requests không bật: BR-ADM-09)
SELECT lovespot_enable_audit('date_plans');
SELECT lovespot_enable_audit('plan_items');
-- Trợ lý chat (BR-AI-23); ai_chat_messages không bật: vốn là nhật ký như messages (BR-ADM-09)
SELECT lovespot_enable_audit('ai_chat_conversations');

-- Billing
SELECT lovespot_enable_audit('packages');
SELECT lovespot_enable_audit('subscriptions');
SELECT lovespot_enable_audit('payments');

-- Bookings
SELECT lovespot_enable_audit('bookings');

-- Moderation
SELECT lovespot_enable_audit('violation_types');
SELECT lovespot_enable_audit('reports');
SELECT lovespot_enable_audit('user_sanctions');
SELECT lovespot_enable_audit('appeals');

-- Notifications: không bật (BR-ADM-09). Gỡ trigger nếu database cũ đã bật.
DROP TRIGGER IF EXISTS audit_notifications ON notifications;

-- Admin (BR-ADM-12: mọi lần chỉnh tham số được ghi nhật ký; record_id là key)
SELECT lovespot_enable_audit('system_settings');
