import React, { useState, useMemo, useEffect } from 'react';
import { useSmoothScroll } from './hooks/useSmoothScroll';
import { Navbar } from './components/common/Navbar';
import { Footer } from './components/common/Footer';
import { HeroSection } from './components/home/HeroSection';
import { CuratedDiningSection } from './components/home/CuratedDiningSection';
import { FeaturedGrid } from './components/home/FeaturedGrid';
import { DetailModal } from './components/restaurant-details/DetailModal';
import { ChatWidget } from './components/chat/ChatWidget';
import { ItineraryPlanner } from './components/itinerary/ItineraryPlanner';
import { RouteMapModal } from './components/itinerary/RouteMapModal';
import { HeroMotionDemo } from './components/demo/HeroMotionDemo';
import { AuthPage } from './components/auth/AuthPage';
import { ProfilePage } from './components/profile/ProfilePage';
import { OnboardingPage } from './components/auth/OnboardingPage';
import { useAuth } from './contexts/AuthContext';
import { getFeaturedPlaces, getPlaceDetail, listPlaces } from './services/placeApi';
import { Restaurant, Itinerary } from './types';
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

  // Mode ban đầu cho trang Auth ('login' | 'register')
  const [authInitialMode, setAuthInitialMode] = useState<'login' | 'register'>('login');

  // Navigation State: 'home' | 'itinerary' | 'profile' | 'auth'
  // Hỗ trợ deep-link hash (#auth, #login, #register, #itinerary, #profile) & query param (?view=profile)
  const [currentView, setCurrentView] = useState<'home' | 'itinerary' | 'profile' | 'auth'>(() => {
    if (typeof window !== 'undefined') {
      const hash = window.location.hash.toLowerCase();
      const params = new URLSearchParams(window.location.search);
      const v = params.get('view')?.toLowerCase();

      // Nếu truy cập route cũ trắc nghiệm tính cách -> tự động điều hướng an toàn về home
      if (hash.includes('personality') || hash.includes('quiz') || v === 'personality' || v === 'quiz') {
        window.history.replaceState(null, '', window.location.pathname);
        return 'home';
      }

      if (hash.includes('profile') || v === 'profile') {
        return 'profile';
      }
      if (hash.includes('register') || params.get('mode') === 'register') {
        setAuthInitialMode('register');
        return 'auth';
      }
      if (hash.includes('auth') || hash.includes('login') || v === 'auth' || v === 'login') {
        return 'auth';
      }
      if (hash.includes('itinerary') || hash.includes('recommend') || v === 'itinerary' || v === 'recommendation') {
        return 'itinerary';
      }
    }
    return 'home';
  });

  // Đồng bộ hash URL khi chuyển view qua lại giữa Home, Itinerary, Profile, Auth
  const handleNavigate = (view: 'home' | 'itinerary' | 'profile' | 'auth') => {
    setCurrentView(view);
    if (view === 'profile') {
      window.location.hash = 'profile';
    } else if (view === 'auth') {
      window.location.hash = 'auth';
    } else if (view === 'itinerary') {
      window.location.hash = 'itinerary';
    } else {
      if (window.location.hash) {
        window.history.pushState(null, '', window.location.pathname + window.location.search);
      }
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  // Lắng nghe thay đổi hash / popstate để hỗ trợ back/forward của trình duyệt
  useEffect(() => {
    const handleHashOrPopState = () => {
      const hash = window.location.hash.toLowerCase();
      const params = new URLSearchParams(window.location.search);
      const v = params.get('view')?.toLowerCase();

      if (hash.includes('personality') || hash.includes('quiz') || v === 'personality' || v === 'quiz') {
        setCurrentView('home');
        window.history.replaceState(null, '', window.location.pathname);
      } else if (hash.includes('profile') || v === 'profile') {
        setCurrentView('profile');
      } else if (hash.includes('register') || params.get('mode') === 'register') {
        setAuthInitialMode('register');
        setCurrentView('auth');
      } else if (hash.includes('auth') || hash.includes('login') || v === 'auth' || v === 'login') {
        setCurrentView('auth');
      } else if (hash.includes('itinerary') || hash.includes('recommend') || v === 'itinerary') {
        setCurrentView('itinerary');
      } else if (!hash || hash === '#' || hash === '#home') {
        setCurrentView('home');
      }
    };

    window.addEventListener('hashchange', handleHashOrPopState);
    window.addEventListener('popstate', handleHashOrPopState);
    return () => {
      window.removeEventListener('hashchange', handleHashOrPopState);
      window.removeEventListener('popstate', handleHashOrPopState);
    };
  }, []);

  // Phiên đăng nhập: chưa có hồ sơ hoặc chưa đồng ý chính sách mới thì hiện bước tương ứng.
  const { needsProfile, needsConsent, isDemo } = useAuth();

  // Trang chủ: quán nổi bật (BR-PLC-20) và ba quán cho thẻ hero (GET /api/places).
  const [featuredPlaces, setFeaturedPlaces] = useState<Restaurant[]>([]);
  const [heroPlaces, setHeroPlaces] = useState<Restaurant[]>([]);
  useEffect(() => {
    getFeaturedPlaces(8).then(setFeaturedPlaces).catch(() => setFeaturedPlaces([]));
    listPlaces({ pageSize: 3 }).then((r) => setHeroPlaces(r.items)).catch(() => setHeroPlaces([]));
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

  if (needsProfile || needsConsent) {
    return (
      <>
        {isDemo && <DemoBanner />}
        <OnboardingPage mode={needsProfile ? 'profile' : 'consent'} onDone={() => handleNavigate('home')} />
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

  // Nếu đang ở trang Hồ Sơ Cá Nhân (User Profile - Preview Mode)
  if (currentView === 'profile') {
    return (
      <ProfilePage
        onNavigateHome={() => handleNavigate('home')}
        onNavigateItinerary={() => handleNavigate('itinerary')}
        onNavigateAuth={() => handleNavigate('auth')}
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
                setCurrentView('itinerary');
                window.scrollTo({ top: 0, behavior: 'smooth' });
              }}
              onOpenStudio={() => {
                setCurrentView('itinerary');
                window.scrollTo({ top: 0, behavior: 'smooth' });
              }}
              onSelectRestaurant={(res) => setSelectedRestaurant(res)}
              venues={heroPlaces}
            />

            {/* Section 2: White Canvas & Curated Dining */}
            <CuratedDiningSection
              onExplore={() => {
                setCurrentView('itinerary');
                window.scrollTo({ top: 0, behavior: 'smooth' });
              }}
              onSelectRestaurant={(res) => setSelectedRestaurant(res)}
            />

            {/* Featured Grid */}
            <FeaturedGrid
              restaurants={featuredPlaces}
              onSelectRestaurant={(res) => setSelectedRestaurant(res)}
              onViewAll={() => {
                setCurrentView('itinerary');
                window.scrollTo({ top: 0, behavior: 'smooth' });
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
                    setCurrentView('itinerary');
                    window.scrollTo({ top: 0, behavior: 'smooth' });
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
      </main>

      {/* Modals */}
      <DetailModal
        restaurant={selectedRestaurant}
        onClose={() => setSelectedRestaurant(null)}
        onAddToItinerary={() => {
          setSelectedRestaurant(null);
          setCurrentView('itinerary');
        }}
      />

      <RouteMapModal
        itinerary={selectedItinerary}
        onClose={() => setSelectedItinerary(null)}
      />

      {/* Trợ lý chat AI nổi góc phải (BR-AI-20..23) */}
      <ChatWidget onSelectRestaurant={setSelectedRestaurant} onLogin={() => handleNavigate('auth')} />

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
