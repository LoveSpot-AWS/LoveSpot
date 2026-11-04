-- Nhật ký chung cho mọi lịch sử thay đổi và xóa (BR-ADM-02 .. BR-ADM-04, BR-ADM-10).
-- Docker Compose chạy file này khi tạo cơ sở dữ liệu lần đầu. Trên AWS, chạy một lần trước migration đầu tiên.

CREATE TABLE IF NOT EXISTS audit_logs (
    id                   bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    table_name           text        NOT NULL,
    record_id            uuid,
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

-- Trigger ghi nhật ký. Người thay đổi lấy từ biến cục bộ của transaction mà API đặt
-- (AuditActorInterceptor): lovespot.actor_type, lovespot.actor_id. Thiếu thì coi là 'system'.
-- Chỉ gắn cho bảng có khóa chính uuid tên "id".
CREATE OR REPLACE FUNCTION lovespot_audit() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    old_j   jsonb;
    new_j   jsonb;
    actor_t text := NULLIF(current_setting('lovespot.actor_type', true), '');
    actor_i text := NULLIF(current_setting('lovespot.actor_id', true), '');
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

    INSERT INTO audit_logs (table_name, record_id, action, old_data, new_data, actor_type, actor_id)
    VALUES (
        TG_TABLE_NAME,
        (COALESCE(new_j, old_j) ->> 'id')::uuid,
        lower(TG_OP),
        old_j,
        new_j,
        COALESCE(actor_t, 'system'),
        actor_i::uuid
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
