import React, { useState, useRef, useEffect } from 'react';
import {
  MapPin,
  DollarSign,
  Utensils,
  Sliders,
  Check,
  AlertCircle,
  Loader2,
  RefreshCw,
  ChevronDown,
  Clock,
  Navigation,
  ExternalLink,
  Compass,
  ShoppingCart,
  ArrowRight,
  ArrowLeft,
  Users,
  Store,
  Map as MapIcon,
  CreditCard,
  Heart,
  Bookmark,
  X
} from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { getFavorites, addFavorite, removeFavorite } from '../../services/favoriteApi';
import { createSavedItinerary } from '../../services/itineraryApi';
import { Restaurant, Itinerary } from '../../types';
import { RestaurantCard } from '../recommendation/RestaurantCard';
import { MOCK_RESTAURANTS } from '../../data/mockRestaurants';
import {
  getRecommendations,
  generateItinerary,
  RecommendationRequest,
  ItineraryRequest,
  ItineraryData,
  ApiError
} from '../../services/recommendationApi';
import { LocationCombobox } from './LocationCombobox';
import { ItineraryMap } from './ItineraryMap';
import { HCM_LOCATIONS, LocationItem } from '../../data/hcmLocations';
import { SelectionCartDrawer } from './SelectionCartDrawer';
import { ManualRouteMapView } from './ManualRouteMapView';

interface ItineraryPlannerProps {
  onOpenRouteMap?: (itinerary: Itinerary) => void;
  onSelectRestaurant?: (restaurant: Restaurant) => void;
  onNavigateAuth?: () => void;
}

export const ItineraryPlanner: React.FC<ItineraryPlannerProps> = ({
  onSelectRestaurant,
  onNavigateAuth
}) => {
  // =========================================================================
  // VIEW MODE: 'explore' (Step 1 & 2) | 'manual_map' (Step 4) | 'ai_itinerary' (Step 3 & 4)
  // =========================================================================
  const [viewMode, setViewMode] = useState<'explore' | 'manual_map' | 'ai_itinerary'>('explore');

  // =========================================================================
  // STATE BƯỚC 1: HỒ SƠ HAI NGƯỜI & NGÂN SÁCH CHUNG
  // =========================================================================
  const defaultLocA = HCM_LOCATIONS.find((l) => l.id === 'district-q1') || HCM_LOCATIONS[0];
  const defaultLocB = HCM_LOCATIONS.find((l) => l.id === 'district-binh-thanh') || HCM_LOCATIONS[1];

  const [personA, setPersonA] = useState({
    name: '',
    location: defaultLocA as LocationItem,
    foodPriority: 50 // 50% Đồ ăn, 50% Không gian
  });

  const [personB, setPersonB] = useState({
    name: '',
    location: defaultLocB as LocationItem,
    foodPriority: 50 // 50% Đồ ăn, 50% Không gian
  });

  const [isAdvancedOpen, setIsAdvancedOpen] = useState<boolean>(false);
  const [coupleBudget, setCoupleBudget] = useState<number>(800000);
  const [budgetInputStr, setBudgetInputStr] = useState<string>('800.000');
  const [budgetValidationError, setBudgetValidationError] = useState<string | null>(null);

  const handleBudgetInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const rawValue = e.target.value;
    const cleanDigits = rawValue.replace(/\D/g, '');

    if (cleanDigits === '') {
      setBudgetInputStr('');
      setCoupleBudget(0);
      setBudgetValidationError('Vui lòng nhập số tiền');
      return;
    }

    const parsed = parseInt(cleanDigits, 10);
    if (isNaN(parsed) || parsed < 0) {
      setBudgetValidationError('Số tiền không hợp lệ');
      return;
    }

    setBudgetInputStr(parsed.toLocaleString('vi-VN'));
    setCoupleBudget(parsed);

    if (parsed <= 0) {
      setBudgetValidationError('Ngân sách phải lớn hơn 0 đ');
    } else if (parsed > 100000000) {
      setBudgetValidationError('Ngân sách tối đa 100.000.000 đ');
    } else {
      setBudgetValidationError(null);
    }
  };

  const handleBudgetInputBlur = () => {
    if (!budgetInputStr.trim() || coupleBudget <= 0) {
      if (coupleBudget <= 0) {
        setBudgetValidationError('Ngân sách phải lớn hơn 0 đ');
      }
    } else {
      setBudgetInputStr(coupleBudget.toLocaleString('vi-VN'));
    }
  };

  const handleBudgetStep = (delta: number) => {
    const current = typeof coupleBudget === 'number' && !isNaN(coupleBudget) ? coupleBudget : 0;
    const nextVal = Math.max(0, current + delta);
    setCoupleBudget(nextVal);
    setBudgetInputStr(nextVal.toLocaleString('vi-VN'));
    if (nextVal <= 0) {
      setBudgetValidationError('Ngân sách phải lớn hơn 0 đ');
    } else if (nextVal > 100000000) {
      setBudgetValidationError('Ngân sách tối đa 100.000.000 đ');
    } else {
      setBudgetValidationError(null);
    }
  };

  // Mặc định ô mô tả sở thích để trống theo yêu cầu người dùng
  const [searchQuery, setSearchQuery] = useState<string>('');

  // =========================================================================
  // STATE BƯỚC 2: KẾT QUẢ GỢI Ý & GIỎ CHỌN QUÁN (RESTAURANT SELECTION CART)
  // =========================================================================
  const [isLoading, setIsLoading] = useState<boolean>(false);
  const [hasSearched, setHasSearched] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [recommendations, setRecommendations] = useState<Restaurant[]>([]);
  const [fairnessScore, setFairnessScore] = useState<number | null>(null);

  // Giỏ chọn quán tự do (Tối đa 3 quán)
  const [selectedCart, setSelectedCart] = useState<Restaurant[]>([]);
  const [isCartDrawerOpen, setIsCartDrawerOpen] = useState<boolean>(false);
  const [cartAlert, setCartAlert] = useState<string | null>(null);

  const resultsRef = useRef<HTMLDivElement | null>(null);

  // =========================================================================
  // STATE BƯỚC 3: AI ITINERARY (1 CỐ ĐỊNH + 2 VỆ TINH)
  // =========================================================================
  const { isAuthenticated } = useAuth();
  const [userFavorites, setUserFavorites] = useState<Map<string, number>>(new Map());
  const [isSavingItinerary, setIsSavingItinerary] = useState(false);
  const [isItinerarySaved, setIsItinerarySaved] = useState(false);
  const [plannerToast, setPlannerToast] = useState<string | null>(null);

  const showPlannerToast = (msg: string) => {
    setPlannerToast(msg);
    setTimeout(() => setPlannerToast(null), 4000);
  };

  // Đồng bộ danh sách quán yêu thích khi đăng nhập
  useEffect(() => {
    if (isAuthenticated) {
      getFavorites()
        .then((favs) => {
          const map = new Map<string, number>();
          favs.forEach((f) => map.set(f.restaurant_id, f.id));
          setUserFavorites(map);
        })
        .catch(() => {});
    } else {
      setUserFavorites(new Map());
    }
  }, [isAuthenticated]);

  const handleToggleFavorite = async (restaurant: Restaurant, e: React.MouseEvent) => {
    e.stopPropagation();
    if (!isAuthenticated) {
      showPlannerToast('Vui lòng đăng nhập để lưu quán ăn yêu thích.');
      if (onNavigateAuth) {
        setTimeout(() => onNavigateAuth(), 1200);
      }
      return;
    }

    const existingId = userFavorites.get(restaurant.id);
    if (existingId) {
      try {
        await removeFavorite(existingId);
        setUserFavorites((prev) => {
          const next = new Map(prev);
          next.delete(restaurant.id);
          return next;
        });
        showPlannerToast(`Đã xóa "${restaurant.name}" khỏi danh sách yêu thích.`);
      } catch (err: any) {
        showPlannerToast(err.message || 'Không thể xóa quán yêu thích.');
      }
    } else {
      try {
        const fav = await addFavorite({
          restaurant_id: restaurant.id,
          restaurant_name: restaurant.name,
          district: restaurant.district,
          address: restaurant.address,
          category: restaurant.category,
          image_url: restaurant.image_url,
          price_min: restaurant.price_min,
          price_max: restaurant.price_max,
          community_stars: restaurant.community_stars || undefined
        });
        setUserFavorites((prev) => {
          const next = new Map(prev);
          next.set(restaurant.id, fav.id);
          return next;
        });
        showPlannerToast(`Đã thêm "${restaurant.name}" vào danh sách yêu thích!`);
      } catch (err: any) {
        showPlannerToast(err.message || 'Không thể lưu quán yêu thích.');
      }
    }
  };

  const handleSaveItinerary = async () => {
    if (!itinerary) return;
    if (!isAuthenticated) {
      showPlannerToast('Vui lòng đăng nhập để lưu lịch trình vào tài khoản.');
      if (onNavigateAuth) {
        setTimeout(() => onNavigateAuth(), 1200);
      }
      return;
    }

    setIsSavingItinerary(true);
    try {
      await createSavedItinerary({
        title: `Lịch trình hẹn hò ${itinerary.total_stops} chặng — ${selectedAnchorRestaurant?.name || 'Sài Gòn'}`,
        trip_date: itinerary.date || new Date().toLocaleDateString('vi-VN'),
        start_time: itinerary.start_time,
        total_stops: itinerary.total_stops,
        total_cost_min: itinerary.total_cost_couple_min || undefined,
        total_cost_max: itinerary.total_cost_couple_max || undefined,
        total_distance_km: itinerary.total_haversine_distance_km,
        itinerary_data: itinerary
      });
      setIsItinerarySaved(true);
      showPlannerToast('Đã lưu lịch trình thành công vào Hồ sơ cá nhân!');
    } catch (err: any) {
      showPlannerToast(err.message || 'Không thể lưu lịch trình.');
    } finally {
      setIsSavingItinerary(false);
    }
  };

  const [selectedAnchorRestaurant, setSelectedAnchorRestaurant] = useState<Restaurant | null>(null);
  const [itinerary, setItinerary] = useState<ItineraryData | null>(null);
  const [selectedMapStopOrder, setSelectedMapStopOrder] = useState<number | null>(1);
  const [isGeneratingItinerary, setIsGeneratingItinerary] = useState<boolean>(false);
  const [itineraryError, setItineraryError] = useState<string | null>(null);
  const [excludedSatelliteIds, setExcludedSatelliteIds] = useState<string[]>([]);
  const itineraryRef = useRef<HTMLDivElement | null>(null);

  // =========================================================================
  // XỬ LÝ TÌM KIẾM QUÁN (BƯỚC 1 -> BƯỚC 2)
  // =========================================================================
  const handleStartRecommendation = async (useFallbackMock = false) => {
    if (!coupleBudget || isNaN(coupleBudget) || coupleBudget <= 0) {
      setErrorMessage('Vui lòng nhập ngân sách dự kiến hợp lệ cho cả hai bạn.');
      return;
    }

    if (coupleBudget < 20000) {
      setErrorMessage('Tổng ngân sách dự kiến cho cả hai tối thiểu là 20.000 VNĐ.');
      return;
    }

    if (coupleBudget > 100000000) {
      setErrorMessage('Tổng ngân sách dự kiến cho cả hai tối đa là 100.000.000 VNĐ.');
      return;
    }

    setErrorMessage(null);
    setIsLoading(true);

    const displayNameA = personA.name.trim() || 'Bạn A';
    const displayNameB = personB.name.trim() || 'Bạn B';

    const coordsA = {
      lat: personA.location.latitude,
      lng: personA.location.longitude
    };
    const coordsB = {
      lat: personB.location.latitude,
      lng: personB.location.longitude
    };

    const foodWeightA = personA.foodPriority / 100;
    const foodWeightB = personB.foodPriority / 100;
    const perPersonBudget = Math.round(coupleBudget / 2);

    // Development tự động kích hoạt Sandbox V1 (3.072 địa điểm)
    const isDev = Boolean(import.meta.env.DEV);

    // Xử lý query: Nếu người dùng nhập sở thích, gửi nguyên văn.
    // Nếu để trống, dùng query trung tính theo địa bàn xuất phát (không áp đặt gu lãng mạn chủ quan).
    const districtA = personA.location.district?.trim();
    const districtB = personB.location.district?.trim();
    let neutralDistrict = 'TP.HCM';
    if (districtA && districtB && districtA === districtB) {
      neutralDistrict = districtA;
    } else if (districtA && districtB) {
      neutralDistrict = `${districtA} và ${districtB}`;
    } else if (districtA || districtB) {
      neutralDistrict = districtA || districtB;
    }
    const effectiveQuery = searchQuery.trim() || `Quán ăn khu vực ${neutralDistrict}`;

    const requestPayload: RecommendationRequest = {
      query: effectiveQuery,
      person_a: {
        name: displayNameA,
        district: personA.location.district,
        latitude: coordsA.lat,
        longitude: coordsA.lng,
        budget_max: perPersonBudget,
        weights: {
          couple_score: 0.5,
          price_fit: 0.2,
          distance_km: 0.15,
          semantic_match: 0.15,
          personality_fit: foodWeightA
        }
      },
      person_b: {
        name: displayNameB,
        district: personB.location.district,
        latitude: coordsB.lat,
        longitude: coordsB.lng,
        budget_max: perPersonBudget,
        weights: {
          couple_score: 0.5,
          price_fit: 0.2,
          distance_km: 0.15,
          semantic_match: 0.15,
          personality_fit: foodWeightB
        }
      },
      limit: 10,
      use_llm: false,
      sandbox_v1: isDev
    };

    if (useFallbackMock) {
      setTimeout(() => {
        const enrichedMock = MOCK_RESTAURANTS.map((r, idx) => ({
          ...r,
          rank: idx + 1,
          person_a_name: displayNameA,
          person_b_name: displayNameB,
          person_a_score: r.food_score,
          person_b_score: r.date_score
        }));
        setRecommendations(enrichedMock);
        setFairnessScore(92);
        setHasSearched(true);
        setIsLoading(false);
        setTimeout(() => {
          resultsRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }, 150);
      }, 600);
      return;
    }

    try {
      const response = await getRecommendations(requestPayload);
      setRecommendations(response.restaurants);
      setFairnessScore(
        response.querySummary?.fairness_score
          ? Math.round(response.querySummary.fairness_score * 100)
          : 90
      );
      setHasSearched(true);
      setIsLoading(false);

      setTimeout(() => {
        resultsRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }, 150);
    } catch (err: unknown) {
      setIsLoading(false);
      const errMsg =
        err instanceof ApiError || err instanceof Error
          ? err.message
          : 'Không thể kết nối đến máy chủ AI. Vui lòng thử lại hoặc dùng dữ liệu mẫu.';
      setErrorMessage(errMsg);
    }
  };

  // =========================================================================
  // XỬ LÝ GIỎ LỰA CHỌN QUÁN (RESTAURANT SELECTION CART)
  // =========================================================================
  const handleToggleCart = (restaurant: Restaurant) => {
    setCartAlert(null);
    const exists = selectedCart.some((v) => v.id === restaurant.id);
    if (exists) {
      setSelectedCart(selectedCart.filter((v) => v.id !== restaurant.id));
    } else {
      if (selectedCart.length >= 3) {
        setCartAlert('Bạn chỉ có thể chọn tối đa 3 địa điểm cho một buổi hẹn.');
        setTimeout(() => setCartAlert(null), 4000);
        return;
      }
      setSelectedCart([...selectedCart, restaurant]);
    }
  };

  const handleRemoveFromCart = (restaurantId: string) => {
    setSelectedCart(selectedCart.filter((v) => v.id !== restaurantId));
  };

  // Đồng nhất 2 nút "Xem bản đồ" và "Xác nhận & Mở bản đồ"
  const handleConfirmAndOpenMap = () => {
    if (selectedCart.length === 0) return;
    setIsCartDrawerOpen(false);
    setViewMode('manual_map');
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  // =========================================================================
  // XỬ LÝ LẬP LỊCH TRÌNH TỰ ĐỘNG AI TỪ 1 QUÁN CỐ ĐỊNH (MODE B)
  // =========================================================================
  const handleGenerateAiItineraryFromAnchor = async (anchor: Restaurant, isRegenerate = false) => {
    setSelectedAnchorRestaurant(anchor);
    setIsGeneratingItinerary(true);
    setItineraryError(null);
    setViewMode('ai_itinerary');
    window.scrollTo({ top: 0, behavior: 'smooth' });

    let currentExcludes = excludedSatelliteIds;
    if (isRegenerate && itinerary) {
      const currentSatelliteIds = itinerary.stops
        .filter((s) => !s.is_fixed)
        .map((s) => s.restaurant_id);
      currentExcludes = Array.from(new Set([...excludedSatelliteIds, ...currentSatelliteIds]));
      setExcludedSatelliteIds(currentExcludes);
    }

    const perPersonBudget = Math.round(coupleBudget / 2);
    const isDev = Boolean(import.meta.env.DEV);

    const districtA = personA.location.district?.trim();
    const neutralDistrict = districtA || 'TP.HCM';
    const effectiveItineraryQuery = searchQuery.trim() || `Lịch trình quán ăn khu vực ${neutralDistrict}`;

    const payload: ItineraryRequest = {
      fixed_restaurant_id: anchor.id,
      num_stops: 3,
      start_time: '18:00',
      total_budget_couple: coupleBudget,
      exclude_ids: currentExcludes,
      target_vibes: searchQuery.trim() ? [searchQuery.trim()] : [],
      query: effectiveItineraryQuery,
      person_a: {
        name: personA.name.trim() || 'Bạn A',
        district: personA.location.district,
        latitude: personA.location.latitude,
        longitude: personA.location.longitude,
        budget_max: perPersonBudget
      },
      person_b: {
        name: personB.name.trim() || 'Bạn B',
        district: personB.location.district,
        latitude: personB.location.latitude,
        longitude: personB.location.longitude,
        budget_max: perPersonBudget
      },
      sandbox_v1: isDev
    };

    try {
      const res = await generateItinerary(payload);
      setItinerary(res);
      setSelectedMapStopOrder(1);
      setIsGeneratingItinerary(false);
      setTimeout(() => {
        itineraryRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }, 150);
    } catch (err: unknown) {
      setIsGeneratingItinerary(false);
      const msg = err instanceof ApiError || err instanceof Error ? err.message : 'Không thể sinh lịch trình hẹn hò.';
      setItineraryError(msg);
    }
  };

  // =========================================================================
  // RENDER: VIEW MODE 'manual_map' (BƯỚC 4 MAP VIEW 1-3 QUÁN ĐÃ CHỌN)
  // =========================================================================
  if (viewMode === 'manual_map') {
    return (
      <div className="min-h-screen bg-[#FFF9F7] text-[#30282A] pt-24 sm:pt-28 pb-16 px-4 sm:px-6 max-w-[1280px] mx-auto">
        <ManualRouteMapView
          venues={selectedCart}
          onBackToSelection={() => {
            setViewMode('explore');
            window.scrollTo({ top: 0, behavior: 'smooth' });
          }}
          onNavigateAuth={onNavigateAuth}
        />
      </div>
    );
  }

  // =========================================================================
  // RENDER: VIEW MODE 'ai_itinerary' (LỊCH TRÌNH AI 3 CHẶNG CÓ CỐ ĐỊNH QUÁN)
  // =========================================================================
  if (viewMode === 'ai_itinerary') {
    return (
      <div className="min-h-screen bg-[#FFF9F7] text-[#30282A] pt-24 sm:pt-28 pb-16 px-4 sm:px-6 max-w-[1240px] mx-auto">
        {/* Nút quay lại Explore */}
        <div className="mb-6 flex items-center justify-between">
          <button
            type="button"
            onClick={() => {
              setViewMode('explore');
              window.scrollTo({ top: 0, behavior: 'smooth' });
            }}
            className="inline-flex items-center gap-2 text-xs font-mono uppercase tracking-wider text-[#7A5E61] hover:text-[#B83E4D] transition-colors py-2 px-3.5 rounded-xl border border-[#EBDAD7] bg-white cursor-pointer shadow-2xs"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            <span>Quay lại chọn quán</span>
          </button>

          <span className="text-[11px] font-mono text-[#7A5E61]">
            Lịch trình 3 chặng
          </span>
        </div>

        {/* Toast thông báo Lưu lịch trình / Quán */}
        {plannerToast && (
          <div className="mb-6 p-4 bg-[#F2F8F5] border border-[#CDE5D8] text-[#1E5638] rounded-xl text-xs flex items-center justify-between shadow-xs animate-in fade-in duration-200">
            <div className="flex items-center gap-2.5">
              <Check className="w-4 h-4 text-[#1E5638] shrink-0" />
              <span>{plannerToast}</span>
            </div>
            <button
              onClick={() => setPlannerToast(null)}
              className="text-[#1E5638] hover:text-black cursor-pointer p-1"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        )}

        {/* Loading state */}
        {isGeneratingItinerary && (
          <div className="bg-white border border-[#EBDAD7] rounded-[20px] p-10 text-center my-8 shadow-xs">
            <Loader2 className="w-8 h-8 animate-spin text-[#B83E4D] mx-auto mb-3" />
            <h3 className="font-playfair text-xl font-bold text-[#4D1F22] mb-1">
              Đang thiết kế lịch trình...
            </h3>
            <p className="text-xs text-[#7A5E61]">
              Quán chính "{selectedAnchorRestaurant?.name}" và gợi ý các điểm hẹn kế tiếp phù hợp.
            </p>
          </div>
        )}

        {/* Error state */}
        {itineraryError && (
          <div className="bg-[#FDEEED] border border-[#F4CBC6] rounded-xl p-4 mb-6 flex items-center justify-between gap-3 text-xs text-[#B83E4D]">
            <div className="flex items-center gap-2">
              <AlertCircle className="w-4 h-4 text-[#B83E4D] shrink-0" />
              <span>{itineraryError}</span>
            </div>
            <button
              type="button"
              onClick={() => {
                if (selectedAnchorRestaurant) {
                  handleGenerateAiItineraryFromAnchor(selectedAnchorRestaurant, false);
                }
              }}
              className="bg-[#B83E4D] hover:bg-[#982E3D] text-white font-medium px-3 py-1.5 rounded-lg text-[11px] cursor-pointer"
            >
              Thử lại
            </button>
          </div>
        )}

        {/* Itinerary result display */}
        {itinerary && !isGeneratingItinerary && (
          <div ref={itineraryRef} className="space-y-6">
            <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 pb-4 border-b border-[#EBDAD7]">
              <div>
                <span className="text-[10px] font-mono uppercase tracking-widest text-[#B83E4D] font-bold block mb-1">
                  LỊCH TRÌNH ĐÃ THIẾT KẾ
                </span>
                <h1 className="font-playfair text-2xl sm:text-3xl font-bold text-[#4D1F22] tracking-tight">
                  LỊCH TRÌNH HẸN HÒ TRỌN GÓI
                </h1>
                <p className="text-xs text-[#7A5E61] mt-1">
                  {itinerary.message}
                </p>
              </div>

              <div className="flex items-center gap-2 self-start sm:self-auto shrink-0">
                <span className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full text-[11px] font-mono font-bold bg-[#FDEEED] text-[#B83E4D] border border-[#F4CBC6]">
                  {itinerary.total_stops} CHẶNG • {itinerary.status === 'OPTIMIZED_2_STOPS' ? 'TỐI ƯU 2 CHẶNG' : 'TRỌN GÓI'}
                </span>
              </div>
            </div>

            {/* Danh sách các chặng */}
            <div className="space-y-4">
              {itinerary.stops.map((stop, sIdx) => {
                const isAnchor = stop.is_fixed;
                const isMapSelected = selectedMapStopOrder === stop.stop_order;
                return (
                  <div key={stop.stop_order} className="relative">
                    {sIdx > 0 && (
                      <div className="flex items-center gap-3 py-2 px-6">
                        <div className="w-0.5 h-6 bg-[#B83E4D]/30 mx-3" />
                        <div className="inline-flex items-center gap-1.5 text-[11px] font-mono bg-white text-[#7A5E61] px-3 py-1 rounded-full border border-[#EBDAD7] shadow-2xs">
                          <Navigation className="w-3 h-3 text-[#B83E4D]" />
                          <span>
                            Di chuyển: {stop.haversine_distance_from_previous_km ?? 0} km • Đệm {stop.travel_buffer_minutes} phút
                          </span>
                        </div>
                      </div>
                    )}

                    <div
                      onClick={() => setSelectedMapStopOrder(stop.stop_order)}
                      className={`border rounded-[16px] p-5 sm:p-6 transition-all cursor-pointer ${isMapSelected
                          ? 'bg-[#FDEEED] border-[#B83E4D] ring-2 ring-[#B83E4D]/20 shadow-md'
                          : isAnchor
                            ? 'bg-white border-[#B83E4D]/40 hover:border-[#B83E4D] shadow-xs'
                            : 'bg-white border-[#EBDAD7] hover:border-[#D9C4C0] shadow-2xs'
                        }`}
                    >
                      <div className="flex flex-col sm:flex-row sm:items-start justify-between gap-3 mb-3">
                        <div className="flex items-start gap-3">
                          <div
                            className={`w-7 h-7 rounded-full flex items-center justify-center font-mono font-bold text-xs shrink-0 ${isAnchor
                                ? 'bg-[#B83E4D] text-white'
                                : 'bg-[#4D1F22] text-white'
                              }`}
                          >
                            {stop.stop_order}
                          </div>
                          <div>
                            <div className="flex flex-wrap items-center gap-2 mb-1">
                              <span
                                className={`text-[10px] uppercase font-mono tracking-wider font-bold px-2 py-0.5 rounded-full ${isAnchor
                                    ? 'bg-[#FDEEED] text-[#B83E4D] border border-[#F4CBC6]'
                                    : 'bg-[#F9EEEB] text-[#7A5E61] border border-[#EBDAD7]'
                                  }`}
                              >
                                {isAnchor ? 'QUÁN CHÍNH' : 'ĐIỂM TIẾP THEO'}
                              </span>
                              <span className="text-xs font-semibold text-[#7A5E61]">
                                {stop.role_title}
                              </span>
                              {isMapSelected && (
                                <span className="text-[10px] font-mono font-semibold bg-[#B83E4D] text-white px-2 py-0.5 rounded-full inline-flex items-center gap-1 shadow-2xs">
                                  <MapPin className="w-2.5 h-2.5" />
                                  Đang chọn trên bản đồ
                                </span>
                              )}
                            </div>
                            <h3 className="font-playfair text-lg sm:text-xl font-bold text-[#4D1F22]">
                              {stop.name}
                            </h3>
                            <p className="text-xs text-[#7A5E61] mt-0.5">
                              {stop.address ? `${stop.address}, ` : ''}{stop.district}
                              {stop.place_category && ` • ${stop.place_category}`}
                            </p>
                          </div>
                        </div>

                        <div className="flex flex-col sm:items-end gap-1.5 shrink-0">
                          <div className="inline-flex items-center gap-1.5 text-xs font-mono font-medium text-[#4D1F22] bg-[#F9EEEB] px-2.5 py-1 rounded-lg border border-[#EBDAD7]">
                            <Clock className="w-3.5 h-3.5 text-[#B83E4D]" />
                            <span>{stop.scheduled_start_time} - {stop.scheduled_end_time}</span>
                          </div>
                        </div>
                      </div>

                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 pt-3 border-t border-[#EBDAD7] text-xs">
                        <div className="flex items-center gap-2">
                          <span className="font-mono text-[#7A5E61] uppercase text-[10px]">Đánh giá:</span>
                          {stop.community_stars !== null && stop.community_stars !== undefined ? (
                            <span className="font-mono font-medium text-[#30282A] flex items-center gap-1">
                              <span className="text-[#D4A359]">★ {Number(stop.community_stars).toFixed(1)}/5</span>
                              {stop.review_count > 0 && (
                                <span className="text-[#7A5E61]">({stop.review_count} đánh giá)</span>
                              )}
                            </span>
                          ) : (
                            <span className="text-[#7A5E61] italic">Chưa có đánh giá</span>
                          )}
                        </div>

                        <div className="flex items-center gap-2">
                          <span className="font-mono text-[#7A5E61] uppercase text-[10px]">Dự toán:</span>
                          {stop.is_price_available && stop.cost_couple_estimated ? (
                            <span className="font-mono font-bold text-[#B83E4D]">
                              ~{stop.cost_couple_estimated.toLocaleString('vi-VN')} đ (2 người)
                            </span>
                          ) : (
                            <span className="text-[#7A5E61] italic">Chưa rõ giá</span>
                          )}
                        </div>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>

            {/* Map View */}
            <div className="mt-8">
              <ItineraryMap
                stops={itinerary.stops}
                selectedStopOrder={selectedMapStopOrder}
                onSelectStop={(order) => setSelectedMapStopOrder(order)}
                googleMapsUrl={itinerary.google_maps_full_route_url}
                disclaimer={itinerary.google_maps_disclaimer}
                height="420px"
              />
            </div>

            {/* Thao tác Lịch trình */}
            <div className="bg-white border border-[#EBDAD7] rounded-[20px] p-5 sm:p-6 space-y-4 shadow-xs">
              <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3">
                <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-3">
                  <button
                    type="button"
                    onClick={() => {
                      if (selectedAnchorRestaurant) {
                        handleGenerateAiItineraryFromAnchor(selectedAnchorRestaurant, true);
                      }
                    }}
                    disabled={isGeneratingItinerary}
                    className="bg-white border border-[#B83E4D] text-[#B83E4D] hover:bg-[#FDEEED] text-xs font-semibold uppercase tracking-wider px-5 py-3 rounded-xl inline-flex items-center justify-center gap-2 cursor-pointer transition-colors disabled:opacity-50"
                  >
                    <RefreshCw className={`w-3.5 h-3.5 ${isGeneratingItinerary ? 'animate-spin' : ''}`} />
                    <span>Đổi lịch trình khác</span>
                  </button>

                  <button
                    type="button"
                    onClick={handleSaveItinerary}
                    disabled={isSavingItinerary || isItinerarySaved}
                    className={`text-xs font-semibold uppercase tracking-wider px-5 py-3 rounded-xl inline-flex items-center justify-center gap-2 cursor-pointer transition-all ${
                      isItinerarySaved
                        ? 'bg-[#F2F8F5] text-[#1E5638] border border-[#CDE5D8]'
                        : 'bg-[#B83E4D] hover:bg-[#982E3D] text-white shadow-xs'
                    }`}
                  >
                    {isSavingItinerary ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : isItinerarySaved ? (
                      <Check className="w-3.5 h-3.5 text-[#1E5638]" />
                    ) : (
                      <Bookmark className="w-3.5 h-3.5" />
                    )}
                    <span>{isItinerarySaved ? '✓ Đã lưu lịch trình' : 'Lưu lịch trình'}</span>
                  </button>
                </div>

                <a
                  href={itinerary.google_maps_full_route_url}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="bg-[#D97732] hover:bg-[#BB5C22] active:scale-[0.98] text-white text-xs font-semibold uppercase tracking-wider px-5 py-3 rounded-xl shadow-[0_2px_12px_rgba(217,119,50,0.3)] hover:shadow-[0_4px_16px_rgba(217,119,50,0.4)] inline-flex items-center justify-center gap-2 cursor-pointer transition-all duration-200"
                >
                  <Navigation className="w-3.5 h-3.5 text-white" />
                  <span>Đường đi Google Maps</span>
                  <ExternalLink className="w-3.5 h-3.5 opacity-90" />
                </a>
              </div>
            </div>
          </div>
        )}
      </div>
    );
  }

  // =========================================================================
  // RENDER: VIEW MODE 'explore' (STEP 1 & STEP 2 VỚI RESTAURANT CART)
  // =========================================================================
  return (
    <section className="min-h-screen bg-[#FFF9F7] text-[#30282A] relative overflow-x-hidden">
      {/* ========================================================= */}
      {/* BACKGROUND DECORATIONS (Bóng hoa giấy & Hai biểu tượng kiến trúc Sài Gòn) */}
      {/* ========================================================= */}
      {/* Hoa giấy rực rỡ rủ từ góc trên bên trái */}
      <div
        className="absolute top-0 left-0 w-44 sm:w-60 lg:w-72 h-auto pointer-events-none opacity-95 z-0 select-none"
        aria-hidden="true"
      >
        <img
          src="/picture/sunlight-leaves.png"
          alt="Hoa giấy Sài Gòn"
          className="w-full h-auto drop-shadow-sm filter contrast-120 saturate-115"
        />
      </div>

      {/* Trang trí bên trái: Nhà thờ Đức Bà Sài Gòn cổ kính trong nắng ấm (ẩn mobile) */}
      <div
        className="fixed top-1/4 -left-6 lg:left-2 w-48 sm:w-56 lg:w-64 h-auto pointer-events-none opacity-80 hover:opacity-95 z-0 select-none transition-all duration-300 hidden md:block filter contrast-120 saturate-115 drop-shadow-md"
        aria-hidden="true"
      >
        <img
          src="/picture/saigon-deco-left.png"
          alt="Nhà thờ Đức Bà Sài Gòn"
          className="w-full h-auto"
        />
      </div>

      {/* Trang trí bên phải: Kiến trúc Chợ Bến Thành biểu tượng hoa giấy (ẩn mobile) */}
      <div
        className="fixed top-1/4 -right-6 lg:right-2 w-48 sm:w-56 lg:w-64 h-auto pointer-events-none opacity-80 hover:opacity-95 z-0 select-none transition-all duration-300 hidden md:block filter contrast-120 saturate-115 drop-shadow-md"
        aria-hidden="true"
      >
        <img
          src="/picture/saigon-deco-right.png"
          alt="Chợ Bến Thành"
          className="w-full h-auto"
        />
      </div>

      {/* ========================================================= */}
      {/* FLOATING SELECTION CART (Luôn hiển thị khi cuộn trang)    */}
      {/* Mobile: ngay dưới nút menu ba gạch, sát mép phải          */}
      {/* Desktop: góc phải dưới thanh điều hướng                    */}
      {/* ========================================================= */}
      <aside
        aria-label="Giỏ địa điểm hẹn hò"
        className="fixed top-[66px] sm:top-[74px] md:top-[80px] right-2.5 sm:right-4 md:right-8 z-40"
      >
        <button
          type="button"
          id="selection-cart-button"
          onClick={() => setIsCartDrawerOpen(true)}
          className={`group relative flex items-center gap-1.5 sm:gap-2.5 py-2 px-3 sm:py-2.5 sm:px-4 rounded-full border shadow-lg backdrop-blur-md transition-all duration-300 cursor-pointer select-none active:scale-95 ${selectedCart.length > 0
              ? 'bg-white/95 border-[#B83E4D] ring-2 ring-[#B83E4D]/20 text-[#B83E4D] shadow-[0_4px_24px_rgba(184,62,77,0.25)]'
              : 'bg-white/90 border-[#EBDAD7] text-[#7A5E61] hover:border-[#B83E4D]/50 hover:text-[#4D1F22]'
            }`}
          title={`Giỏ địa điểm hẹn hò (${selectedCart.length}/3)`}
        >
          <div className="relative flex items-center justify-center">
            <ShoppingCart
              className={`w-4 h-4 transition-transform group-hover:scale-110 ${selectedCart.length > 0 ? 'text-[#B83E4D]' : 'text-[#7A5E61]'
                }`}
            />
            {selectedCart.length > 0 && (
              <span className="absolute -top-1 -right-1 w-2 h-2 rounded-full bg-[#B83E4D] animate-ping" />
            )}
          </div>

          <span
            className={`text-[11px] font-mono font-bold px-1.5 py-0.2 rounded transition-colors ${selectedCart.length > 0
                ? 'bg-[#B83E4D] text-white'
                : 'bg-[#F9EEEB] text-[#7A5E61] border border-[#EBDAD7]'
              }`}
          >
            {selectedCart.length}/3
          </span>

          <span className="hidden sm:inline text-xs font-semibold font-sans">
            Giỏ quán
          </span>
        </button>
      </aside>

      {/* ========================================================= */}
      {/* HEADER SECTION (Warm Light Editorial)                     */}
      {/* ========================================================= */}
      <div className="pt-20 sm:pt-28 pb-8 sm:pb-10 border-b border-[#EBDAD7]/70 relative z-10 overflow-hidden">
        {/* HERO SAIGON SKYLINE BACKGROUND (Rõ nét, đậm chất Sài Gòn nhưng không làm rối chữ) */}
        <div
          className="absolute inset-0 w-full h-full pointer-events-none select-none z-0 overflow-hidden"
          aria-hidden="true"
        >
          <div
            className="w-full h-full bg-bottom bg-no-repeat bg-cover opacity-90 sm:opacity-95 filter contrast-125 saturate-120 brightness-102 transition-all duration-500"
            style={{
              backgroundImage: "url('/picture/saigon-hero-skyline.png')",
              maskImage: 'linear-gradient(to bottom, rgba(0,0,0,0.6) 0%, rgba(0,0,0,1) 35%, rgba(0,0,0,0.9) 70%, transparent 100%)',
              WebkitMaskImage: 'linear-gradient(to bottom, rgba(0,0,0,0.6) 0%, rgba(0,0,0,1) 35%, rgba(0,0,0,0.9) 70%, transparent 100%)'
            }}
          />
        </div>

        <div className="max-w-[1200px] mx-auto px-4 sm:px-6 relative z-10">
          {/* Toast thông báo lưu quán / lịch trình */}
          {plannerToast && (
            <div className="mb-6 p-4 bg-[#F2F8F5] border border-[#CDE5D8] text-[#1E5638] rounded-xl text-xs flex items-center justify-between shadow-xs animate-in fade-in duration-200">
              <div className="flex items-center gap-2.5">
                <Check className="w-4 h-4 text-[#1E5638] shrink-0" />
                <span>{plannerToast}</span>
              </div>
              <button
                onClick={() => setPlannerToast(null)}
                className="text-[#1E5638] hover:text-black cursor-pointer p-1"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
          )}

          <div className="text-center max-w-2xl mx-auto mb-6 sm:mb-7 relative">
            <div className="absolute -inset-x-8 -inset-y-4 bg-radial from-[#FFF9F7]/95 via-[#FFF9F7]/80 to-transparent blur-md -z-10 pointer-events-none" />
            <span className="text-[11px] font-mono uppercase tracking-[0.25em] text-[#B83E4D] block mb-2 font-bold relative z-10">
              TP. HỒ CHÍ MINH
            </span>

            <div className="flex items-center justify-center relative z-10">
              <h1 className="font-playfair text-3xl sm:text-5xl lg:text-6xl text-[#4D1F22] tracking-tight font-normal text-center">
                LỊCH TRÌNH HẸN HÒ
              </h1>
            </div>
          </div>

          {/* Dải 4 bước tiến trình trực quan sát ảnh mockup */}
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 sm:gap-4 max-w-4xl mx-auto pt-2">
            <div className="bg-[#FDEEED] text-[#B83E4D] border-2 border-[#E8A5A5] shadow-xs rounded-xl p-3 sm:p-4 text-center transition-all flex flex-col items-center justify-center">
              <div className="flex items-center gap-1.5 mb-1 text-[#B83E4D]">
                <Users className="w-4 h-4" />
                <span className="text-[10px] font-mono uppercase tracking-wider font-bold">BƯỚC 1</span>
              </div>
              <span className="text-xs sm:text-sm font-semibold text-[#4D1F22]">Nhập thông tin</span>
            </div>

            <div
              className={`rounded-xl p-3 sm:p-4 text-center border transition-all flex flex-col items-center justify-center ${hasSearched
                  ? 'bg-[#FDEEED] text-[#B83E4D] border-2 border-[#E8A5A5] shadow-xs'
                  : 'bg-white text-[#7A5E61] border-[#EBDAD7] hover:border-[#D9C4C0]'
                }`}
            >
              <div className="flex items-center gap-1.5 mb-1">
                <Store className="w-4 h-4" />
                <span className="text-[10px] font-mono uppercase tracking-wider font-bold">BƯỚC 2</span>
              </div>
              <span className="text-xs sm:text-sm font-semibold">Chọn Quán</span>
            </div>

            <div
              className={`rounded-xl p-3 sm:p-4 text-center border transition-all flex flex-col items-center justify-center ${selectedCart.length > 0 || itinerary
                  ? 'bg-[#FDEEED] text-[#B83E4D] border-2 border-[#E8A5A5] shadow-xs'
                  : 'bg-white text-[#7A5E61] border-[#EBDAD7] hover:border-[#D9C4C0]'
                }`}
            >
              <div className="flex items-center gap-1.5 mb-1">
                <Navigation className="w-4 h-4" />
                <span className="text-[10px] font-mono uppercase tracking-wider font-bold">BƯỚC 3</span>
              </div>
              <span className="text-xs sm:text-sm font-semibold">Xem Lịch Trình</span>
            </div>

            <div
              className={`rounded-xl p-3 sm:p-4 text-center border transition-all flex flex-col items-center justify-center ${selectedCart.length > 0
                  ? 'bg-[#FDEEED] text-[#B83E4D] border-2 border-[#E8A5A5] shadow-xs'
                  : 'bg-white text-[#7A5E61] border-[#EBDAD7] hover:border-[#D9C4C0]'
                }`}
            >
              <div className="flex items-center gap-1.5 mb-1">
                <MapIcon className="w-4 h-4" />
                <span className="text-[10px] font-mono uppercase tracking-wider font-bold">BƯỚC 4</span>
              </div>
              <span className="text-xs sm:text-sm font-semibold">Bản Đồ & Di Chuyển</span>
            </div>
          </div>
        </div>
      </div>

      {/* ========================================================= */}
      {/* MAIN CONTAINER: BƯỚC 1 FORM & BƯỚC 2 KẾT QUẢ              */}
      {/* ========================================================= */}
      <div className="py-10 sm:py-14 max-w-[1200px] mx-auto px-4 sm:px-6 relative z-10">
        {/* ======================================================= */}
        {/* BƯỚC 1: FORM NHẬP THÔNG TIN (THEO CHUẨN THIẾT KẾ MOCKUP) */}
        {/* ======================================================= */}
        <div className="bg-white border border-[#E5D0CB] p-6 sm:p-8 md:p-10 rounded-[24px] shadow-[0_10px_35px_rgba(77,31,34,0.06)] mb-12 sm:mb-16 relative">
          {/* Background Artwork Skyline Sài Gòn ở góc trên phải form card (rõ nét, hòa nền tự nhiên, bo góc riêng không clip dropdown) */}
          <div className="absolute inset-0 rounded-[24px] overflow-hidden pointer-events-none z-0" aria-hidden="true">
            <div
              className="absolute top-0 right-0 w-3/4 sm:w-1/2 md:w-5/12 h-44 sm:h-52 md:h-60 bg-no-repeat bg-right-top bg-contain opacity-95 transition-opacity filter contrast-125 saturate-120 brightness-102"
              style={{
                backgroundImage: "url('/picture/saigon-skyline.png')",
                maskImage: 'radial-gradient(ellipse at 85% 20%, black 55%, rgba(0,0,0,0.6) 75%, transparent 95%)',
                WebkitMaskImage: 'radial-gradient(ellipse at 85% 20%, black 55%, rgba(0,0,0,0.6) 75%, transparent 95%)'
              }}
            />
          </div>

          {/* Header của Form card */}
          <div className="border-b border-[#EBDAD7] pb-3 md:pb-4 mb-4 sm:mb-6 flex flex-col sm:flex-row sm:items-center justify-between gap-2 sm:gap-3 relative z-10">
            <div>
              <span className="inline-block bg-[#F9EEEB] text-[#B83E4D] border border-[#EBDAD7] text-[10px] sm:text-[11px] font-semibold uppercase tracking-wider px-2.5 sm:px-3 py-1 rounded-full md:mb-2">
                BƯỚC 1 / 4
              </span>
              {/* Tiêu đề & icon trái tim: Ẩn trên Mobile (< 768px) để không che tranh Sài Gòn, giữ nguyên trên Desktop/Tablet (md+) */}
              <div className="hidden md:flex items-center gap-2 sm:gap-2.5">
                <h2 className="font-playfair text-xl sm:text-2xl md:text-[32px] text-[#4D1F22] tracking-tight font-normal leading-snug sm:leading-tight">
                  Nhập thông tin
                </h2>
                {/* Biểu tượng trái tim đôi vẽ tay tinh tế */}
                <span className="text-[#E8A5A5] text-lg sm:text-2xl select-none" aria-hidden="true">
                  ♡
                </span>
              </div>
            </div>
          </div>

          {/* Hai cột Bạn A và Bạn B (Đảm bảo z-index cao hơn phần ngân sách bên dưới để dropdown không bị đè) */}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-6 sm:gap-8 mb-8 relative z-20">
            {/* Cột Bạn A */}
            <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-2xl p-4 sm:p-5 shadow-[0_2px_10px_rgba(77,31,34,0.03)] hover:border-[#D9C2BD] transition-all relative z-30 focus-within:z-40">
              <div className="flex items-center justify-between pb-3 mb-4 border-b border-[#E5D0CB]">
                <div className="flex items-center gap-2.5">
                  <div className="w-7 h-7 rounded-full bg-[#B83E4D] text-white text-xs font-mono font-bold flex items-center justify-center shadow-xs">
                    <MapPin className="w-3.5 h-3.5" />
                  </div>
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="font-sans font-bold text-sm sm:text-base text-[#4D1F22]">
                        Bạn A ở
                      </span>
                      <input
                        type="text"
                        value={personA.name}
                        onChange={(e) => setPersonA({ ...personA, name: e.target.value })}
                        className="text-[16px] sm:text-xs font-sans font-medium text-[#4D1F22] bg-white border border-[#E5D0CB] focus:border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]/20 focus:outline-none px-2.5 py-1 rounded-lg shadow-2xs w-28 sm:w-36"
                        placeholder="Tên của bạn"
                        title="Tên của bạn"
                      />
                    </div>
                    <span className="text-[11px] text-[#7A5E61] block">Khu vực sinh sống</span>
                  </div>
                </div>
              </div>

              <LocationCombobox
                value={personA.location}
                onChange={(loc) => setPersonA({ ...personA, location: loc })}
                partnerLabel="A"
                label="Địa điểm xuất phát"
                placeholder="Chọn quận / địa danh..."
              />
            </div>

            {/* Cột Bạn B */}
            <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-2xl p-4 sm:p-5 shadow-[0_2px_10px_rgba(77,31,34,0.03)] hover:border-[#D9C2BD] transition-all relative z-20 focus-within:z-40">
              <div className="flex items-center justify-between pb-3 mb-4 border-b border-[#E5D0CB]">
                <div className="flex items-center gap-2.5">
                  <div className="w-7 h-7 rounded-full bg-[#4D1F22] text-white text-xs font-mono font-bold flex items-center justify-center shadow-xs">
                    <MapPin className="w-3.5 h-3.5" />
                  </div>
                  <div>
                    <div className="flex items-center gap-2">
                      <span className="font-sans font-bold text-sm sm:text-base text-[#4D1F22]">
                        Bạn B ở
                      </span>
                      <input
                        type="text"
                        value={personB.name}
                        onChange={(e) => setPersonB({ ...personB, name: e.target.value })}
                        className="text-[16px] sm:text-xs font-sans font-medium text-[#4D1F22] bg-white border border-[#E5D0CB] focus:border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]/20 focus:outline-none px-2.5 py-1 rounded-lg shadow-2xs w-28 sm:w-36"
                        placeholder="Tên người ấy"
                        title="Tên người ấy"
                      />
                    </div>
                    <span className="text-[11px] text-[#7A5E61] block">Khu vực sinh sống</span>
                  </div>
                </div>
              </div>

              <LocationCombobox
                value={personB.location}
                onChange={(loc) => setPersonB({ ...personB, location: loc })}
                partnerLabel="B"
                label="Địa điểm xuất phát"
                placeholder="Chọn quận / địa danh..."
              />
            </div>
          </div>

          {/* Ngân sách chung cho cả hai (Thiết kế mới nhỏ gọn, ô nhập trực tiếp kèm nút tăng/giảm 50.000đ) */}
          <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-2xl p-4 sm:p-5 mb-8 relative z-10 shadow-[0_2px_10px_rgba(77,31,34,0.03)] hover:border-[#D9C2BD] transition-all">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 sm:gap-4">
              <div className="flex items-center gap-3">
                <div className="w-8 h-8 rounded-full bg-[#FDEEED] text-[#B83E4D] border border-[#F4CBC6] flex items-center justify-center shrink-0 shadow-2xs">
                  <CreditCard className="w-4 h-4" />
                </div>
                <div>
                  <h3 className="font-sans font-bold text-sm sm:text-base text-[#4D1F22]">
                    Ngân sách cho cả hai
                  </h3>
                  <p className="text-[11px] sm:text-xs text-[#7A5E61]">
                    Tổng chi phí dự kiến cho buổi hẹn (ăn uống, cà phê...)
                  </p>
                </div>
              </div>

              {/* Ô nhập tiền nhỏ gọn và nút tăng/giảm */}
              <div className="flex flex-col items-start sm:items-end">
                <div className="inline-flex items-center bg-white border border-[#D9C2BD] rounded-xl shadow-2xs overflow-hidden focus-within:border-[#B83E4D] focus-within:ring-2 focus-within:ring-[#B83E4D]/15 transition-all">
                  <input
                    type="text"
                    inputMode="numeric"
                    value={budgetInputStr}
                    onChange={handleBudgetInputChange}
                    onFocus={(e) => e.target.select()}
                    onBlur={handleBudgetInputBlur}
                    className="w-28 sm:w-32 py-2 pl-3 pr-1 text-right font-mono font-bold text-base sm:text-lg text-[#B83E4D] bg-transparent focus:outline-none"
                    placeholder="0"
                    aria-label="Ngân sách cho cả hai"
                  />
                  <span className="text-xs sm:text-sm font-semibold text-[#7A5E61] pr-2.5 select-none shrink-0 font-sans">
                    đ
                  </span>
                  <div className="w-[1px] h-6 bg-[#E5D0CB] shrink-0" />
                  <div className="flex items-center shrink-0">
                    <button
                      type="button"
                      onClick={() => handleBudgetStep(-50000)}
                      disabled={coupleBudget <= 0}
                      className="w-8 sm:w-8.5 h-10 flex items-center justify-center text-xs text-[#7A5E61] hover:text-[#B83E4D] hover:bg-[#FDEEED] active:bg-[#F9D5D1] disabled:opacity-30 disabled:pointer-events-none transition-colors cursor-pointer select-none"
                      title="Giảm 50.000đ"
                      aria-label="Giảm ngân sách 50.000đ"
                    >
                      ▼
                    </button>
                    <div className="w-[1px] h-6 bg-[#E5D0CB] shrink-0" />
                    <button
                      type="button"
                      onClick={() => handleBudgetStep(50000)}
                      className="w-8 sm:w-8.5 h-10 flex items-center justify-center text-xs text-[#7A5E61] hover:text-[#B83E4D] hover:bg-[#FDEEED] active:bg-[#F9D5D1] transition-colors cursor-pointer select-none"
                      title="Tăng 50.000đ"
                      aria-label="Tăng ngân sách 50.000đ"
                    >
                      ▲
                    </button>
                  </div>
                </div>

                {budgetValidationError && (
                  <p className="text-[11px] text-[#B83E4D] mt-1 font-medium">
                    {budgetValidationError}
                  </p>
                )}
              </div>
            </div>
          </div>

          {/* Form tìm kiếm sở thích: Textarea nhiều dòng theo yêu cầu UI/UX */}
          <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-2xl p-4 sm:p-5 mb-8 relative z-10 shadow-[0_2px_10px_rgba(77,31,34,0.03)]">
            <div className="flex items-center gap-2 mb-2.5">
              <div className="w-6 h-6 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center shrink-0">
                <Heart className="w-3.5 h-3.5 fill-[#B83E4D]" />
              </div>
              <label className="text-xs sm:text-sm font-bold text-[#4D1F22] block font-sans">
                Hãy mô tả sở thích của bạn:
              </label>
            </div>
            <textarea
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Ví dụ: Thích không gian yên tĩnh, đồ ăn ngon, giá vừa phải..."
              rows={4}
              className="w-full bg-white border border-[#D9C2BD] rounded-xl py-3 px-3.5 text-xs sm:text-sm text-[#30282A] placeholder-[#7A5E61]/60 focus:outline-none focus:border-[#B83E4D] focus:ring-2 focus:ring-[#B83E4D]/15 transition-all resize-y min-h-[120px] sm:min-h-[140px] leading-relaxed shadow-[0_2px_8px_rgba(77,31,34,0.04)] font-sans"
            />
          </div>

          {/* Accordion Tùy chỉnh nâng cao (Ẩn mặc định) */}
          <div className="border border-[#E5D0CB] rounded-xl mb-8 overflow-hidden bg-white relative z-10 shadow-[0_2px_10px_rgba(77,31,34,0.03)]">
            <button
              type="button"
              onClick={() => setIsAdvancedOpen(!isAdvancedOpen)}
              className="w-full px-4 sm:px-5 py-3 bg-[#FAF4F2] hover:bg-[#F3E7E3] flex items-center justify-between text-left transition-colors cursor-pointer"
            >
              <div className="flex items-center gap-2">
                <Sliders className="w-3.5 h-3.5 text-[#B83E4D]" />
                <span className="font-semibold text-xs text-[#4D1F22] uppercase tracking-wider font-sans">
                  Tùy chỉnh tỷ trọng (Đồ ăn vs Không gian)
                </span>
              </div>
              <div className="flex items-center gap-2">
                <span className="text-[10px] font-mono text-[#7A5E61]">
                  {isAdvancedOpen ? 'Thu gọn' : '50/50 Cân bằng (Mặc định)'}
                </span>
                <ChevronDown
                  className={`w-3.5 h-3.5 text-[#7A5E61] transition-transform duration-200 ${isAdvancedOpen ? 'rotate-180 text-[#B83E4D]' : ''
                    }`}
                />
              </div>
            </button>

            {isAdvancedOpen && (
              <div className="p-4 sm:p-5 bg-white border-t border-[#E5D0CB] grid grid-cols-1 md:grid-cols-2 gap-4">
                <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-xl p-3 text-xs shadow-2xs">
                  <div className="flex justify-between mb-1.5">
                    <span className="text-[#B83E4D] font-semibold">{personA.name.trim() || 'Bạn A'}:</span>
                    <span className="font-mono text-[#7A5E61]">{personA.foodPriority}% Đồ ăn</span>
                  </div>
                  <input
                    type="range"
                    min="10"
                    max="90"
                    step="5"
                    value={personA.foodPriority}
                    onChange={(e) => setPersonA({ ...personA, foodPriority: Number(e.target.value) })}
                    className="w-full accent-[#B83E4D] cursor-pointer"
                  />
                </div>

                <div className="bg-[#FAF4F2] border border-[#E5D0CB] rounded-xl p-3 text-xs shadow-2xs">
                  <div className="flex justify-between mb-1.5">
                    <span className="text-[#4D1F22] font-semibold">{personB.name.trim() || 'Bạn B'}:</span>
                    <span className="font-mono text-[#7A5E61]">{personB.foodPriority}% Đồ ăn</span>
                  </div>
                  <input
                    type="range"
                    min="10"
                    max="90"
                    step="5"
                    value={personB.foodPriority}
                    onChange={(e) => setPersonB({ ...personB, foodPriority: Number(e.target.value) })}
                    className="w-full accent-[#4D1F22] cursor-pointer"
                  />
                </div>
              </div>
            )}
          </div>

          {/* Lỗi nếu có */}
          {errorMessage && (
            <div className="bg-[#FDEEED] border border-[#F4CBC6] rounded-xl p-4 mb-6 flex flex-col sm:flex-row sm:items-center justify-between gap-3 text-xs text-[#B83E4D] relative z-10">
              <div className="flex items-center gap-2">
                <AlertCircle className="w-4 h-4 text-[#B83E4D] shrink-0" />
                <span>{errorMessage}</span>
              </div>
              <button
                type="button"
                onClick={() => handleStartRecommendation(true)}
                className="bg-[#B83E4D] hover:bg-[#982E3D] text-white font-medium px-3 py-1.5 rounded-lg text-[11px] self-start sm:self-auto cursor-pointer"
              >
                Dùng Dữ Liệu Mẫu
              </button>
            </div>
          )}

          {/* Nút Tìm kiếm */}
          <div className="text-center pt-2 relative z-10">
            <button
              type="button"
              id="find-restaurants-submit-button"
              onClick={() => handleStartRecommendation(false)}
              disabled={isLoading}
              className="w-full sm:w-auto min-w-[240px] bg-[#B83E4D] hover:bg-[#982E3D] active:scale-[0.98] text-white text-xs font-semibold uppercase tracking-[0.16em] py-4 px-10 rounded-xl shadow-[0_4px_24px_rgba(184,62,77,0.25)] hover:shadow-[0_8px_32px_rgba(184,62,77,0.35)] transition-all duration-300 cursor-pointer inline-flex items-center justify-center gap-2 disabled:opacity-60 disabled:cursor-not-allowed"
            >
              {isLoading ? (
                <>
                  <Loader2 className="w-4 h-4 animate-spin text-white" />
                  <span>Đang phân tích gợi ý...</span>
                </>
              ) : (
                <>
                  <span>Tìm Quán Phù Hợp</span>
                  <ArrowRight className="w-4 h-4 text-white" />
                </>
              )}
            </button>
          </div>
        </div>

        {/* ======================================================= */}
        {/* BƯỚC 2: DANH SÁCH QUÁN GỢI Ý & GIỎ CHỌN QUÁN            */}
        {/* ======================================================= */}
        <div ref={resultsRef} className="scroll-mt-24">
          {isLoading && (
            <div className="bg-white border border-[#EBDAD7] rounded-[20px] p-10 text-center my-8 shadow-xs">
              <Loader2 className="w-8 h-8 animate-spin text-[#B83E4D] mx-auto mb-3" />
              <h3 className="font-playfair text-xl text-[#4D1F22] font-bold mb-1">
                Đang tìm kiếm quán ăn phù hợp nhất...
              </h3>
              <p className="text-xs text-[#7A5E61]">
                Cân bằng vị trí giữa {personA.name.trim() || 'Bạn A'} ({personA.location.district}) và {personB.name.trim() || 'Bạn B'} ({personB.location.district}).
              </p>
            </div>
          )}

          {hasSearched && !isLoading && (
            <div>
              {/* Alert nếu người dùng chọn quán thứ 4 */}
              {cartAlert && (
                <div className="bg-[#FFF9F7] border border-[#B83E4D] text-[#B83E4D] text-xs p-3.5 rounded-xl mb-6 flex items-center gap-2 animate-in fade-in duration-200 shadow-xs">
                  <AlertCircle className="w-4 h-4 text-[#B83E4D] shrink-0" />
                  <span>{cartAlert}</span>
                </div>
              )}

              {/* Thanh Header Bước 2 */}
              <div className="py-4 mb-6 border-b border-[#EBDAD7] flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                <div>
                  <span className="text-[10px] font-mono uppercase tracking-widest text-[#B83E4D] font-bold block mb-0.5">
                    BƯỚC 2 TRONG 4
                  </span>
                  <h2 className="font-playfair text-xl sm:text-2xl text-[#4D1F22] font-bold tracking-tight">
                    CHỌN 1–3 ĐỊA ĐIỂM YÊU THÍCH
                  </h2>
                </div>

                {/* Thao tác xem nhanh bản đồ các quán đã chọn */}
                <div className="flex items-center gap-2.5 self-end sm:self-auto">
                  <button
                    type="button"
                    onClick={handleConfirmAndOpenMap}
                    disabled={selectedCart.length === 0}
                    className="inline-flex items-center gap-1.5 py-2.5 px-4 rounded-xl bg-[#B83E4D] hover:bg-[#982E3D] disabled:bg-[#EBDAD7] disabled:text-[#7A5E61] disabled:cursor-not-allowed text-white text-xs font-semibold uppercase tracking-wider transition-all duration-200 cursor-pointer shadow-xs"
                  >
                    <Navigation className="w-3.5 h-3.5" />
                    <span>Xem bản đồ {selectedCart.length > 0 ? `(${selectedCart.length})` : ''}</span>
                  </button>
                </div>
              </div>

              {/* Danh sách thẻ quán ăn */}
              {recommendations.length > 0 ? (
                <div className="flex flex-col gap-6">
                  {recommendations.map((restaurant, idx) => {
                    const inCart = selectedCart.some((v) => v.id === restaurant.id);
                    return (
                      <RestaurantCard
                        key={restaurant.id}
                        restaurant={restaurant}
                        rank={restaurant.rank || idx + 1}
                        personAName={personA.name.trim() || 'Bạn A'}
                        personBName={personB.name.trim() || 'Bạn B'}
                        isInCart={inCart}
                        onToggleCart={handleToggleCart}
                        onChooseAsAnchor={(res) => handleGenerateAiItineraryFromAnchor(res, false)}
                        isFavorite={userFavorites.has(restaurant.id)}
                        onToggleFavorite={handleToggleFavorite}
                      />
                    );
                  })}
                </div>
              ) : (
                <div className="bg-white border border-[#EBDAD7] rounded-2xl p-8 text-center text-xs text-[#7A5E61]">
                  Không tìm thấy quán phù hợp. Vui lòng thử nới lỏng ngân sách hoặc thay đổi vị trí.
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      {/* ========================================================= */}
      {/* DRAWER: GIỎ LỰA CHỌN QUÁN (SLIDE-OVER DRAWER)             */}
      {/* ========================================================= */}
      <SelectionCartDrawer
        isOpen={isCartDrawerOpen}
        onClose={() => setIsCartDrawerOpen(false)}
        selectedVenues={selectedCart}
        onRemoveVenue={handleRemoveFromCart}
        onConfirmMap={handleConfirmAndOpenMap}
      />
    </section>
  );
};
