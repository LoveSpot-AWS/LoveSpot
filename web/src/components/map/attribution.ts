import type L from 'leaflet';

/**
 * Ghi nguồn ở góc bản đồ. BR-PLC-22: địa điểm nhập từ OpenStreetMap phải ghi "© OpenStreetMap contributors" (giấy phép ODbL) ở góc
 * bản đồ. Dòng này gắn cố định vào bản đồ, không theo lớp ô bản đồ: đổi nguồn ô (Esri sang OSM HOT) vẫn còn.
 */
const link = (href: string, text: string) => `<a href="${href}" target="_blank" rel="noopener noreferrer">${text}</a>`;

/** Trang bản quyền, giấy phép ODbL của OpenStreetMap. */
export const OSM_COPYRIGHT_URL = 'https://www.openstreetmap.org/copyright';

/** Giá trị data_provider của quán nhập từ OpenStreetMap (places.data_provider, ERD bản 14). */
export const OSM_DATA_PROVIDER = 'osm';

export const OSM_ATTRIBUTION = `&copy; ${link(OSM_COPYRIGHT_URL, 'OpenStreetMap')} contributors`;
export const ESRI_TILES_ATTRIBUTION = `Tiles &copy; ${link('https://www.esri.com', 'Esri')}`;
export const HOT_TILES_ATTRIBUTION = `Tiles &copy; ${link('https://www.hotosm.org/', 'HOT')}`;

/** Bỏ tiền tố "Leaflet" và thêm dòng ghi nguồn OpenStreetMap. Gọi ngay sau L.map(). */
export function addOsmAttribution(map: L.Map): void {
  map.attributionControl?.setPrefix(false);
  map.attributionControl?.addAttribution(OSM_ATTRIBUTION);
}
