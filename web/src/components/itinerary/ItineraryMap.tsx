import React, { useEffect, useRef, useState } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import { MapPin, Navigation, ExternalLink, Info, Compass } from 'lucide-react';
import { ItineraryStopItem } from '../../services/recommendationApi';

interface ItineraryMapProps {
  stops: ItineraryStopItem[];
  selectedStopOrder?: number | null;
  onSelectStop?: (order: number) => void;
  googleMapsUrl?: string;
  disclaimer?: string;
  height?: string;
}

export const ItineraryMap: React.FC<ItineraryMapProps> = ({
  stops,
  selectedStopOrder,
  onSelectStop,
  googleMapsUrl,
  disclaimer,
  height = '420px',
}) => {
  const mapContainerRef = useRef<HTMLDivElement>(null);
  const mapInstanceRef = useRef<L.Map | null>(null);
  const markersRef = useRef<{ [order: number]: L.Marker }>({});
  const polylineRef = useRef<L.Polyline | null>(null);
  const [tileError, setTileError] = useState<boolean>(false);

  // Khởi tạo bản đồ Leaflet với Esri World Street Map và fallback OSM HOT
  useEffect(() => {
    if (!mapContainerRef.current) return;

    // Tránh re-init container
    if (!mapInstanceRef.current) {
      const map = L.map(mapContainerRef.current, {
        center: [10.7769, 106.7009], // Mặc định TP.HCM
        zoom: 13,
        zoomControl: true,
        attributionControl: true,
      });

      // Bỏ tiền tố "Leaflet | " mặc định theo yêu cầu
      if (map.attributionControl) {
        map.attributionControl.setPrefix(false);
      }

      let activeTileLayer: L.TileLayer | null = null;
      let hasFallenBack = false;

      const initTileLayer = (url: string, options: L.TileLayerOptions, isFallback = false): L.TileLayer => {
        const layer = L.tileLayer(url, options);

        layer.on('tileerror', () => {
          if (!hasFallenBack && !isFallback && mapInstanceRef.current) {
            hasFallenBack = true;
            if (activeTileLayer && mapInstanceRef.current.hasLayer(activeTileLayer)) {
              mapInstanceRef.current.removeLayer(activeTileLayer);
            }
            // Fallback sang máy chủ OSM HOT
            const fallbackLayer = initTileLayer(
              'https://{s}.tile.openstreetmap.fr/hot/{z}/{x}/{y}.png',
              {
                attribution:
                  '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener noreferrer">OpenStreetMap</a> contributors, Tiles &copy; <a href="https://www.hotosm.org/" target="_blank" rel="noopener noreferrer">HOT</a>',
                maxZoom: 19,
                subdomains: ['a', 'b', 'c'],
              },
              true
            );
            activeTileLayer = fallbackLayer;
            fallbackLayer.addTo(mapInstanceRef.current);
          } else if (isFallback) {
            // Khi cả lớp chính và fallback đều gặp lỗi kết nối
            setTileError(true);
          }
        });

        return layer;
      };

      // Nguồn tile chính: Esri World Street Map (Không yêu cầu API key, không watermark, đầy đủ tên đường tiếng Việt)
      const primaryLayer = initTileLayer(
        'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}',
        {
          attribution:
            'Tiles &copy; <a href="https://www.esri.com" target="_blank" rel="noopener noreferrer">Esri</a> &mdash; &copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener noreferrer">OpenStreetMap</a>',
          maxZoom: 19,
        }
      );
      activeTileLayer = primaryLayer;
      primaryLayer.addTo(map);

      mapInstanceRef.current = map;

      // Invalidate size khi container xuất hiện từ trạng thái render ẩn
      const timer1 = setTimeout(() => {
        if (mapInstanceRef.current) {
          mapInstanceRef.current.invalidateSize();
        }
      }, 100);

      const timer2 = setTimeout(() => {
        if (mapInstanceRef.current) {
          mapInstanceRef.current.invalidateSize();
        }
      }, 300);

      const timer3 = setTimeout(() => {
        if (mapInstanceRef.current) {
          mapInstanceRef.current.invalidateSize();
        }
      }, 600);

      const handleResize = () => {
        if (mapInstanceRef.current) {
          mapInstanceRef.current.invalidateSize();
        }
      };
      window.addEventListener('resize', handleResize);

      return () => {
        clearTimeout(timer1);
        clearTimeout(timer2);
        clearTimeout(timer3);
        window.removeEventListener('resize', handleResize);
        if (mapInstanceRef.current) {
          mapInstanceRef.current.remove();
          mapInstanceRef.current = null;
        }
      };
    }
  }, []);

  // Cập nhật Markers và Tuyến đường khi stops thay đổi
  useEffect(() => {
    const map = mapInstanceRef.current;
    if (!map) return;

    // Dọn dẹp markers và polyline cũ
    Object.values(markersRef.current).forEach((marker) => marker.remove());
    markersRef.current = {};
    if (polylineRef.current) {
      polylineRef.current.remove();
      polylineRef.current = null;
    }

    const validStops = stops.filter(
      (s) => s.latitude != null && s.longitude != null && !isNaN(s.latitude) && !isNaN(s.longitude)
    );

    if (validStops.length === 0) return;

    const latLngs: L.LatLngTuple[] = [];

    // Tạo custom numbered divIcon cho từng chặng
    validStops.forEach((stop) => {
      const isAnchor = stop.stop_order === 1;
      const isSelected = selectedStopOrder === stop.stop_order;
      const lat = stop.latitude!;
      const lng = stop.longitude!;
      latLngs.push([lat, lng]);

      const badgeBg = isAnchor ? '#B83E4D' : '#4D1F22';
      const borderStyle = isSelected
        ? '3px solid #B83E4D; outline: 3px solid rgba(184, 62, 77, 0.4);'
        : isAnchor
        ? '3px solid #FFFDFC;'
        : '2px solid #FFFDFC;';
      const size = isAnchor ? 34 : 30;

      const customIcon = L.divIcon({
        className: 'custom-itinerary-marker',
        html: `
          <div style="
            background-color: ${badgeBg};
            color: #FFFDFC;
            width: ${size}px;
            height: ${size}px;
            border-radius: 50%;
            border: ${borderStyle}
            display: flex;
            align-items: center;
            justify-content: center;
            font-weight: 800;
            font-family: monospace;
            font-size: ${isAnchor ? '14px' : '12px'};
            box-shadow: 0 4px 10px rgba(0,0,0,0.35);
            cursor: pointer;
            transition: transform 0.15s ease;
          ">
            ${stop.stop_order}
          </div>
        `,
        iconSize: [size, size],
        iconAnchor: [size / 2, size / 2],
      });

      const marker = L.marker([lat, lng], { icon: customIcon }).addTo(map);

      // Popup nội dung chi tiết chặng
      const popupHtml = `
        <div style="font-family: system-ui, -apple-system, sans-serif; min-width: 190px; padding: 2px;">
          <div style="font-size: 10px; font-weight: 700; color: ${isAnchor ? '#9E3C3C' : '#615C56'}; text-transform: uppercase; letter-spacing: 0.5px; margin-bottom: 3px;">
            ${stop.role_title || `Chặng ${stop.stop_order}`} ${isAnchor ? '★ Quán chính' : ''}
          </div>
          <div style="font-size: 13px; font-weight: 700; color: #1F2937; margin-bottom: 3px; line-height: 1.3;">
            ${escapeHtml(stop.name)}
          </div>
          <div style="font-size: 11px; color: #4B5563; margin-bottom: 4px;">
            📍 ${escapeHtml(stop.address || stop.district)}
          </div>
          ${stop.place_category ? `<div style="font-size: 11px; color: #6B7280; margin-bottom: 4px;">🏷️ ${escapeHtml(stop.place_category)}</div>` : ''}
          <div style="font-size: 10px; color: #059669; font-weight: 600; margin-bottom: 6px;">
            ✓ Tọa độ GPS (${lat.toFixed(4)}, ${lng.toFixed(4)})
          </div>
          ${
            stop.google_maps_place_url
              ? `<a href="${stop.google_maps_place_url}" target="_blank" rel="noopener noreferrer" style="display: inline-block; font-size: 11px; font-weight: 600; color: #9E3C3C; text-decoration: underline;">
                  Xem trên Google Maps ↗
                </a>`
              : ''
          }
        </div>
      `;

      marker.bindPopup(popupHtml);

      marker.on('click', () => {
        if (onSelectStop) {
          onSelectStop(stop.stop_order);
        }
      });

      markersRef.current[stop.stop_order] = marker;
    });

    // Vẽ đường nối giữa các chặng theo thứ tự 1 -> 2 -> 3
    if (latLngs.length >= 2) {
      polylineRef.current = L.polyline(latLngs, {
        color: '#B83E4D',
        weight: 3.5,
        dashArray: '6, 8',
        opacity: 0.85,
      }).addTo(map);
    }

    // Tự động căn khung (Fit Bounds) & invalidate size để thấy toàn bộ các điểm
    if (latLngs.length > 0) {
      map.invalidateSize();
      const bounds = L.latLngBounds(latLngs);
      map.fitBounds(bounds, {
        padding: [45, 45],
        maxZoom: 15,
      });
    }
  }, [stops, selectedStopOrder, onSelectStop]);

  // Khi selectedStopOrder thay đổi từ bên ngoài -> pan đến marker và mở popup
  useEffect(() => {
    if (!selectedStopOrder || !mapInstanceRef.current) return;
    const targetMarker = markersRef.current[selectedStopOrder];
    if (targetMarker) {
      mapInstanceRef.current.panTo(targetMarker.getLatLng(), { animate: true, duration: 0.5 });
      targetMarker.openPopup();
    }
  }, [selectedStopOrder]);

  return (
    <div className="w-full bg-white border border-[#EBDAD7] rounded-[20px] overflow-hidden shadow-[0_8px_30px_rgba(77,31,34,0.06)] flex flex-col text-[#30282A]">
      {/* Header Bản đồ */}
      <div className="p-4 sm:p-5 bg-[#FFF9F7] border-b border-[#EBDAD7] flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div className="flex items-center gap-2.5">
          <div className="w-8 h-8 rounded-xl bg-[#FDEEED] text-[#B83E4D] border border-[#F4CBC6] flex items-center justify-center shrink-0 shadow-2xs">
            <Compass className="w-4 h-4" />
          </div>
          <div>
            <div className="flex items-center gap-2">
              <span className="text-[10px] font-mono font-bold text-[#B83E4D] uppercase tracking-wider">
                BƯỚC 4: BẢN ĐỒ TƯƠNG TÁC LỘ TRÌNH
              </span>
              <span className="text-[9px] font-mono bg-[#F9EEEB] text-[#7A5E61] px-1.5 py-0.5 rounded-[3px] border border-[#EBDAD7]">
                OpenStreetMap
              </span>
            </div>
            <p className="text-xs text-[#7A5E61]">
              Hiển thị {stops.length} điểm dừng theo thứ tự di chuyển đề xuất (1 → {stops.length})
            </p>
          </div>
        </div>

        {/* Nút mở Google Maps chỉ đường */}
        {googleMapsUrl && (
          <a
            href={googleMapsUrl}
            target="_blank"
            rel="noopener noreferrer"
            className="bg-[#D97732] hover:bg-[#BB5C22] active:scale-[0.98] text-white text-xs font-semibold uppercase tracking-wider px-4 py-2.5 rounded-xl shadow-[0_2px_12px_rgba(217,119,50,0.3)] hover:shadow-[0_4px_16px_rgba(217,119,50,0.4)] inline-flex items-center justify-center gap-2 cursor-pointer transition-all duration-200 shrink-0"
          >
            <Navigation className="w-3.5 h-3.5 text-white" />
            <span>ĐƯỜNG ĐI GOOGLE MAPS</span>
            <ExternalLink className="w-3.5 h-3.5 opacity-90" />
          </a>
        )}
      </div>

      {/* Container bản đồ Leaflet */}
      <div className="relative w-full bg-[#FFF9F7]" style={{ height }}>
        <div
          ref={mapContainerRef}
          className="w-full h-full z-0"
          style={{
            backgroundColor: '#FFF9F7',
            backgroundImage: 'radial-gradient(circle, #EBDAD7 1px, transparent 1px)',
            backgroundSize: '24px 24px',
          }}
        />

        {tileError && (
          <div className="absolute top-2 left-2 right-2 z-10 bg-white/95 border border-[#EBDAD7] rounded-xl p-3 text-xs text-[#4D1F22] flex items-center justify-between gap-2 shadow-xs backdrop-blur-sm">
            <span className="flex items-center gap-1.5">
              <Compass className="w-3.5 h-3.5 text-[#B83E4D] shrink-0" />
              <span>Không tải được lớp bản đồ, đang hiển thị bản đồ minh hoạ.</span>
            </span>
            {googleMapsUrl && (
              <a
                href={googleMapsUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="text-[11px] font-mono underline font-bold text-[#D97732] hover:text-[#BB5C22] shrink-0"
              >
                Mở Google Maps &rarr;
              </a>
            )}
          </div>
        )}

        {/* Chú giải nhanh góc bản đồ */}
        <div className="absolute bottom-3 left-3 z-10 bg-white/95 backdrop-blur-xs border border-[#EBDAD7] rounded-xl p-2.5 text-[11px] text-[#7A5E61] shadow-md max-w-[220px] pointer-events-none">
          <div className="flex items-center gap-2 mb-1.5 text-[#4D1F22] font-semibold">
            <span className="w-4 h-4 rounded-full bg-[#B83E4D] text-white flex items-center justify-center text-[10px] font-bold">1</span>
            <span>Quán chính</span>
          </div>
          <div className="flex items-center gap-2 text-[#4D1F22] font-semibold">
            <span className="w-4 h-4 rounded-full bg-[#4D1F22] text-white flex items-center justify-center text-[10px] font-bold">2</span>
            <span>Điểm kế tiếp (2, 3)</span>
          </div>
        </div>
      </div>

      {/* Footer ngắn gọn */}
      <div className="px-4 py-2.5 bg-[#F9EEEB] border-t border-[#EBDAD7] flex items-center justify-between text-[11px] text-[#7A5E61]">
        <span>* Đường nối minh họa</span>
      </div>
    </div>
  );
};

// Helper tránh XSS trong Leaflet popups
function escapeHtml(str: string): string {
  return str
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#039;');
}
