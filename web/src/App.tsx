import React, { useState, useMemo, useEffect } from 'react';
import { useSmoothScroll } from './hooks/useSmoothScroll';
import { Navbar } from './components/common/Navbar';
import { Footer } from './components/common/Footer';
import { HeroSection } from './components/home/HeroSection';
import { CuratedDiningSection } from './components/home/CuratedDiningSection';
import { FeaturedGrid } from './components/home/FeaturedGrid';
import { DetailModal } from './components/restaurant-details/DetailModal';
import { ItineraryPlanner } from './components/itinerary/ItineraryPlanner';
import { RouteMapModal } from './components/itinerary/RouteMapModal';
import { HeroMotionDemo } from './components/demo/HeroMotionDemo';
import { PolicyPage } from './components/policy/PolicyPage';
import { AuthPage } from './components/auth/AuthPage';
import { ProfilePage } from './components/profile/ProfilePage';
import { OnboardingPage } from './components/auth/OnboardingPage';
import { useAuth } from './contexts/AuthContext';
import { getFeaturedPlaces, getPlaceDetail } from './services/placeApi';
import { Restaurant, Itinerary } from './types';
import { go, parseRoute, type Route, type View } from './routing';
import { PlacesPage } from './components/places/PlacesPage';
import { PlaceDetailPage } from './components/places/PlaceDetailPage';
import { RestrictedPage } from './components/account/RestrictedPage';
import { LoveCornerPage } from './components/love-corner/LoveCornerPage';
import { PlanPage } from './components/plans/PlanPage';
import { ArrowRight } from 'lucide-react';

export function App() {
  // Kích hoạt smooth scroll điện ảnh Lenis
  useSmoothScroll();

  // Kiểm tra môi trường: Chỉ kích hoạt phòng thử nghiệm /demo trên localhost
  const isLocalEnvironment = useMemo(() => Boolean(import.meta.env.DEV), []);

  // Route check độc lập cho phòng thử nghiệm /demo
  const [isDemoMode, setIsDemoMode] = useState<boolean>(() => {
    if (typeof window === 'undefined') return false;
    const isRequestingDemo =
      window.location.pathname.includes('/demo') ||
      window.location.search.includes('demo') ||
      window.location.hash.includes('demo');

    const isLocal = Boolean(import.meta.env.DEV);

    if (isRequestingDemo && !isLocal) {
      window.history.replaceState({}, '', '/');
      return false;
    }

    return isRequestingDemo && isLocal;
  });

  // Điều hướng theo hash (routing.ts): một nguồn duy nhất cho view hiện tại.
  const [route, setRoute] = useState<Route>(() => parseRoute());
  const currentView = route.view;
  const authInitialMode: 'login' | 'register' = route.register ? 'register' : 'login';
  const handleNavigate = (view: View, id?: string) => go({ view, id });

  useEffect(() => {
    const sync = () => setRoute(parseRoute());
    window.addEventListener('hashchange', sync);
    window.addEventListener('popstate', sync);
    return () => {
      window.removeEventListener('hashchange', sync);
      window.removeEventListener('popstate', sync);
    };
  }, []);

  // Phiên đăng nhập: chưa có hồ sơ hoặc chưa đồng ý chính sách mới thì hiện bước tương ứng.
  const { needsProfile, needsConsent, isRestricted, isDemo, user } = useAuth();

  // BR-LOV-01: Shop không dùng Góc Tình Yêu; vào #love-corner trực tiếp thì về trang chủ.
  const isShop = user?.role === 'shop';
  useEffect(() => {
    if (isShop && currentView === 'love-corner') {
      go({ view: 'home' });
    }
  }, [isShop, currentView]);

  // Trang chủ: quán nổi bật (BR-PLC-20).
  const [featuredPlaces, setFeaturedPlaces] = useState<Restaurant[]>([]);
  useEffect(() => {
    getFeaturedPlaces(8).then(setFeaturedPlaces).catch(() => setFeaturedPlaces([]));
  }, []);

  // Modal States
  const [selectedRestaurant, setSelectedRestaurantState] = useState<Restaurant | null>(null);
  // Mở thẻ quán: hiện ngay dữ liệu đang có, rồi tải chi tiết và review (BR-PLC-19).
  const setSelectedRestaurant = (restaurant: Restaurant | null) => {
    setSelectedRestaurantState(restaurant);
    if (restaurant) {
      getPlaceDetail(restaurant.id)
        .then((detail) =>
          setSelectedRestaurantState((current) =>
            current && current.id === restaurant.id ? { ...detail, rank: restaurant.rank, explanation: restaurant.explanation } : current
          )
        )
        .catch(() => undefined);
    }
  };
  const [selectedItinerary, setSelectedItinerary] = useState<Itinerary | null>(null);

  // Search Submit Handler from Hero -> chuyển thẳng sang Itinerary Planner
  const handleHeroSearch = () => {
    handleNavigate('itinerary');
  };

  // Nếu đang ở chế độ phòng thử nghiệm độc lập /demo
  if (isDemoMode) {
    return (
      <HeroMotionDemo
        onBackToMain={() => {
          setIsDemoMode(false);
          window.history.pushState({}, '', '/');
        }}
      />
    );
  }

  // Trang chính sách (#chinh-sach, BR-ACC-02): đọc được cả khi đang hoàn tất hồ sơ, đồng ý chính sách (link "Đọc toàn văn" mở tab
  // mới) hoặc tài khoản bị khóa; các trường hợp đó không có thanh điều hướng.
  const leavePolicy = () => (window.history.length > 1 ? window.history.back() : handleNavigate('home'));
  if (currentView === 'policy' && (needsProfile || needsConsent || isRestricted)) {
    return (
      <>
        {isDemo && <DemoBanner />}
        <PolicyPage onBack={leavePolicy} />
      </>
    );
  }

  if (needsProfile || needsConsent) {
    return (
      <>
        {isDemo && <DemoBanner />}
        <OnboardingPage mode={needsProfile ? 'profile' : 'consent'} onDone={() => handleNavigate('home')} />
      </>
    );
  }

  // BR-MOD-09: tài khoản bị khóa chỉ vào được màn hình giới hạn (lý do, thời hạn, kháng nghị).
  if (isRestricted) {
    return (
      <>
        {isDemo && <DemoBanner />}
        <RestrictedPage />
      </>
    );
  }

  // Nếu đang ở trang Đăng Nhập / Đăng Ký (Frontend Only Luxury Editorial)
  if (currentView === 'auth') {
    return (
      <AuthPage
        initialMode={authInitialMode}
        onNavigateHome={() => handleNavigate('home')}
        onNavigateItinerary={() => handleNavigate('itinerary')}
      />
    );
  }

  return (
    <div className="min-h-screen bg-[#FFF9F7] text-[#30282A] flex flex-col font-sans">
      {isDemo && <DemoBanner />}
      {/* Persistent Navigation Bar */}
      <Navbar
        currentView={currentView}
        onNavigate={handleNavigate}
        onOpenDemo={
          isLocalEnvironment
            ? () => {
              setIsDemoMode(true);
              window.history.pushState({}, '', '/demo');
            }
            : undefined
        }
      />

      {/* Main Content Area */}
      <main className="flex-1">
        {currentView === 'home' && (
          <>
            <HeroSection
              onSearch={handleHeroSearch}
              onExplore={() => {
                handleNavigate('itinerary');
              }}
              onOpenStudio={() => {
                handleNavigate('itinerary');
              }}
            />

            {/* Section 2: White Canvas & Curated Dining */}
            <CuratedDiningSection
              onExplore={() => {
                handleNavigate('itinerary');
              }}
            />

            {/* Featured Grid */}
            <FeaturedGrid
              restaurants={featuredPlaces}
              onSelectRestaurant={(res) => setSelectedRestaurant(res)}
              onViewAll={() => {
                handleNavigate('places');
              }}
            />

            {/* Quick Teaser to Itinerary Planner */}
            <section className="bg-gradient-to-b from-[#B84A4A] to-[#923636] py-16 sm:py-24 border-b border-white/10 text-center transition-colors">
              <div className="max-w-[800px] mx-auto px-4 sm:px-6">
                <span className="text-[11px] sm:text-xs uppercase tracking-[0.2em] text-[#F6EFE8]/80 font-medium block mb-2 sm:mb-3">
                  Buổi Tối Hẹn Hò Trọn Vẹn
                </span>
                <h2 className="font-jakarta font-normal text-xl sm:text-3xl lg:text-[42px] text-[#FFFDFC] tracking-[0.04em] uppercase leading-[1.32] max-w-3xl mx-auto mb-4 sm:mb-6">
                  TỰ ĐỘNG NỐI DÀI CẢM XÚC VỚI
                  <br />
                  LỊCH TRÌNH 3 CHẶNG
                </h2>
                <p className="text-xs sm:text-sm text-[#F6EFE8]/90 leading-relaxed mb-6 sm:mb-8 px-2 max-w-xl mx-auto">
                  Không còn loay hoay sau bữa ăn tối "giờ đi đâu tiếp". AI tự động lên kế hoạch từ quán ăn ngon đến cafe ngắm cảnh và quán cocktail bar lắng đọng.
                </p>
                <button
                  onClick={() => {
                    handleNavigate('itinerary');
                  }}
                  className="group bg-[#FFFDFC] hover:bg-[#F6EFE8] text-[#9E3C3C] hover:text-[#853030] text-xs font-semibold uppercase tracking-[0.15em] px-7 sm:px-9 py-3.5 sm:py-4 cursor-pointer inline-flex items-center gap-2.5 rounded-[6px] shadow-[0_4px_20px_rgba(0,0,0,0.15)] hover:shadow-[0_8px_30px_rgba(0,0,0,0.22)] hover:-translate-y-0.5 active:scale-[0.98] transition-all duration-300"
                >
                  <span>Khám Phá Lộ Trình Hẹn Hò</span>
                  <ArrowRight className="w-4 h-4 group-hover:translate-x-1 transition-transform duration-300" />
                </button>
              </div>
            </section>
          </>
        )}

        {currentView === 'itinerary' && (
          <ItineraryPlanner
            onOpenRouteMap={(itin) => setSelectedItinerary(itin)}
            onSelectRestaurant={(res) => setSelectedRestaurant(res)}
            onNavigateAuth={() => handleNavigate('auth')}
          />
        )}

        {currentView === 'places' && <PlacesPage onOpenPlace={(id) => handleNavigate('place', id)} />}

        {currentView === 'place' && route.id && (
          <PlaceDetailPage
            placeId={route.id}
            onBack={() => (window.history.length > 1 ? window.history.back() : handleNavigate('places'))}
            onNavigateAuth={() => handleNavigate('auth')}
          />
        )}

        {currentView === 'love-corner' && !isShop && (
          <LoveCornerPage
            onNavigateHome={() => handleNavigate('home')}
            onNavigateItinerary={() => handleNavigate('itinerary')}
          />
        )}

        {currentView === 'profile' && (
          <ProfilePage
            onNavigateHome={() => handleNavigate('home')}
            onNavigateItinerary={() => handleNavigate('itinerary')}
            onNavigateAuth={() => handleNavigate('auth')}
          />
        )}

        {currentView === 'policy' && <PolicyPage onBack={leavePolicy} />}

        {currentView === 'plan' && route.id && (
          <PlanPage
            planId={route.id}
            onBack={() => handleNavigate('profile')}
            onOpenPlace={(id) => handleNavigate('place', id)}
          />
        )}
      </main>

      {/* Modals */}
      <DetailModal
        restaurant={selectedRestaurant}
        onClose={() => setSelectedRestaurant(null)}
        onAddToItinerary={() => {
          setSelectedRestaurant(null);
          handleNavigate('itinerary');
        }}
      />

      <RouteMapModal
        itinerary={selectedItinerary}
        onClose={() => setSelectedItinerary(null)}
      />

      {/* Footer */}
      <Footer />
    </div>
  );
}

export default App;

/** Staging bật chế độ Demo: dải nhắc đây là dữ liệu thử. */
function DemoBanner() {
  return (
    <div className="fixed bottom-0 inset-x-0 z-[100] bg-[#2B1E1E] text-[#FAF7F2] text-[11px] font-semibold uppercase tracking-[0.18em] text-center py-1.5 pointer-events-none">
      DEMO – dữ liệu thử
    </div>
  );
}
