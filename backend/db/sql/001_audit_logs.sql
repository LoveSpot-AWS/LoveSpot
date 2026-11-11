-- Nhật ký chung cho mọi lịch sử thay đổi và xóa (BR-ADM-02 .. BR-ADM-04, BR-ADM-10).
-- Docker Compose chạy file này khi tạo cơ sở dữ liệu lần đầu. Trên AWS, chạy một lần trước migration đầu tiên.
-- File chạy lại được nhiều lần (IF NOT EXISTS, CREATE OR REPLACE); chạy lại để cập nhật hàm trigger.

CREATE TABLE IF NOT EXISTS audit_logs (
    id                   bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    table_name           text        NOT NULL,
    -- Khóa của dòng bị thay đổi, dạng chuỗi (BR-ADM-02, ERD bản 12):
    -- khóa đơn uuid hoặc số ghi nguyên dạng chuỗi (system_settings ghi key, categories ghi "5");
    -- khóa ghép ghi JSON các cột khóa theo thứ tự khai báo khóa chính, ví dụ {"user_id":"…","place_id":"…"}.
    record_id            text,
    action               text        NOT NULL CHECK (action IN ('insert', 'update', 'delete', 'restore')),
    old_data             jsonb,
    new_data             jsonb,
    actor_type           text        NOT NULL CHECK (actor_type IN ('user', 'system', 'payment_gateway', 'import', 'ai')),
    actor_id             uuid,
    restored_from_log_id bigint,
    reason               text,
    created_at           timestamptz NOT NULL DEFAULT now()
    -- Cố ý không có khóa ngoại nào: nhật ký phải tồn tại sau khi dữ liệu gốc bị xóa.
);

-- Cơ sở dữ liệu tạo trước ERD bản 12 có record_id kiểu uuid: đổi sang text, giữ nguyên giá trị.
-- Chỉ đổi kiểu cột, không sửa nội dung dòng nào, nên không trái BR-ADM-04.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_name = 'audit_logs' AND column_name = 'record_id' AND data_type = 'uuid'
    ) THEN
        ALTER TABLE audit_logs ALTER COLUMN record_id TYPE text USING record_id::text;
    END IF;
END;
$$;

CREATE INDEX IF NOT EXISTS ix_audit_logs_record ON audit_logs (table_name, record_id);
CREATE INDEX IF NOT EXISTS ix_audit_logs_actor ON audit_logs (actor_id);
CREATE INDEX IF NOT EXISTS ix_audit_logs_created_at ON audit_logs (created_at);

-- BR-ADM-04: chỉ ghi thêm, không ai sửa hay xóa, kể cả Admin.
CREATE OR REPLACE FUNCTION audit_logs_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'audit_logs chỉ được ghi thêm (BR-ADM-04)';
END;
$$;

DROP TRIGGER IF EXISTS audit_logs_no_update_delete ON audit_logs;
CREATE TRIGGER audit_logs_no_update_delete
    BEFORE UPDATE OR DELETE ON audit_logs
    FOR EACH ROW EXECUTE FUNCTION audit_logs_append_only();

-- Khóa của một dòng, đọc từ khóa chính của bảng (không giả định cột "id").
-- Một cột: giá trị dạng chuỗi. Nhiều cột: JSON {"cot":"giá trị",...} theo thứ tự khai báo khóa chính.
-- Bảng không có khóa chính: NULL.
CREATE OR REPLACE FUNCTION lovespot_audit_record_id(rel regclass, row_data jsonb) RETURNS text
LANGUAGE sql STABLE AS $$
    WITH key_cols AS (
        SELECT a.attname::text AS col, k.ord
        FROM pg_index i
        CROSS JOIN LATERAL unnest(i.indkey::int2[]) WITH ORDINALITY AS k(attnum, ord)
        JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = k.attnum
        WHERE i.indrelid = rel AND i.indisprimary
    )
    SELECT CASE
        WHEN count(*) = 0 THEN NULL
        WHEN count(*) = 1 THEN max(row_data ->> col)
        ELSE '{' || string_agg(to_json(col)::text || ':' || to_json(row_data ->> col)::text, ',' ORDER BY ord) || '}'
    END
    FROM key_cols;
$$;

-- Trigger ghi nhật ký. Người thay đổi lấy từ biến cục bộ của transaction mà API đặt
-- (AuditActorInterceptor): lovespot.actor_type, lovespot.actor_id. Thiếu thì coi là 'system'.
-- lovespot.reason (nếu có) là lý do của thao tác, ví dụ Admin xác nhận hoàn tiền (BR-AI-13).
-- Gắn được cho mọi bảng có khóa chính: khóa uuid, khóa số, khóa chuỗi hay khóa ghép.
CREATE OR REPLACE FUNCTION lovespot_audit() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    old_j   jsonb;
    new_j   jsonb;
    actor_t text := NULLIF(current_setting('lovespot.actor_type', true), '');
    actor_i text := NULLIF(current_setting('lovespot.actor_id', true), '');
    reason_t text := NULLIF(current_setting('lovespot.reason', true), '');
    -- Khôi phục từ nhật ký (UC-ADM-04, BR-ADM-06): RestoreService đặt lovespot.restored_from_log_id trong transaction,
    -- thay đổi được ghi là action = restore kèm dòng nhật ký gốc.
    restored_from bigint := NULLIF(current_setting('lovespot.restored_from_log_id', true), '')::bigint;
BEGIN
    -- BR-ADM-04: mật khẩu không bao giờ vào nhật ký. Mật khẩu do Cognito giữ, users không có cột này;
    -- vẫn loại password_hash để phòng bảng nào sau này lỡ thêm.
    IF TG_OP IN ('UPDATE', 'DELETE') THEN
        old_j := to_jsonb(OLD) - 'password_hash';
    END IF;
    IF TG_OP IN ('INSERT', 'UPDATE') THEN
        new_j := to_jsonb(NEW) - 'password_hash';
    END IF;

    -- Không ghi khi dữ liệu không đổi (UPDATE không làm thay đổi cột nào).
    IF TG_OP = 'UPDATE' AND old_j = new_j THEN
        RETURN NEW;
    END IF;

    INSERT INTO audit_logs (table_name, record_id, action, old_data, new_data, actor_type, actor_id, restored_from_log_id, reason)
    VALUES (
        TG_TABLE_NAME,
        lovespot_audit_record_id(TG_RELID, COALESCE(new_j, old_j)),
        CASE WHEN restored_from IS NULL THEN lower(TG_OP) ELSE 'restore' END,
        old_j,
        new_j,
        COALESCE(actor_t, 'system'),
        actor_i::uuid,
        restored_from,
        reason_t
    );

    RETURN COALESCE(NEW, OLD);
END;
$$;

-- Bật nhật ký cho một bảng: SELECT lovespot_enable_audit('users');
CREATE OR REPLACE FUNCTION lovespot_enable_audit(target regclass) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    trigger_name text := 'audit_' || replace(target::text, '.', '_');
BEGIN
    EXECUTE format('DROP TRIGGER IF EXISTS %I ON %s', trigger_name, target);
    EXECUTE format(
        'CREATE TRIGGER %I AFTER INSERT OR UPDATE OR DELETE ON %s FOR EACH ROW EXECUTE FUNCTION lovespot_audit()',
        trigger_name, target);
END;
$$;
