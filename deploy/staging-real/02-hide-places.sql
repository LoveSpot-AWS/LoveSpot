-- Staging chạy thật (docs/deploy-staging.md mục 12, bước 8): ẩn các quán đang ẩn ở database dev mà gói dữ liệu v5 vẫn có.
-- Gói v5 đã loại sẵn 6 quán (data/exclude-venues.json: Foody HCM và 5 quán sai tọa độ), nên chúng không được nạp, không cần ẩn.
-- Còn 4 quán Quận 2 có tọa độ ở Quận 1 (README mục dữ liệu, TODO.md): ẩn như Staff ẩn quán (BR-PLC-16: status hidden, lưu lý do
-- vào reject_reason). Database mới chưa có Shop nào nên không có thông báo place_hidden phải gửi. Chạy lại được.
--   ... exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 < deploy/staging-real/02-hide-places.sql
BEGIN;
SELECT set_config('lovespot.actor_type', 'import', true) AS audit_actor,
       set_config('lovespot.reason', 'Tọa độ sai: địa chỉ Quận 2, tọa độ ở Quận 1 (deploy/staging-real/02-hide-places.sql)', true) AS audit_reason \gset

UPDATE places
SET status = 'hidden', reject_reason = 'Tọa độ sai: địa chỉ Quận 2, tọa độ ở Quận 1', updated_at = now()
WHERE external_id IN ('prod_r_28c98843b807', 'prod_r_5355560380a0', 'prod_r_757ecb714966', 'prod_r_61c9171f634e')
  AND status = 'active';
COMMIT;

-- Mong đợi: đúng 4 dòng, đều hidden; 6 quán đã loại khỏi gói không có dòng nào.
SELECT external_id, status, name FROM places
WHERE external_id IN ('prod_r_28c98843b807', 'prod_r_5355560380a0', 'prod_r_757ecb714966', 'prod_r_61c9171f634e',
                      'prod_r_721119cc3541', 'prod_r_11e530115ea7', 'prod_r_36952e7df204', 'prod_r_6bb59fe83ef1',
                      'prod_r_a94e452424e0', 'prod_r_b82885efa999')
ORDER BY external_id;
