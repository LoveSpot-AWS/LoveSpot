/**
 * Ảnh chờ cho quán chưa có ảnh thật (dữ liệu v5 không có ảnh: import "ảnh: 0"). Quán có ảnh thật (place_images) luôn dùng ảnh thật.
 * Mỗi danh mục có 2–3 ảnh minh họa; chọn theo hash của id quán nên cùng một quán luôn cùng một ảnh, các quán khác nhau phân tán
 * đều giữa các ảnh. Danh mục khác dùng ảnh mặc định.
 * Ảnh là ảnh MINH HỌA, không phải ảnh của quán: alt và chú thích "Ảnh minh họa" nói rõ điều này.
 * Nguồn, giấy phép từng ảnh: public/picture/placeholders/SOURCES.md. Thay ảnh: chép file mới vào thư mục đó, sửa danh sách dưới đây.
 */

const DIR = '/picture/placeholders';

/** Ảnh mặc định (danh mục không có trong BY_CATEGORY, hoặc quán không có danh mục). */
export const DEFAULT_PLACEHOLDER = `${DIR}/minh-hoa-mat-tien.webp`;

/**
 * Tạm thời cả ba danh mục dùng chung ba ảnh cắt từ ảnh minh họa của nhóm (SOURCES.md, mục "Cần bổ sung"): khi có ảnh riêng cho
 * từng danh mục thì chỉ sửa danh sách ở đây.
 */
const BY_CATEGORY: Record<string, readonly string[]> = {
  'Nhà hàng': [`${DIR}/minh-hoa-mat-tien.webp`, `${DIR}/minh-hoa-loi-vao.webp`, `${DIR}/minh-hoa-ban-hien.webp`],
  'Cà phê': [`${DIR}/minh-hoa-ban-hien.webp`, `${DIR}/minh-hoa-mat-tien.webp`, `${DIR}/minh-hoa-loi-vao.webp`],
  'Bánh & tráng miệng': [`${DIR}/minh-hoa-loi-vao.webp`, `${DIR}/minh-hoa-ban-hien.webp`, `${DIR}/minh-hoa-mat-tien.webp`]
};

/** Chú thích ngắn hiện trên ảnh hoặc ở tooltip. */
export const PLACEHOLDER_NOTE = 'Ảnh minh họa';

/** FNV-1a 32 bit: ổn định giữa các lần tải trang, phân tán đều với id dạng UUID. */
export function hashId(id: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < id.length; i++) {
    h ^= id.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

/** Ảnh minh họa cho quán: theo danh mục, chọn cố định theo id quán. */
export function placeholderImage(placeId: string, category?: string | null): string {
  const list = (category && BY_CATEGORY[category]) || [DEFAULT_PLACEHOLDER];
  return list[hashId(placeId) % list.length];
}

/** Ảnh này là ảnh chờ (không phải ảnh thật của quán). */
export function isPlaceholderImage(src: string | null | undefined): boolean {
  return !src || src.startsWith(`${DIR}/`);
}

/** alt cho ảnh chờ: nói rõ là ảnh minh họa, không phải ảnh của quán. */
export function placeholderAlt(placeName: string, category?: string | null): string {
  return `Ảnh minh họa${category ? ` cho danh mục ${category}` : ''}, không phải ảnh thật của ${placeName}`;
}
