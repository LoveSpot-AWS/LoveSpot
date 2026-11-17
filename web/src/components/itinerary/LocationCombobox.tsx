import React, { useState, useRef, useEffect } from 'react';
import {
  MapPin,
  Search,
  X,
  Navigation,
  ChevronDown,
  Check,
  Loader2,
  Building2,
  Compass,
  Utensils,
  AlertCircle,
  CheckCircle2
} from 'lucide-react';
import {
  LocationItem,
  LocationType,
  searchLocations,
  findNearestLocation
} from '../../data/hcmLocations';

interface LocationComboboxProps {
  value: LocationItem | null;
  onChange: (location: LocationItem) => void;
  partnerLabel?: 'A' | 'B';
  label?: string;
  placeholder?: string;
  disabled?: boolean;
}

const TYPE_CONFIG: Record<
  LocationType,
  { label: string; badgeClass: string; icon: React.FC<{ className?: string }> }
> = {
  landmark: {
    label: 'ĐỊA DANH',
    badgeClass: 'bg-amber-50 text-amber-800 border-amber-200',
    icon: Building2
  },
  street: {
    label: 'PHỐ ẨM THỰC',
    badgeClass: 'bg-rose-50 text-rose-800 border-rose-200',
    icon: Utensils
  },
  area: {
    label: 'KHU VỰC',
    badgeClass: 'bg-indigo-50 text-indigo-800 border-indigo-200',
    icon: Compass
  },
  district: {
    label: 'QUẬN / HUYỆN',
    badgeClass: 'bg-stone-100 text-stone-700 border-stone-200',
    icon: MapPin
  }
};

export const LocationCombobox: React.FC<LocationComboboxProps> = ({
  value,
  onChange,
  partnerLabel = 'A',
  label = 'Vị trí xuất phát',
  placeholder = 'Tìm quận, phường, đường, địa danh...'
}) => {
  const [isOpen, setIsOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [highlightedIndex, setHighlightedIndex] = useState(0);
  const [isLocating, setIsLocating] = useState(false);
  const [geoNotice, setGeoNotice] = useState<string | null>(null);

  const containerRef = useRef<HTMLDivElement | null>(null);
  const inputRef = useRef<HTMLInputElement | null>(null);
  const listRef = useRef<HTMLUListElement | null>(null);

  // Lấy danh sách kết quả phù hợp theo từ khóa tìm kiếm
  const filteredLocations = searchLocations(searchQuery, 16);

  // Đóng dropdown khi click ra ngoài
  useEffect(() => {
    const handleClickOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setIsOpen(false);
        // Reset query về tên địa điểm đã chọn nếu người dùng không chọn item mới
        if (value) {
          setSearchQuery('');
        }
      }
    };

    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, [value]);

  // Cuộn item được highlight vào tầm nhìn khi dùng phím mũi tên
  useEffect(() => {
    if (isOpen && listRef.current) {
      const items = listRef.current.querySelectorAll('li');
      if (items[highlightedIndex]) {
        items[highlightedIndex].scrollIntoView({ block: 'nearest' });
      }
    }
  }, [highlightedIndex, isOpen]);

  // Xử lý chọn item
  const handleSelectItem = (item: LocationItem) => {
    onChange(item);
    setSearchQuery('');
    setIsOpen(false);
    setGeoNotice(null);
  };

  // Xử lý bàn phím (Navigation / Enter / Escape)
  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (!isOpen) {
      if (e.key === 'ArrowDown' || e.key === 'Enter') {
        e.preventDefault();
        setIsOpen(true);
      }
      return;
    }

    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setHighlightedIndex((prev) =>
        prev < filteredLocations.length - 1 ? prev + 1 : 0
      );
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setHighlightedIndex((prev) =>
        prev > 0 ? prev - 1 : filteredLocations.length - 1
      );
    } else if (e.key === 'Enter') {
      e.preventDefault();
      if (filteredLocations[highlightedIndex]) {
        handleSelectItem(filteredLocations[highlightedIndex]);
      }
    } else if (e.key === 'Escape') {
      e.preventDefault();
      setIsOpen(false);
      setSearchQuery('');
    }
  };

  // Xử lý nút HTML5 Geolocation "Vị trí hiện tại"
  const handleDetectCurrentLocation = (e: React.MouseEvent) => {
    e.stopPropagation();

    // 1. Kiểm tra hỗ trợ trình duyệt
    if (!navigator.geolocation) {
      setGeoNotice('Trình duyệt của bạn không hỗ trợ định vị GPS. Vui lòng chọn địa điểm từ danh sách gợi ý.');
      setIsOpen(true);
      return;
    }

    // 2. Kiểm tra Secure Context (HTTPS hoặc localhost)
    if (!window.isSecureContext && window.location.hostname !== 'localhost' && window.location.hostname !== '127.0.0.1') {
      const currentHost = window.location.host;
      setGeoNotice(`Định vị GPS yêu cầu kết nối an toàn HTTPS. Vui lòng truy cập https://${currentHost} trên điện thoại hoặc chọn địa điểm từ danh sách.`);
      setIsOpen(true);
      return;
    }

    setIsLocating(true);
    setGeoNotice('Đang kết nối GPS để nhận diện tọa độ thực tế của bạn...');

    navigator.geolocation.getCurrentPosition(
      (position) => {
        setIsLocating(false);
        const { latitude, longitude, accuracy } = position.coords;
        const result = findNearestLocation(latitude, longitude);

        if (result) {
          // Tạo đối tượng vị trí với tọa độ GPS thực tế của thiết bị
          const userLoc: LocationItem = {
            id: `gps-${Date.now()}`,
            name: `Vị trí GPS của bạn (Gần ${result.location.name})`,
            display_name: `Tọa độ thực: ${latitude.toFixed(5)}, ${longitude.toFixed(5)} • Sai số ~${Math.round(accuracy)}m (Gần ${result.location.display_name})`,
            district: result.location.district,
            latitude: Number(latitude.toFixed(6)),
            longitude: Number(longitude.toFixed(6)),
            type: 'landmark',
            accuracy: 'exact',
            source: 'html5_geolocation'
          };

          onChange(userLoc);
          setSearchQuery('');
          setIsOpen(false);
          setGeoNotice(
            `Đã xác định tọa độ GPS thực tế! Độ chính xác ~${Math.round(accuracy)}m (Gần ${result.location.name}, ${result.location.district} ~${result.distanceKm} km).`
          );
        } else {
          const userLoc: LocationItem = {
            id: `gps-${Date.now()}`,
            name: `Vị trí GPS thực tế (${latitude.toFixed(4)}, ${longitude.toFixed(4)})`,
            display_name: `Tọa độ thực: ${latitude.toFixed(5)}, ${longitude.toFixed(5)} • Sai số ~${Math.round(accuracy)}m`,
            district: 'TP.HCM',
            latitude: Number(latitude.toFixed(6)),
            longitude: Number(longitude.toFixed(6)),
            type: 'landmark',
            accuracy: 'exact',
            source: 'html5_geolocation'
          };

          onChange(userLoc);
          setSearchQuery('');
          setIsOpen(false);
          setGeoNotice(`Đã nhận diện tọa độ GPS (${latitude.toFixed(4)}, ${longitude.toFixed(4)} - Sai số ~${Math.round(accuracy)}m).`);
        }
      },
      (error) => {
        setIsLocating(false);
        switch (error.code) {
          case error.PERMISSION_DENIED:
            setGeoNotice('Bạn đã từ chối quyền truy cập vị trí. Vui lòng bật lại quyền vị trí trong Cài đặt Safari/Chrome hoặc chọn địa điểm thủ công.');
            break;
          case error.POSITION_UNAVAILABLE:
            setGeoNotice('Không thể bắt được tín hiệu GPS từ thiết bị. Vui lòng kiểm tra Dịch vụ Định vị của điện thoại hoặc chọn địa điểm từ danh sách.');
            break;
          case error.TIMEOUT:
            setGeoNotice('Hết thời gian chờ nhận tín hiệu GPS (quá 10 giây). Bạn có thể bấm nút định vị để thử lại hoặc chọn địa điểm từ danh sách.');
            break;
          default:
            setGeoNotice('Không thể xác định vị trí hiện tại. Vui lòng chọn địa điểm từ danh sách gợi ý bên dưới.');
            break;
        }
        setIsOpen(true);
      },
      {
        enableHighAccuracy: true,
        timeout: 10000,
        maximumAge: 30000
      }
    );
  };

  const accentColor = partnerLabel === 'A' ? '#B83E4D' : '#4D1F22';

  return (
    <div ref={containerRef} className={`relative w-full ${isOpen ? 'z-50' : 'z-10'}`}>
      {/* Label trường */}
      <div className="flex items-center justify-between mb-1.5">
        <label className="text-xs text-[#7A5E61] flex items-center gap-1.5 font-medium font-sans">
          <MapPin className="w-3.5 h-3.5" style={{ color: accentColor }} />
          <span>{label}:</span>
        </label>
        {value && (
          <span className="text-[10px] font-mono text-[#7A5E61] uppercase truncate max-w-[180px]">
            {TYPE_CONFIG[value.type]?.label || 'ĐỊA ĐIỂM'} • {value.district}
          </span>
        )}
      </div>

      {/* Input container */}
      <div
        className={`relative flex items-center bg-white border rounded-xl transition-all min-h-[44px] shadow-[0_2px_8px_rgba(77,31,34,0.04)] ${
          isOpen
            ? 'border-[#B83E4D] ring-2 ring-[#B83E4D]/20 shadow-[0_4px_12px_rgba(184,62,77,0.12)]'
            : 'border-[#D9C2BD] hover:border-[#B83E4D]'
        }`}
      >
        <Search className="w-4 h-4 text-[#7A5E61] ml-3 shrink-0" />

        <input
          ref={inputRef}
          type="text"
          value={isOpen ? searchQuery : value ? value.name : ''}
          onChange={(e) => {
            setSearchQuery(e.target.value);
            setHighlightedIndex(0);
            if (!isOpen) setIsOpen(true);
          }}
          onFocus={() => {
            setIsOpen(true);
            setHighlightedIndex(0);
            // Cuộn nhẹ vào tầm nhìn để bàn phím mobile không che mất input
            setTimeout(() => {
              containerRef.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
            }, 150);
          }}
          onKeyDown={handleKeyDown}
          placeholder={value ? value.name : placeholder}
          className="w-full bg-transparent text-[16px] sm:text-sm text-[#30282A] py-2.5 px-2.5 focus:outline-none placeholder-[#7A5E61]/60 font-sans"
        />

        {/* Action icons bên phải: Clear + GPS + Chevron */}
        <div className="flex items-center gap-1 pr-2 shrink-0">
          {isOpen && searchQuery && (
            <button
              type="button"
              onClick={() => {
                setSearchQuery('');
                inputRef.current?.focus();
              }}
              className="p-1.5 text-[#7A5E61] hover:text-[#30282A] rounded cursor-pointer min-w-[32px] min-h-[32px] flex items-center justify-center"
              title="Xóa tìm kiếm"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          )}

          {/* Nút định vị GPS vị trí hiện tại (Tạm ẩn trong giai đoạn HTTP Development) */}
          {false && (
            <button
              type="button"
              onClick={handleDetectCurrentLocation}
              disabled={isLocating}
              className={`p-1.5 rounded-lg transition-colors cursor-pointer min-w-[36px] min-h-[36px] flex items-center justify-center disabled:opacity-50 ${
                isLocating ? 'bg-[#FDEEED] text-[#B83E4D]' : 'text-[#7A5E61] hover:text-[#B83E4D] hover:bg-[#FDEEED]'
              }`}
              title="Lấy vị trí GPS hiện tại của bạn"
              aria-label="Lấy vị trí GPS hiện tại của bạn"
            >
              {isLocating ? (
                <Loader2 className="w-4 h-4 animate-spin text-[#B83E4D]" />
              ) : (
                <Navigation className="w-4 h-4" />
              )}
            </button>
          )}

          {/* Nút toggle mở danh sách */}
          <button
            type="button"
            onClick={() => {
              setIsOpen(!isOpen);
              if (!isOpen) inputRef.current?.focus();
            }}
            className="p-1.5 text-[#7A5E61] hover:text-[#30282A] rounded cursor-pointer min-w-[32px] min-h-[32px] flex items-center justify-center"
            aria-label="Mở danh sách địa điểm"
          >
            <ChevronDown
              className={`w-3.5 h-3.5 transition-transform duration-200 ${
                isOpen ? 'rotate-180 text-[#B83E4D]' : ''
              }`}
            />
          </button>
        </div>
      </div>

      {/* Thông báo GPS nếu có */}
      {geoNotice && (
        <div className="mt-1.5 text-[11px] text-[#B83E4D] bg-[#FDEEED] border border-[#F4CBC6] rounded-lg px-2.5 py-1.5 leading-snug flex items-start justify-between gap-2 shadow-2xs animate-in fade-in duration-150">
          <div className="flex items-start gap-1.5 flex-1">
            {isLocating ? (
              <Loader2 className="w-3.5 h-3.5 animate-spin shrink-0 mt-0.5" />
            ) : geoNotice.includes('thành công') || geoNotice.includes('nhận diện') ? (
              <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600 shrink-0 mt-0.5" />
            ) : (
              <AlertCircle className="w-3.5 h-3.5 shrink-0 mt-0.5" />
            )}
            <span className="flex-1">{geoNotice}</span>
          </div>
          <button
            type="button"
            onClick={() => setGeoNotice(null)}
            className="text-[#B83E4D] hover:text-[#4D1F22] p-0.5 shrink-0 cursor-pointer"
            title="Đóng thông báo"
            aria-label="Đóng thông báo"
          >
            <X className="w-3 h-3" />
          </button>
        </div>
      )}

      {/* Dropdown danh sách địa điểm */}
      {isOpen && (
        <div
          data-lenis-prevent="true"
          data-lenis-prevent-wheel="true"
          data-lenis-prevent-touch="true"
          onWheel={(e) => e.stopPropagation()}
          className="absolute left-0 right-0 top-full mt-1.5 z-[100] bg-white border border-[#D9C2BD] rounded-xl shadow-[0_16px_36px_rgba(77,31,34,0.18)] overflow-hidden animate-in fade-in zoom-in-95 duration-150"
        >
          {/* Thanh tiêu đề gợi ý */}
          <div
            onWheel={(e) => {
              e.stopPropagation();
              if (listRef.current) {
                listRef.current.scrollTop += e.deltaY;
              }
            }}
            className="bg-[#FAF4F2] px-3.5 py-2 border-b border-[#EBDAD7] flex items-center justify-between text-[10px] font-mono uppercase tracking-wider text-[#7A5E61] select-none"
          >
            <span>{searchQuery ? `Tìm kiếm: "${searchQuery}"` : 'Địa điểm nổi bật & Quận huyện'}</span>
            <span>{filteredLocations.length} gợi ý</span>
          </div>

          <ul
            ref={listRef}
            data-lenis-prevent="true"
            data-lenis-prevent-wheel="true"
            data-lenis-prevent-touch="true"
            onWheel={(e) => e.stopPropagation()}
            className="max-h-[min(260px,40vh)] sm:max-h-72 overflow-y-auto divide-y divide-[#EBDAD7]/60 py-1 overscroll-contain touch-pan-y [scrollbar-width:thin] [scrollbar-color:#EBDAD7_#FFF9F7]"
            role="listbox"
            style={{ WebkitOverflowScrolling: 'touch' }}
          >
            {filteredLocations.length > 0 ? (
              filteredLocations.map((item, idx) => {
                const isSelected = value?.id === item.id;
                const isHighlighted = idx === highlightedIndex;
                const typeCfg = TYPE_CONFIG[item.type] || TYPE_CONFIG.district;
                const IconComponent = typeCfg.icon;

                return (
                  <li
                    key={item.id}
                    role="option"
                    aria-selected={isSelected}
                    onMouseEnter={() => setHighlightedIndex(idx)}
                    onClick={() => handleSelectItem(item)}
                    className={`px-3 py-2.5 sm:py-2.5 min-h-[44px] flex items-center justify-between gap-3 cursor-pointer transition-colors ${
                      isHighlighted
                        ? 'bg-[#FDEEED] text-[#4D1F22]'
                        : isSelected
                        ? 'bg-[#FFF9F7] text-[#B83E4D]'
                        : 'text-[#30282A] hover:bg-[#FFF9F7]'
                    }`}
                  >
                    <div className="flex items-start gap-2.5 min-w-0 flex-1">
                      <div className="mt-0.5 p-1 rounded-md bg-white border border-[#EBDAD7] shrink-0 text-[#B83E4D]">
                        <IconComponent className="w-3.5 h-3.5" />
                      </div>

                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2 flex-wrap">
                          <span className="font-semibold text-xs sm:text-sm text-[#30282A] truncate">
                            {item.name}
                          </span>
                          <span
                            className={`text-[9px] font-mono px-1.5 py-0.2 rounded border uppercase font-medium ${typeCfg.badgeClass}`}
                          >
                            {typeCfg.label}
                          </span>
                        </div>
                        <p className="text-[11px] text-[#7A5E61] truncate mt-0.5">
                          {item.display_name}
                        </p>
                      </div>
                    </div>

                    <div className="flex items-center gap-1.5 shrink-0 pl-1">
                      <span className="text-[10px] font-mono text-[#7A5E61]">
                        {item.district}
                      </span>
                      {isSelected && (
                        <Check className="w-4 h-4 text-[#B83E4D] shrink-0" />
                      )}
                    </div>
                  </li>
                );
              })
            ) : (
              <li className="px-4 py-6 text-center text-xs text-[#7A5E61]">
                <p className="font-medium text-[#4D1F22] mb-1">
                  Không tìm thấy địa điểm "{searchQuery}"
                </p>
                <p className="text-[11px]">
                  Vui lòng thử tìm theo tên quận (VD: Quận 1, Bình Thạnh) hoặc địa danh quen thuộc (Landmark 81, Thảo Điền).
                </p>
              </li>
            )}
          </ul>
        </div>
      )}
    </div>
  );
};
