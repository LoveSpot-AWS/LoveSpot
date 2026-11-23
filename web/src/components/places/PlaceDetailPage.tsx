import React, { useEffect, useState } from 'react';
import { ArrowLeft, Bookmark, BookmarkCheck, Clock, MapPin, Navigation, Phone, Star, Store, Loader2, AlertCircle } from 'lucide-react';
import { PlaceMap } from './PlaceMap';
import { OSM_COPYRIGHT_URL, OSM_DATA_PROVIDER } from '../map/attribution';
import { getPlaceFull, type PlaceFull } from '../../services/placeApi';
import { addFavorite, isPlaceSaved, removeFavorite } from '../../services/favoriteApi';
import { errorText } from '../../services/errorText';
import { useAuth } from '../../contexts/AuthContext';
import { placeholderAlt } from '../../services/placeholders';
import { IllustrationBadge } from '../common/IllustrationBadge';

interface PlaceDetailPageProps {
  placeId: string;
  onBack: () => void;
  onNavigateAuth: () => void;
}

/** Link chỉ đường của Google Maps tới tọa độ quán (UC-PLC-02; chuyển trang, không nhúng). */
export function directionsUrl(lat: number, lng: number): string {
  return `https://www.google.com/maps/dir/?api=1&destination=${lat.toFixed(6)},${lng.toFixed(6)}`;
}

/**
 * Chi tiết quán (UC-PLC-01): ảnh, danh mục, địa chỉ, giờ mở, giá, tag, review của người dùng LoveSpot (BR-PLC-19), lưu địa điểm
 * (UC-PLC-03, Member), chỉ đường (UC-PLC-02). Guest xem được; địa điểm không active thì API trả PLC_NOT_FOUND.
 */
export const PlaceDetailPage: React.FC<PlaceDetailPageProps> = ({ placeId, onBack, onNavigateAuth }) => {
  const { isAuthenticated, user } = useAuth();
  const [data, setData] = useState<PlaceFull | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [imageIndex, setImageIndex] = useState(0);
  const isMember = user?.role === 'member';

  useEffect(() => {
    let alive = true;
    setData(null);
    setError(null);
    setImageIndex(0);
    getPlaceFull(placeId)
      .then((d) => alive && setData(d))
      .catch((err) => alive && setError(errorText(err, 'Không tải được thông tin quán.')));
    return () => {
      alive = false;
    };
  }, [placeId]);

  useEffect(() => {
    if (!isAuthenticated || !isMember) return;
    isPlaceSaved(placeId).then(setSaved).catch(() => undefined);
  }, [placeId, isAuthenticated, isMember]);

  const toggleSave = async () => {
    if (!isAuthenticated) {
      onNavigateAuth();
      return;
    }
    setSaving(true);
    setSaveError(null);
    try {
      if (saved) await removeFavorite(placeId);
      else await addFavorite({ restaurant_id: placeId, restaurant_name: data?.restaurant.name ?? '' });
      setSaved(!saved);
    } catch (err) {
      setSaveError(errorText(err, 'Không lưu được địa điểm.'));
    } finally {
      setSaving(false);
    }
  };

  if (error) {
    return (
      <div className="pt-28 pb-16 max-w-[900px] mx-auto px-4 sm:px-6">
        <BackButton onBack={onBack} />
        <div role="alert" className="mt-6 p-4 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-sm text-[#B83E4D] flex items-center gap-2">
          <AlertCircle className="w-4 h-4 shrink-0" />
          {error}
        </div>
      </div>
    );
  }

  if (!data) {
    return (
      <div className="pt-28 pb-16 flex items-center justify-center gap-2 text-sm text-[#7A5E61]">
        <Loader2 className="w-4 h-4 animate-spin" /> Đang tải...
      </div>
    );
  }

  const p = data.restaurant;
  const reviews = p.highlight_reviews;

  return (
    <div className="pt-24 sm:pt-28 pb-16 max-w-[1100px] mx-auto px-4 sm:px-6">
      <BackButton onBack={onBack} />

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 mt-4">
        {/* Ảnh */}
        <div className="lg:col-span-7">
          <div className="relative aspect-[4/3] rounded-2xl overflow-hidden bg-[#F6EFE8] border border-[#EBDAD7]">
            <img
              src={p.gallery[imageIndex] ?? p.image_url}
              alt={p.image_is_placeholder ? placeholderAlt(p.name, p.category) : p.name}
              className="w-full h-full object-cover"
            />
            {p.image_is_placeholder && <IllustrationBadge credit={p.image_credit} className="bottom-3 left-3 text-[11px] px-2" />}
          </div>
          {p.gallery.length > 1 && (
            <div className="flex gap-2 mt-2 overflow-x-auto scrollbar-none">
              {p.gallery.map((src, i) => (
                <button
                  key={src + i}
                  type="button"
                  aria-label={`Ảnh ${i + 1}`}
                  onClick={() => setImageIndex(i)}
                  className={`w-16 h-16 rounded-lg overflow-hidden border-2 shrink-0 cursor-pointer ${
                    i === imageIndex ? 'border-[#B83E4D]' : 'border-transparent'
                  }`}
                >
                  <img src={src} alt="" className="w-full h-full object-cover" />
                </button>
              ))}
            </div>
          )}
        </div>

        {/* Thông tin */}
        <div className="lg:col-span-5 flex flex-col gap-4">
          <div>
            <span className="text-[11px] uppercase tracking-[0.18em] text-[#B83E4D] font-semibold">{p.category}</span>
            <h1 className="font-playfair text-2xl sm:text-3xl font-bold text-[#2B1E1E] mt-1 leading-tight">{p.name}</h1>
            <div className="flex items-center gap-2 mt-2 text-sm">
              {p.community_stars ? (
                <span className="inline-flex items-center gap-1 text-[#B8860B] font-semibold">
                  <Star className="w-4 h-4 fill-current" />
                  {p.community_stars.toFixed(1)}
                  <span className="text-[#7A5E61] font-normal">({p.review_count} review)</span>
                </span>
              ) : (
                <span className="text-[#9C8B8E] text-xs">Chưa có review</span>
              )}
            </div>
          </div>

          <ul className="flex flex-col gap-2 text-sm text-[#4D1F22]">
            <li className="flex gap-2">
              <MapPin className="w-4 h-4 text-[#B83E4D] shrink-0 mt-0.5" />
              <span>{p.address}</span>
            </li>
            <li className="flex gap-2">
              <Clock className="w-4 h-4 text-[#B83E4D] shrink-0 mt-0.5" />
              <span>{p.opening_hours}</span>
            </li>
            <li className="flex gap-2">
              <span className="w-4 text-center text-[#B83E4D] font-bold shrink-0">₫</span>
              <span>{p.price_text}</span>
            </li>
            {data.phone && (
              <li className="flex gap-2">
                <Phone className="w-4 h-4 text-[#B83E4D] shrink-0 mt-0.5" />
                <a href={`tel:${data.phone}`} className="hover:underline">
                  {data.phone}
                </a>
              </li>
            )}
            <li className="flex gap-2">
              <Store className="w-4 h-4 text-[#B83E4D] shrink-0 mt-0.5" />
              <span>
                {data.shopName
                  ? `Quán do ${data.shopName} quản lý${data.bookable ? ', nhận đặt chỗ' : ''}.`
                  : 'Quán chưa có Shop: chỉ xem thông tin, chỉ đường và review.'}
              </span>
            </li>
          </ul>

          {p.tags.length > 0 && (
            <div className="flex flex-wrap gap-1.5">
              {p.tags.map((t) => (
                <span key={t} className="px-2.5 py-1 rounded-full bg-[#F6EFE8] text-[11px] text-[#7A5E61]">
                  {t}
                </span>
              ))}
            </div>
          )}

          <div className="flex flex-col sm:flex-row gap-2">
            {(!isAuthenticated || isMember) && (
              <button
                type="button"
                onClick={toggleSave}
                disabled={saving}
                aria-pressed={saved}
                className="flex-1 inline-flex items-center justify-center gap-2 py-3 rounded-lg border border-[#2B1E1E] text-xs font-semibold uppercase tracking-wider text-[#2B1E1E] hover:bg-[#2B1E1E] hover:text-white disabled:opacity-60 cursor-pointer transition-colors"
              >
                {saved ? <BookmarkCheck className="w-4 h-4" /> : <Bookmark className="w-4 h-4" />}
                {!isAuthenticated ? 'Đăng nhập để lưu' : saved ? 'Đã lưu' : 'Lưu địa điểm'}
              </button>
            )}
            <a
              href={directionsUrl(p.latitude, p.longitude)}
              target="_blank"
              rel="noopener noreferrer"
              className="flex-1 inline-flex items-center justify-center gap-2 py-3 rounded-lg bg-[#2B1E1E] text-xs font-semibold uppercase tracking-wider text-white hover:bg-[#1D1414]"
            >
              <Navigation className="w-4 h-4" /> Chỉ đường
            </a>
          </div>
          {saveError && (
            <p role="alert" className="text-xs text-[#B83E4D]">
              {saveError}
            </p>
          )}

          <div className="h-56 rounded-xl overflow-hidden border border-[#EBDAD7]">
            <PlaceMap places={[p]} selectedId={p.id} zoom={16} />
          </div>

          {/* BR-PLC-22: quán nhập từ OpenStreetMap ghi nguồn theo giấy phép ODbL. */}
          {data.dataProvider === OSM_DATA_PROVIDER && (
            <p aria-label="Nguồn dữ liệu" className="text-[11px] text-[#7A5E61]">
              Dữ liệu quán: ©{' '}
              <a href={OSM_COPYRIGHT_URL} target="_blank" rel="noopener noreferrer" className="underline hover:text-[#B83E4D]">
                OpenStreetMap
              </a>{' '}
              contributors
            </p>
          )}
        </div>
      </div>

      {/* Review của người dùng LoveSpot */}
      <section aria-labelledby="reviews-title" className="mt-10">
        <h2 id="reviews-title" className="font-playfair text-xl font-bold text-[#2B1E1E] mb-4">
          Review ({p.review_count})
        </h2>
        {reviews.length === 0 ? (
          <p className="text-sm text-[#7A5E61]">Chưa có review nào cho quán này.</p>
        ) : (
          <ul className="grid grid-cols-1 md:grid-cols-2 gap-3">
            {reviews.map((r) => (
              <li key={r.id} className="p-4 bg-white border border-[#EBDAD7] rounded-xl">
                <div className="flex items-center justify-between text-xs">
                  <span className="font-semibold text-[#2B1E1E]">{r.author}</span>
                  <span className="inline-flex items-center gap-0.5 text-[#B8860B]" aria-label={`${r.rating} sao`}>
                    {Array.from({ length: 5 }, (_, i) => (
                      <Star key={i} className={`w-3 h-3 ${i < r.rating ? 'fill-current' : 'opacity-30'}`} />
                    ))}
                  </span>
                </div>
                <p className="text-[11px] text-[#9C8B8E] mt-0.5">{r.date}</p>
                {r.comment && <p className="text-sm text-[#4D1F22] mt-2 whitespace-pre-line">{r.comment}</p>}
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
};

const BackButton: React.FC<{ onBack: () => void }> = ({ onBack }) => (
  <button
    type="button"
    onClick={onBack}
    className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#4D1F22] cursor-pointer"
  >
    <ArrowLeft className="w-3.5 h-3.5" /> Quay lại bản đồ
  </button>
);
