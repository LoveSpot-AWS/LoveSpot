import React, { useEffect, useMemo, useRef, useState } from 'react';
import { MapPin, List, Map as MapIcon, Loader2, Star, AlertCircle, Crosshair, Search, X } from 'lucide-react';
import { PlaceMap } from './PlaceMap';
import {
  listPlaces,
  type MapBounds,
  type PlaceQuery
} from '../../services/placeApi';
import { errorText } from '../../services/errorText';
import type { Restaurant } from '../../types';
import { PLACEHOLDER_NOTE, placeholderAlt } from '../../services/placeholders';
import { IllustrationBadge } from '../common/IllustrationBadge';

interface PlacesPageProps {
  onOpenPlace: (id: string) => void;
}

const PAGE_SIZE = 20;

/**
 * UC-PLC-01 Xem bản đồ và địa điểm. Guest xem được. Chỉ địa điểm active (API lọc sẵn, BR-PLC-02).
 * Lọc theo từ khóa tìm kiếm; danh sách và bản đồ đồng bộ; "Tìm trong khu vực này"
 * lấy quán trong khung bản đồ đang xem.
 */
export const PlacesPage: React.FC<PlacesPageProps> = ({ onOpenPlace }) => {
  const [q, setQ] = useState('');
  const [debouncedQ, setDebouncedQ] = useState('');
  const [bounds, setBounds] = useState<MapBounds | null>(null);
  const [pendingBounds, setPendingBounds] = useState<MapBounds | null>(null);

  const [items, setItems] = useState<Restaurant[]>([]);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [mobileView, setMobileView] = useState<'list' | 'map'>('list');
  const requestRef = useRef(0);

  useEffect(() => {
    const t = setTimeout(() => setDebouncedQ(q.trim()), 300);
    return () => clearTimeout(t);
  }, [q]);

  const query = useMemo<PlaceQuery>(() => {
    return {
      q: debouncedQ || undefined,
      bounds: bounds ?? undefined,
      pageSize: PAGE_SIZE
    };
  }, [debouncedQ, bounds]);

  const load = async (nextPage: number) => {
    const id = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await listPlaces({ ...query, page: nextPage });
      if (id !== requestRef.current) return;
      setItems((prev) => (nextPage === 1 ? res.items : [...prev, ...res.items]));
      setHasMore(res.hasMore);
      setPage(nextPage);
    } catch (err) {
      if (id === requestRef.current) setError(errorText(err, 'Không tải được danh sách địa điểm.'));
    } finally {
      if (id === requestRef.current) setLoading(false);
    }
  };

  useEffect(() => {
    void load(1);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [query]);

  const reset = () => {
    setQ('');
    setBounds(null);
    setPendingBounds(null);
  };

  const select = (id: string) => setSelectedId(id);

  return (
    <div className="pt-24 sm:pt-28 pb-16 max-w-[1240px] mx-auto px-4 sm:px-6">
      <header className="mb-4">
        <span className="text-[11px] uppercase tracking-[0.2em] text-[#B83E4D] font-semibold">Khám phá</span>
        <h1 className="font-playfair text-3xl sm:text-4xl font-bold text-[#2B1E1E] mt-1">Bản đồ điểm hẹn</h1>
      </header>

      {/* Ô tìm kiếm địa điểm tinh gọn */}
      <div className="bg-[#FFFDFC] border border-[#EBDAD7] rounded-2xl p-3 sm:p-4 mb-5 shadow-[0_2px_10px_rgba(77,31,34,0.03)] hover:border-[#D9C2BD] transition-all">
        <div className="relative">
          <Search className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="search"
            aria-label="Tìm theo tên quán"
            placeholder="Tìm theo tên quán..."
            value={q}
            maxLength={100}
            onChange={(e) => setQ(e.target.value)}
            className="w-full pl-10 pr-10 py-2.5 bg-white border border-[#E5DFD5] rounded-xl text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:border-[#B83E4D] focus:ring-2 focus:ring-[#B83E4D]/15 transition-all shadow-xs font-sans"
          />
          {q && (
            <button
              type="button"
              aria-label="Xóa từ khóa"
              onClick={() => setQ('')}
              className="absolute right-3 top-1/2 -translate-y-1/2 p-1 text-[#9C8B8E] hover:text-[#4D1F22] rounded-full hover:bg-[#F5EFEB] transition-colors cursor-pointer"
            >
              <X className="w-4 h-4" />
            </button>
          )}
        </div>
      </div>

      {/* Điện thoại: chọn xem danh sách hoặc bản đồ */}
      <div className="lg:hidden inline-flex p-1 bg-[#EFEAE2] rounded-full mb-4" role="group" aria-label="Kiểu xem">
        {(['list', 'map'] as const).map((v) => (
          <button
            key={v}
            type="button"
            aria-pressed={mobileView === v}
            onClick={() => setMobileView(v)}
            className={`px-4 py-1.5 text-xs font-semibold rounded-full inline-flex items-center gap-1.5 cursor-pointer ${
              mobileView === v ? 'bg-white text-[#2B1E1E] shadow-sm' : 'text-[#7A5E61]'
            }`}
          >
            {v === 'list' ? <List className="w-3.5 h-3.5" /> : <MapIcon className="w-3.5 h-3.5" />}
            {v === 'list' ? 'Danh sách' : 'Bản đồ'}
          </button>
        ))}
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
        {/* Danh sách */}
        <section aria-label="Danh sách địa điểm" className={`lg:col-span-5 ${mobileView === 'map' ? 'hidden lg:block' : ''}`}>
          {bounds && (
            <div className="mb-3 text-xs text-[#7A5E61] flex items-center justify-between bg-[#FDEEED] border border-[#F4CBC6] rounded-lg px-3 py-2">
              <span>Đang lọc trong khu vực bản đồ.</span>
              <button type="button" onClick={() => setBounds(null)} className="text-[#B83E4D] font-semibold hover:underline cursor-pointer">
                Bỏ lọc khu vực
              </button>
            </div>
          )}

          {error && (
            <div role="alert" className="mb-3 p-3 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-xs text-[#B83E4D] flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
              <button type="button" onClick={() => load(1)} className="ml-auto font-semibold underline cursor-pointer">
                Thử lại
              </button>
            </div>
          )}

          {!loading && !error && items.length === 0 && (
            <div className="text-center py-14 border border-dashed border-[#EBDAD7] rounded-2xl">
              <MapPin className="w-6 h-6 text-[#B83E4D] mx-auto mb-2" />
              <p className="text-sm text-[#4D1F22] font-semibold">Không có quán phù hợp</p>
              <p className="text-xs text-[#7A5E61] mt-1">Thử thay đổi từ khóa tìm kiếm hoặc di chuyển bản đồ.</p>
            </div>
          )}

          <ul className="flex flex-col gap-3" data-testid="place-list">
            {items.map((p) => (
              <li key={p.id}>
                <article
                  onMouseEnter={() => setSelectedId(p.id)}
                  className={`flex gap-3 p-3 bg-white border rounded-xl transition-all ${
                    selectedId === p.id ? 'border-[#B83E4D] shadow-sm' : 'border-[#EBDAD7] hover:border-[#D9C4C0]'
                  }`}
                >
                  <div className="relative w-24 h-24 sm:w-28 sm:h-24 shrink-0" title={p.image_is_placeholder ? PLACEHOLDER_NOTE : undefined}>
                    <img
                      src={p.image_url}
                      alt={p.image_is_placeholder ? placeholderAlt(p.name, p.category) : ''}
                      loading="lazy"
                      className="w-full h-full object-cover rounded-lg bg-[#F6EFE8]"
                    />
                  </div>
                  <div className="min-w-0 flex-1">
                    <h2 className="text-sm font-bold text-[#2B1E1E] leading-snug">
                      <button type="button" onClick={() => onOpenPlace(p.id)} className="text-left hover:text-[#B83E4D] cursor-pointer">
                        {p.name}
                      </button>
                    </h2>
                    <p className="text-[11px] text-[#7A5E61] mt-0.5 truncate">{p.category} · {p.district}</p>
                    <p className="text-[11px] text-[#7A5E61] truncate">{p.address}</p>
                    {p.image_is_placeholder && <IllustrationBadge variant="inline" credit={p.image_credit} className="mt-0.5" />}
                    <div className="flex items-center gap-3 mt-1.5 text-[11px]">
                      <span className="text-[#4D1F22] font-semibold">{p.price_text}</span>
                      {p.community_stars ? (
                        <span className="inline-flex items-center gap-0.5 text-[#B8860B]">
                          <Star className="w-3 h-3 fill-current" />
                          {p.community_stars.toFixed(1)} ({p.review_count})
                        </span>
                      ) : (
                        <span className="text-[#9C8B8E]">Chưa có review</span>
                      )}
                      <button
                        type="button"
                        onClick={() => {
                          select(p.id);
                          setMobileView('map');
                        }}
                        className="lg:hidden ml-auto text-[#B83E4D] font-semibold cursor-pointer"
                      >
                        Trên bản đồ
                      </button>
                    </div>
                  </div>
                </article>
              </li>
            ))}
          </ul>

          {loading && (
            <div className="flex items-center justify-center gap-2 py-6 text-xs text-[#7A5E61]">
              <Loader2 className="w-4 h-4 animate-spin" /> Đang tải...
            </div>
          )}
          {!loading && hasMore && (
            <button
              type="button"
              onClick={() => load(page + 1)}
              className="w-full mt-4 py-3 border border-[#E5DFD5] rounded-lg text-xs font-semibold uppercase tracking-wider text-[#4D1F22] hover:border-[#B83E4D] cursor-pointer"
            >
              Xem thêm
            </button>
          )}
        </section>

        {/* Bản đồ */}
        <section
          aria-label="Bản đồ"
          className={`lg:col-span-7 ${mobileView === 'list' ? 'hidden lg:block' : ''}`}
        >
          <div className="relative lg:sticky lg:top-24 h-[65vh] lg:h-[calc(100vh-8rem)] rounded-2xl overflow-hidden border border-[#EBDAD7]">
            <PlaceMap places={items} selectedId={selectedId} onSelect={select} onMoveEnd={setPendingBounds} />
            {pendingBounds && (
              <button
                type="button"
                onClick={() => {
                  setBounds(pendingBounds);
                  setPendingBounds(null);
                }}
                className="absolute top-3 left-1/2 -translate-x-1/2 z-[400] bg-[#2B1E1E] text-white text-xs font-semibold px-4 py-2 rounded-full shadow-lg inline-flex items-center gap-1.5 cursor-pointer"
              >
                <Crosshair className="w-3.5 h-3.5" /> Tìm trong khu vực này
              </button>
            )}
            {selectedId && (
              <div className="absolute bottom-3 inset-x-3 z-[400] flex justify-center">
                <button
                  type="button"
                  onClick={() => onOpenPlace(selectedId)}
                  className="bg-white border border-[#EBDAD7] text-[#4D1F22] text-xs font-semibold px-4 py-2 rounded-full shadow-md cursor-pointer"
                >
                  Xem chi tiết: {items.find((p) => p.id === selectedId)?.name}
                </button>
              </div>
            )}
          </div>
        </section>
      </div>
    </div>
  );
};
