import React, { useEffect, useRef, useState } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import type { Restaurant } from '../../types';
import type { MapBounds } from '../../services/placeApi';
import { addOsmAttribution, ESRI_TILES_ATTRIBUTION, HOT_TILES_ATTRIBUTION } from '../map/attribution';

interface PlaceMapProps {
  places: Restaurant[];
  selectedId?: string | null;
  onSelect?: (id: string) => void;
  /** Báo khung bản đồ sau khi người dùng kéo hoặc phóng to (để "Tìm trong khu vực này"). */
  onMoveEnd?: (bounds: MapBounds) => void;
  /** Lần đầu có dữ liệu thì canh cho thấy hết các quán. */
  fitOnFirstData?: boolean;
  height?: string;
  zoom?: number;
}

const HCM: L.LatLngTuple = [10.7769, 106.7009];

/**
 * Bản đồ địa điểm (UC-PLC-01). Cùng nguồn ô bản đồ với ItineraryMap (Esri, dự phòng OSM HOT; CSP đã cho phép).
 * Marker là circleMarker (SVG), popup dựng bằng DOM với textContent: không cần ảnh marker, không chèn HTML từ dữ liệu quán.
 */
export const PlaceMap: React.FC<PlaceMapProps> = ({
  places,
  selectedId,
  onSelect,
  onMoveEnd,
  fitOnFirstData = true,
  height = '100%',
  zoom = 13
}) => {
  const containerRef = useRef<HTMLDivElement>(null);
  const mapRef = useRef<L.Map | null>(null);
  const layerRef = useRef<L.LayerGroup | null>(null);
  const fittedRef = useRef(false);
  const userMovedRef = useRef(false);
  const onMoveEndRef = useRef(onMoveEnd);
  const onSelectRef = useRef(onSelect);
  const [tileError, setTileError] = useState(false);

  onMoveEndRef.current = onMoveEnd;
  onSelectRef.current = onSelect;

  useEffect(() => {
    if (!containerRef.current || mapRef.current) return;
    const map = L.map(containerRef.current, { center: HCM, zoom, zoomControl: true });
    addOsmAttribution(map);

    let fellBack = false;
    const primary = L.tileLayer(
      'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}',
      { attribution: ESRI_TILES_ATTRIBUTION, maxZoom: 19 }
    );
    primary.on('tileerror', () => {
      if (fellBack) return;
      fellBack = true;
      map.removeLayer(primary);
      const fallback = L.tileLayer('https://{s}.tile.openstreetmap.fr/hot/{z}/{x}/{y}.png', {
        attribution: HOT_TILES_ATTRIBUTION,
        maxZoom: 19,
        subdomains: ['a', 'b', 'c']
      });
      fallback.on('tileerror', () => setTileError(true));
      fallback.addTo(map);
    });
    primary.addTo(map);

    layerRef.current = L.layerGroup().addTo(map);
    // Chỉ báo khung khi chính người dùng kéo, phóng to (không báo khi code tự canh bản đồ).
    map.on('dragstart zoomstart', () => (userMovedRef.current = true));
    map.on('moveend', () => {
      if (!userMovedRef.current) return;
      userMovedRef.current = false;
      const b = map.getBounds();
      onMoveEndRef.current?.({ minLat: b.getSouth(), maxLat: b.getNorth(), minLng: b.getWest(), maxLng: b.getEast() });
    });
    mapRef.current = map;

    const resize = () => map.invalidateSize();
    const timers = [100, 400].map((ms) => setTimeout(resize, ms));
    window.addEventListener('resize', resize);
    return () => {
      timers.forEach(clearTimeout);
      window.removeEventListener('resize', resize);
      map.remove();
      mapRef.current = null;
    };
  }, [zoom]);

  useEffect(() => {
    const map = mapRef.current;
    const layer = layerRef.current;
    if (!map || !layer) return;
    layer.clearLayers();

    const valid = places.filter((p) => Number.isFinite(p.latitude) && Number.isFinite(p.longitude));
    for (const p of valid) {
      const selected = p.id === selectedId;
      const marker = L.circleMarker([p.latitude, p.longitude], {
        radius: selected ? 11 : 8,
        color: '#FFFFFF',
        weight: 2,
        fillColor: selected ? '#4D1F22' : '#B83E4D',
        fillOpacity: 0.95
      });
      const popup = document.createElement('div');
      const name = document.createElement('strong');
      name.textContent = p.name;
      const meta = document.createElement('div');
      meta.textContent = `${p.category} · ${p.price_text}`;
      popup.append(name, meta);
      marker.bindPopup(popup);
      marker.on('click', () => onSelectRef.current?.(p.id));
      marker.addTo(layer);
      if (selected) marker.openPopup();
    }

    if (valid.length > 0 && fitOnFirstData && !fittedRef.current) {
      fittedRef.current = true;
      if (valid.length === 1) map.setView([valid[0].latitude, valid[0].longitude], 16);
      else map.fitBounds(L.latLngBounds(valid.map((p) => [p.latitude, p.longitude] as L.LatLngTuple)), { padding: [30, 30] });
    }
  }, [places, selectedId, fitOnFirstData]);

  return (
    <div className="relative w-full h-full">
      <div ref={containerRef} role="region" aria-label="Bản đồ địa điểm" className="w-full z-0" style={{ height }} />
      {tileError && (
        <div className="absolute inset-x-3 top-3 z-[400] bg-white/95 border border-[#EBDAD7] rounded-lg text-xs text-[#7A5E61] px-3 py-2">
          Không tải được nền bản đồ. Danh sách quán vẫn dùng được.
        </div>
      )}
    </div>
  );
};
