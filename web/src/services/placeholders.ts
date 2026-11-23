/**
 * Ảnh minh họa cho quán chưa có ảnh thật (dữ liệu v5 không có ảnh: import "ảnh: 0"). Quán có ảnh thật (place_images) luôn dùng ảnh thật.
 *
 * - Nhà hàng, Cà phê, Bánh & tráng miệng, Trà sữa: 3 ảnh Unsplash mỗi danh mục (src/data/placeholder-photos.json, chọn bằng
 *   scripts/fetch-placeholders.mjs). Theo Unsplash API Guidelines: hotlink từ images.unsplash.com (không lưu ảnh vào repo) và ghi công
 *   "Ảnh: <tác giả> / Unsplash" có link tới hồ sơ tác giả và Unsplash (utm_source=lovespot&utm_medium=referral).
 * - Danh mục khác: ảnh minh họa của nhóm (public/picture/placeholders/, nguồn trong SOURCES.md).
 * Chọn theo hash của id quán: cùng một quán luôn cùng một ảnh, các quán khác nhau phân tán đều giữa các ảnh.
 * Đây là ảnh MINH HỌA, không phải ảnh của quán: alt và ghi chú "Ảnh minh họa" nói rõ.
 */
import photos from '../data/placeholder-photos.json';

/** Ghi công ảnh Unsplash. */
export interface PhotoCredit {
  author: string;
  /** Hồ sơ tác giả trên Unsplash, đã có utm. */
  authorUrl: string;
  /** Trang ảnh trên Unsplash, đã có utm. */
  photoUrl: string;
  /** https://unsplash.com/ kèm utm. */
  sourceUrl: string;
}

export interface Placeholder {
  src: string;
  credit?: PhotoCredit;
}

/** Ảnh minh họa của nhóm cho danh mục không có ảnh Unsplash. */
export const DEFAULT_PLACEHOLDER = '/picture/placeholders/minh-hoa-mat-tien.webp';

/** Chú thích ngắn. */
export const PLACEHOLDER_NOTE = 'Ảnh minh họa';

interface PhotoEntry {
  id: string;
  url: string;
  author: string;
  author_url: string;
  photo_url: string;
}

const BY_CATEGORY: Record<string, readonly Placeholder[]> = Object.fromEntries(
  Object.entries(photos.categories as Record<string, PhotoEntry[]>).map(([category, list]) => [
    category,
    list.map((p) => ({
      src: p.url,
      credit: { author: p.author, authorUrl: p.author_url, photoUrl: p.photo_url, sourceUrl: photos.unsplash_url }
    }))
  ])
);

const KNOWN = new Map<string, Placeholder>([
  [DEFAULT_PLACEHOLDER, { src: DEFAULT_PLACEHOLDER }],
  ...Object.values(BY_CATEGORY).flatMap((list) => list.map((p) => [p.src, p] as [string, Placeholder]))
]);

/** FNV-1a 32 bit: ổn định giữa các lần tải trang, phân tán đều với id dạng UUID. */
export function hashId(id: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < id.length; i++) {
    h ^= id.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

/** Ảnh minh họa (kèm ghi công nếu là ảnh Unsplash) cho quán: theo danh mục, cố định theo id quán. */
export function placeholderFor(placeId: string, category?: string | null): Placeholder {
  const list = category ? BY_CATEGORY[category] : undefined;
  return list && list.length > 0 ? list[hashId(placeId) % list.length] : { src: DEFAULT_PLACEHOLDER };
}

export const placeholderImage = (placeId: string, category?: string | null): string => placeholderFor(placeId, category).src;

/** Ảnh này là một trong các ảnh minh họa ở trên (không phải ảnh thật của quán); rỗng cũng coi là chưa có ảnh. */
export function isPlaceholderImage(src: string | null | undefined): boolean {
  return !src || KNOWN.has(src);
}

/** Ghi công của một ảnh minh họa (undefined với ảnh của nhóm hoặc ảnh thật). */
export const creditOf = (src: string | null | undefined): PhotoCredit | undefined => (src ? KNOWN.get(src)?.credit : undefined);

/** alt cho ảnh minh họa: nói rõ là ảnh minh họa, không phải ảnh của quán. */
export function placeholderAlt(placeName: string, category?: string | null): string {
  return `Ảnh minh họa${category ? ` cho danh mục ${category}` : ''}, không phải ảnh thật của ${placeName}`;
}
