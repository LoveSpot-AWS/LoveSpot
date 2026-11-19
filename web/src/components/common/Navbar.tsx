import React, { useState, useEffect } from 'react';
import { Home, Calendar, MapPin, Menu, X, User, LogOut, LogIn, Sun, Moon } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import type { View } from '../../routing';

interface NavbarProps {
  currentView: View;
  onNavigate: (view: View) => void;
  onOpenDemo?: () => void;
}

// Cấu trúc navigation mục tiêu mở rộng: Hồ sơ cá nhân luôn đứng cuối danh sách
interface NavItem {
  id: 'home' | 'places' | 'itinerary' | 'profile';
  label: string;
  icon: React.ComponentType<{ className?: string }>;
}

const mainNavigationItems: NavItem[] = [
  { id: 'home', label: 'Trang Chủ', icon: Home },
  { id: 'places', label: 'Bản Đồ', icon: MapPin },
  { id: 'itinerary', label: 'Lên Lịch Trình', icon: Calendar }
];

const profileNavigationItem: NavItem = {
  id: 'profile',
  label: 'Hồ Sơ',
  icon: User
};

const allMobileNavItems = [...mainNavigationItems, profileNavigationItem];

export const Navbar: React.FC<NavbarProps> = ({ currentView, onNavigate, onOpenDemo }) => {
  const { user, isAuthenticated, logout } = useAuth();
  const [scrolled, setScrolled] = useState(false);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  const [isDarkMode, setIsDarkMode] = useState<boolean>(() => {
    if (typeof window === 'undefined') return false;
    const saved = localStorage.getItem('lovespot-theme');
    if (saved === 'dark') return true;
    if (saved === 'light') return false;
    return document.documentElement.classList.contains('dark');
  });

  const toggleDarkMode = () => {
    setIsDarkMode((prev) => {
      const next = !prev;
      if (next) {
        document.documentElement.classList.add('dark');
        localStorage.setItem('lovespot-theme', 'dark');
      } else {
        document.documentElement.classList.remove('dark');
        localStorage.setItem('lovespot-theme', 'light');
      }
      return next;
    });
  };

  useEffect(() => {
    if (isDarkMode) {
      document.documentElement.classList.add('dark');
    } else {
      document.documentElement.classList.remove('dark');
    }
  }, [isDarkMode]);

  useEffect(() => {
    const handleScroll = () => {
      setScrolled(window.scrollY > 40);
    };
    window.addEventListener('scroll', handleScroll, { passive: true });
    return () => window.removeEventListener('scroll', handleScroll);
  }, []);

  // Lock body scroll when mobile menu is open
  useEffect(() => {
    if (mobileMenuOpen) {
      document.body.style.overflow = 'hidden';
    } else {
      document.body.style.overflow = '';
    }
    return () => {
      document.body.style.overflow = '';
    };
  }, [mobileMenuOpen]);

  // Support closing mobile menu on Escape key
  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && mobileMenuOpen) {
        setMobileMenuOpen(false);
      }
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [mobileMenuOpen]);

  const handleMobileNav = (view: View) => {
    onNavigate(view);
    setMobileMenuOpen(false);
  };

  const handleLogout = async () => {
    await logout();
    setMobileMenuOpen(false);
    onNavigate('home');
  };

  const displayName = user?.displayName || user?.fullName || 'Tài khoản';

  return (
    <header
      className={`fixed top-0 left-0 right-0 z-50 transition-all duration-300 ${
        scrolled || mobileMenuOpen
          ? 'bg-[#FFF9F7]/95 dark:bg-[#161112]/95 backdrop-blur-md border-b border-[#EBDAD7] dark:border-[#332426] py-3.5 sm:py-4 shadow-[0_2px_12px_rgba(77,31,34,0.04)]'
          : 'bg-[#FFF9F7]/85 dark:bg-[#161112]/85 backdrop-blur-xs py-3.5 sm:py-4 border-b border-[#EBDAD7]/60 dark:border-[#332426]/60'
      }`}
    >
      <div className="max-w-[1240px] mx-auto px-4 sm:px-6 flex items-center justify-between">
        {/* Logo Brand */}
        <button
          onClick={() => handleMobileNav('home')}
          className="flex items-center gap-2.5 sm:gap-3 text-left group cursor-pointer focus:outline-none"
        >
          <div className="w-7 h-7 sm:w-8 sm:h-8 rounded-lg bg-[#4D1F22] text-[#FFF9F7] flex items-center justify-center font-bold text-xs tracking-tighter shrink-0 shadow-xs">
            CA
          </div>
          <div>
            <span className="text-xs sm:text-sm font-bold tracking-widest uppercase text-[#4D1F22] dark:text-[#FAF2F0] block truncate font-sans">
              Couple Assistant
            </span>
            <span className="text-[9px] sm:text-[10px] text-[#7A5E61] dark:text-[#A89294] tracking-wider uppercase block font-sans">
              TP. Hồ Chí Minh
            </span>
          </div>
        </button>

        {/* Center Nav Items (Desktop) */}
        <nav className="hidden md:flex items-center gap-6 lg:gap-8">
          <button
            onClick={() => onNavigate('home')}
            className={`text-xs uppercase tracking-wider transition-colors py-1 cursor-pointer font-medium ${
              currentView === 'home'
                ? 'text-[#B83E4D] font-bold border-b-2 border-[#B83E4D]'
                : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0]'
            }`}
          >
            Trang Chủ
          </button>
          <button
            onClick={() => onNavigate('places')}
            className={`text-xs uppercase tracking-wider transition-all cursor-pointer flex items-center gap-1.5 ${
              currentView === 'places' || currentView === 'place'
                ? 'bg-[#FDEEED] dark:bg-[#2F2123] text-[#B83E4D] border border-[#F4CBC6] dark:border-[#523337] px-3.5 py-1.5 rounded-full font-semibold shadow-xs'
                : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0] px-2 py-1'
            }`}
          >
            <MapPin className="w-3.5 h-3.5 text-[#B83E4D]" />
            <span>Bản Đồ</span>
          </button>
          <button
            onClick={() => onNavigate('itinerary')}
            className={`text-xs uppercase tracking-wider transition-all cursor-pointer flex items-center gap-1.5 ${
              currentView === 'itinerary'
                ? 'bg-[#FDEEED] dark:bg-[#2F2123] text-[#B83E4D] border border-[#F4CBC6] dark:border-[#523337] px-3.5 py-1.5 rounded-full font-semibold shadow-xs'
                : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0] px-2 py-1'
            }`}
          >
            <Calendar className="w-3.5 h-3.5 text-[#B83E4D]" />
            <span>Lên Lịch Trình</span>
          </button>
          <button
            onClick={() => onNavigate('profile')}
            className={`text-xs uppercase tracking-wider transition-all cursor-pointer flex items-center gap-1.5 ${
              currentView === 'profile'
                ? 'bg-[#FDEEED] dark:bg-[#2F2123] text-[#B83E4D] border border-[#F4CBC6] dark:border-[#523337] px-3.5 py-1.5 rounded-full font-semibold shadow-xs'
                : 'text-[#7A5E61] dark:text-[#B59A9C] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0] px-2 py-1'
            }`}
          >
            <User className="w-3.5 h-3.5 text-[#B83E4D]" />
            <span>Hồ Sơ</span>
          </button>
        </nav>

        {/* Right CTA */}
        <div className="flex items-center gap-2 sm:gap-3">
          {onOpenDemo && (
            <button
              onClick={onOpenDemo}
              className="hidden sm:flex items-center gap-1.5 text-xs text-[#7A5E61] dark:text-[#A89294] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0] border border-[#EBDAD7] dark:border-[#332426] hover:border-[#B83E4D] bg-white dark:bg-[#251D1E] px-3 py-1.5 rounded-full transition-colors cursor-pointer"
              title="Mở phòng thử nghiệm /demo"
            >
              <span className="w-1.5 h-1.5 rounded-full bg-emerald-500 animate-pulse" />
              <span>Phòng Thử Nghiệm /demo</span>
            </button>
          )}

          {/* User Auth Profile Pill / Login Button */}
          {isAuthenticated && user ? (
            <div className="hidden sm:flex items-center gap-2">
              <button
                onClick={() => onNavigate('profile')}
                className={`inline-flex items-center gap-2 px-3 py-1.5 rounded-full border transition-all cursor-pointer text-xs font-medium shadow-2xs ${
                  currentView === 'profile'
                    ? 'bg-[#FDEEED] dark:bg-[#2F2123] border-[#B83E4D] text-[#B83E4D]'
                    : 'bg-white dark:bg-[#251D1E] hover:bg-[#FFF9F7] dark:hover:bg-[#2F2426] border-[#EBDAD7] dark:border-[#332426] hover:border-[#B83E4D] text-[#4D1F22] dark:text-[#FAF2F0]'
                }`}
                title="Xem hồ sơ"
              >
                {user.avatarUrl ? (
                  <img
                    src={user.avatarUrl}
                    alt={displayName}
                    className="w-5 h-5 rounded-full object-cover border border-[#EBDAD7]"
                  />
                ) : (
                  <div className="w-5 h-5 rounded-full bg-[#B83E4D] text-white flex items-center justify-center text-[10px] font-bold">
                    {displayName.charAt(0).toUpperCase()}
                  </div>
                )}
                <span className="max-w-[120px] truncate">{displayName}</span>
              </button>
              <button
                onClick={handleLogout}
                className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] dark:text-[#A89294] hover:text-[#9E2A3B] dark:hover:text-[#E06D7F] border border-[#EBDAD7] dark:border-[#332426] hover:border-[#F4CBC6] bg-white dark:bg-[#251D1E] hover:bg-[#FDEEED] dark:hover:bg-[#2F2426] px-3 py-1.5 rounded-full transition-all cursor-pointer shadow-2xs"
                title="Đăng xuất khỏi thiết bị này"
              >
                <LogOut className="w-3.5 h-3.5 text-[#9E2A3B] dark:text-[#E06D7F]" />
                <span className="hidden lg:inline">Đăng Xuất</span>
              </button>
            </div>
          ) : (
            <button
              onClick={() => onNavigate('auth')}
              className={`hidden sm:inline-flex items-center gap-1.5 text-xs uppercase tracking-wider font-semibold border px-3.5 py-2 rounded-full transition-all cursor-pointer shadow-2xs ${
                currentView === 'auth'
                  ? 'bg-[#B83E4D] text-white border-[#B83E4D]'
                  : 'text-[#4D1F22] dark:text-[#FAF2F0] hover:text-[#B83E4D] border-[#EBDAD7] dark:border-[#332426] hover:border-[#B83E4D] bg-white dark:bg-[#251D1E] hover:bg-[#FFF9F7] dark:hover:bg-[#2F2426]'
              }`}
            >
              <LogIn className={`w-3.5 h-3.5 ${currentView === 'auth' ? 'text-white' : 'text-[#B83E4D]'}`} />
              <span>Đăng Nhập</span>
            </button>
          )}

          {/* Light/Dark Mode Switcher Pill */}
          <button
            onClick={toggleDarkMode}
            className="w-8 h-8 rounded-full border border-[#EBDAD7] dark:border-[#332426] bg-white/80 dark:bg-[#251D1E] hover:bg-white dark:hover:bg-[#2F2426] text-[#4D1F22] dark:text-[#FAF2F0] flex items-center justify-center transition-all cursor-pointer shadow-2xs shrink-0"
            title={isDarkMode ? 'Chuyển sang chế độ Sáng' : 'Chuyển sang chế độ Tối'}
            aria-label="Chuyển chế độ giao diện"
          >
            {isDarkMode ? (
              <Sun className="w-4 h-4 text-amber-400" />
            ) : (
              <Moon className="w-4 h-4 text-[#7A5E61]" />
            )}
          </button>

          <button
            onClick={() => handleMobileNav('itinerary')}
            className="bg-[#B83E4D] hover:bg-[#982E3D] text-[#FFFFFF] rounded-full cursor-pointer flex items-center gap-1.5 px-3.5 sm:px-5 py-2 sm:py-2.5 text-[11px] sm:text-xs font-semibold tracking-wider uppercase shadow-xs transition-colors"
          >
            <Calendar className="w-3.5 h-3.5 shrink-0" />
            <span className="hidden xs:inline sm:inline">Khám Phá Lộ Trình</span>
            <span className="inline xs:hidden sm:hidden">Lịch Trình</span>
          </button>

          {/* Mobile Hamburger Toggle Button (min 44px touch area) */}
          <button
            onClick={() => setMobileMenuOpen(!mobileMenuOpen)}
            aria-label={mobileMenuOpen ? 'Đóng menu điều hướng' : 'Mở menu điều hướng'}
            aria-expanded={mobileMenuOpen}
            aria-controls="mobile-side-drawer"
            className="md:hidden w-11 h-11 min-w-[44px] min-h-[44px] flex items-center justify-center border border-[#EBDAD7] dark:border-[#332426] bg-white dark:bg-[#251D1E] rounded-lg text-[#4D1F22] dark:text-[#FAF2F0] hover:border-[#B83E4D] transition-colors cursor-pointer"
          >
            {mobileMenuOpen ? <X className="w-5 h-5" /> : <Menu className="w-5 h-5" />}
          </button>
        </div>
      </div>

      {/* Mobile Right-Side Drawer Backdrop */}
      <div
        className={`md:hidden fixed inset-0 z-50 bg-black/40 backdrop-blur-[2px] transition-opacity duration-300 ${
          mobileMenuOpen ? 'opacity-100 pointer-events-auto' : 'opacity-0 pointer-events-none'
        }`}
        onClick={() => setMobileMenuOpen(false)}
        aria-hidden="true"
      />

      {/* Mobile Right-Side Drawer Panel (Trượt từ cạnh phải) */}
      <aside
        id="mobile-side-drawer"
        role="dialog"
        aria-modal="true"
        aria-label="Menu điều hướng di động"
        className={`md:hidden fixed top-0 right-0 bottom-0 z-50 w-[82vw] max-w-[340px] sm:max-w-[360px] h-[100dvh] bg-[#FFF9F7] border-l border-[#EBDAD7] shadow-[-10px_0_30px_rgba(43,30,30,0.12)] flex flex-col justify-between p-6 transition-transform duration-300 ease-out will-change-transform ${
          mobileMenuOpen ? 'translate-x-0' : 'translate-x-full pointer-events-none'
        }`}
      >
        <div className="space-y-6">
          {/* Drawer Header: COUPLE ASSISTANT + Theme Toggle + Nút X */}
          <div className="flex items-center justify-between pb-4 border-b border-[#EBDAD7]">
            <div className="flex items-center gap-2.5">
              <div className="w-7 h-7 rounded-lg bg-[#4D1F22] text-[#FFF9F7] flex items-center justify-center font-bold text-xs tracking-tighter shrink-0 shadow-2xs">
                CA
              </div>
              <span className="text-xs sm:text-sm font-bold tracking-widest uppercase text-[#4D1F22] font-sans">
                Couple Assistant
              </span>
            </div>
            <div className="flex items-center gap-1">
              <button
                onClick={toggleDarkMode}
                aria-label="Chuyển chế độ giao diện"
                className="w-10 h-10 min-w-[40px] flex items-center justify-center text-[#7A5E61] dark:text-[#A89294] hover:text-[#4D1F22] dark:hover:text-[#FAF2F0] hover:bg-[#FAF7F2] dark:hover:bg-[#251D1E] rounded-lg transition-colors cursor-pointer"
              >
                {isDarkMode ? <Sun className="w-5 h-5 text-amber-400" /> : <Moon className="w-5 h-5" />}
              </button>
              <button
                onClick={() => setMobileMenuOpen(false)}
                aria-label="Đóng menu điều hướng"
                className="w-10 h-10 min-w-[40px] flex items-center justify-center text-[#7A5E61] hover:text-[#4D1F22] hover:bg-[#FAF7F2] rounded-lg transition-colors cursor-pointer"
              >
                <X className="w-5 h-5" />
              </button>
            </div>
          </div>

          {/* User state preview in mobile drawer */}
          {isAuthenticated && user ? (
            <div className="p-3 bg-white border border-[#EBDAD7] rounded-xl flex items-center gap-3">
              {user.avatarUrl ? (
                <img
                  src={user.avatarUrl}
                  alt={displayName}
                  className="w-10 h-10 rounded-full object-cover border border-[#EBDAD7]"
                />
              ) : (
                <div className="w-10 h-10 rounded-full bg-[#B83E4D] text-white flex items-center justify-center text-sm font-bold">
                  {displayName.charAt(0).toUpperCase()}
                </div>
              )}
              <div className="min-w-0 flex-1">
                <p className="text-xs font-bold text-[#4D1F22] truncate">{displayName}</p>
                <p className="text-[10px] text-[#7A5E61] truncate">{user.email}</p>
              </div>
            </div>
          ) : (
            <button
              onClick={() => handleMobileNav('auth')}
              className="w-full py-2.5 px-4 bg-[#B83E4D] text-white rounded-xl text-xs font-semibold uppercase tracking-wider flex items-center justify-center gap-2 shadow-xs cursor-pointer"
            >
              <LogIn className="w-4 h-4" />
              <span>Đăng Nhập / Đăng Ký</span>
            </button>
          )}

          {/* Navigation Items: Đúng 3 mục theo chiều dọc, Profile luôn đứng cuối */}
          <nav className="flex flex-col space-y-2 pt-2">
            {allMobileNavItems.map((item) => {
              const Icon = item.icon;
              const isActive = currentView === item.id;
              return (
                <button
                  key={item.id}
                  onClick={() => handleMobileNav(item.id)}
                  className={`min-h-[48px] px-4 py-3 rounded-xl text-left text-base font-playfair tracking-wide transition-all flex items-center justify-between cursor-pointer ${
                    isActive
                      ? 'bg-[#FDEEED] text-[#B83E4D] font-bold shadow-2xs border border-[#F4CBC6]'
                      : 'text-[#4D1F22] hover:bg-[#FAF7F2] hover:text-[#B83E4D]'
                  }`}
                >
                  <span className="flex items-center gap-3">
                    <Icon className={`w-4 h-4 ${isActive ? 'text-[#B83E4D]' : 'text-[#7A5E61]'}`} />
                    <span>{item.label}</span>
                  </span>
                  {isActive && <span className="w-1.5 h-1.5 rounded-full bg-[#B83E4D]" />}
                </button>
              );
            })}

            {isAuthenticated && (
              <button
                onClick={handleLogout}
                className="min-h-[44px] px-4 py-2.5 rounded-xl text-left text-xs uppercase tracking-wider text-[#982E3D] hover:bg-[#FDEEED] transition-colors flex items-center gap-3 cursor-pointer mt-2"
              >
                <LogOut className="w-4 h-4 text-[#982E3D]" />
                <span>Đăng Xuất</span>
              </button>
            )}
          </nav>
        </div>

        {/* Drawer Footer */}
        <div className="pt-6 border-t border-[#EBDAD7] text-xs text-[#7A5E61] space-y-2">
          <div className="flex items-center gap-1.5 text-[#4D1F22] font-semibold">
            <MapPin className="w-3.5 h-3.5 text-[#B83E4D]" />
            <span>3.072 Địa Điểm TP.HCM</span>
          </div>
          <p className="text-[11px] text-[#7A5E61] leading-relaxed">
            Gợi ý ẩm thực và lộ trình hẹn hò tối ưu hóa cho cặp đôi tại TP. Hồ Chí Minh.
          </p>
        </div>
      </aside>
    </header>
  );
};
