import React, { useState, useRef, useEffect, useCallback } from 'react';
import {
  User,
  Heart,
  Calendar,
  ArrowLeft,
  Camera,
  Edit3,
  X,
  Check,
  AlertCircle,
  Bookmark,
  BookOpen,
  MapPin,
  Clock,
  Compass,
  Info,
  LogIn,
  LogOut,
  KeyRound,
  Trash2,
  Loader2,
  Shield,
  DollarSign,
  ExternalLink
} from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { go } from '../../routing';
import {
  getProfile,
  updateProfile,
  changePassword,
  uploadAvatar,
  AVATAR_UPLOAD_AVAILABLE,
  PASSWORD_CHANGE_AVAILABLE,
  UserProfile
} from '../../services/profileApi';
import {
  getFavorites,
  removeFavorite,
  FavoriteRestaurantItem
} from '../../services/favoriteApi';
import {
  getSavedItineraries,
  getSavedItineraryDetail,
  deleteSavedItinerary,
  SavedItinerarySummary,
  SavedItineraryDetail
} from '../../services/itineraryApi';

interface ProfilePageProps {
  onNavigateHome: () => void;
  onNavigateItinerary: () => void;
  onNavigateAuth: () => void;
}

export const ProfilePage: React.FC<ProfilePageProps> = ({
  onNavigateHome,
  onNavigateItinerary,
  onNavigateAuth
}) => {
  const { user, isAuthenticated, logout, logoutAll, refreshProfile } = useAuth();

  // Active Tab
  const [activeTab, setActiveTab] = useState<'favorites' | 'itineraries' | 'security'>('favorites');

  // Favorites & Itineraries Data
  const [favorites, setFavorites] = useState<FavoriteRestaurantItem[]>([]);
  const [loadingFavorites, setLoadingFavorites] = useState<boolean>(false);
  const [itineraries, setItineraries] = useState<SavedItinerarySummary[]>([]);
  const [loadingItineraries, setLoadingItineraries] = useState<boolean>(false);
  const [selectedItineraryDetail, setSelectedItineraryDetail] = useState<SavedItineraryDetail | null>(null);
  const [loadingDetailId, setLoadingDetailId] = useState<string | null>(null);

  // Edit Profile Modal State
  const [isEditing, setIsEditing] = useState(false);
  const [editDisplayName, setEditDisplayName] = useState('');
  const [editBio, setEditBio] = useState('');
  const [editPhone, setEditPhone] = useState('');
  const [isSavingProfile, setIsSavingProfile] = useState(false);

  // Avatar Upload State
  const [isUploadingAvatar, setIsUploadingAvatar] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  // Change Password Modal State
  const [isChangePasswordOpen, setIsChangePasswordOpen] = useState(false);
  const [oldPassword, setOldPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [passwordSuccess, setPasswordSuccess] = useState<string | null>(null);
  const [isChangingPassword, setIsChangingPassword] = useState(false);

  // Feedback notifications
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [toastMessage, setToastMessage] = useState<string | null>(null);

  const showToast = (msg: string) => {
    setToastMessage(msg);
    setTimeout(() => setToastMessage(null), 4500);
  };

  // Tải danh sách quán yêu thích
  const fetchUserFavorites = useCallback(async () => {
    if (!isAuthenticated) return;
    setLoadingFavorites(true);
    try {
      const items = await getFavorites();
      setFavorites(items);
    } catch {
      // Ignore or log error
    } finally {
      setLoadingFavorites(false);
    }
  }, [isAuthenticated]);

  // Tải danh sách lịch trình đã lưu
  const fetchUserItineraries = useCallback(async () => {
    if (!isAuthenticated) return;
    setLoadingItineraries(true);
    try {
      const items = await getSavedItineraries();
      setItineraries(items);
    } catch {
      // Ignore or log error
    } finally {
      setLoadingItineraries(false);
    }
  }, [isAuthenticated]);

  useEffect(() => {
    if (isAuthenticated) {
      fetchUserFavorites();
      fetchUserItineraries();
    }
  }, [isAuthenticated, fetchUserFavorites, fetchUserItineraries]);

  // Open Edit Profile Modal
  const handleOpenEdit = () => {
    if (!user) return;
    setEditDisplayName(user.displayName || user.fullName || '');
    setEditBio(user.bio || '');
    setEditPhone(user.avatarUrl || '');
    setErrorMessage(null);
    setIsEditing(true);
  };

  // Save Profile Changes
  const handleSaveEdit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editDisplayName.trim()) {
      setErrorMessage('Tên hiển thị không được để trống.');
      return;
    }
    if (editDisplayName.trim().length > 50) {
      setErrorMessage('Tên hiển thị không được vượt quá 50 ký tự.');
      return;
    }
    if (editBio.trim().length > 200) {
      setErrorMessage('Giới thiệu ngắn không được vượt quá 200 ký tự.');
      return;
    }

    setIsSavingProfile(true);
    setErrorMessage(null);
    try {
      await updateProfile({
        displayName: editDisplayName.trim(),
        bio: editBio.trim(),
        avatarUrl: editPhone.trim()
      });
      await refreshProfile();
      setIsEditing(false);
      showToast('Đã cập nhật hồ sơ cá nhân thành công.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Không thể cập nhật hồ sơ.');
    } finally {
      setIsSavingProfile(false);
    }
  };

  // Upload Avatar
  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;

    const validTypes = ['image/jpeg', 'image/png', 'image/webp'];
    if (!validTypes.includes(file.type)) {
      setErrorMessage('Định dạng ảnh không hợp lệ. Vui lòng chọn file JPG, PNG hoặc WebP.');
      return;
    }

    const maxSize = 5 * 1024 * 1024;
    if (file.size > maxSize) {
      setErrorMessage('Dung lượng ảnh vượt quá 5MB. Vui lòng chọn ảnh nhỏ hơn.');
      return;
    }

    setIsUploadingAvatar(true);
    setErrorMessage(null);
    try {
      await uploadAvatar(file);
      await refreshProfile();
      showToast('Đã tải lên và cập nhật ảnh đại diện mới thành công.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Không thể tải lên ảnh đại diện.');
    } finally {
      setIsUploadingAvatar(false);
      if (fileInputRef.current) {
        fileInputRef.current.value = '';
      }
    }
  };

  // Change Password Form
  const handleChangePassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setPasswordError(null);
    setPasswordSuccess(null);

    if (!oldPassword) {
      setPasswordError('Vui lòng nhập mật khẩu hiện tại.');
      return;
    }
    if (!newPassword || newPassword.length < 8) {
      setPasswordError('Mật khẩu mới phải có ít nhất 8 ký tự.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setPasswordError('Xác nhận mật khẩu mới không trùng khớp.');
      return;
    }

    setIsChangingPassword(true);
    try {
      const msg = await changePassword({
        oldPassword,
        newPassword,
        confirmPassword
      });
      setPasswordSuccess(msg || 'Đổi mật khẩu thành công.');
      setOldPassword('');
      setNewPassword('');
      setConfirmPassword('');
      setTimeout(() => {
        setIsChangePasswordOpen(false);
        setPasswordSuccess(null);
      }, 1500);
    } catch (err: any) {
      setPasswordError(err.message || 'Không thể đổi mật khẩu. Vui lòng kiểm tra lại mật khẩu cũ.');
    } finally {
      setIsChangingPassword(false);
    }
  };

  // Remove Favorite
  const handleRemoveFavorite = async (id: string) => {
    try {
      await removeFavorite(id);
      setFavorites((prev) => prev.filter((f) => f.id !== id));
      showToast('Đã xóa quán ăn khỏi danh sách yêu thích.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Không thể xóa quán ăn yêu thích.');
    }
  };

  // Delete Saved Itinerary
  const handleDeleteItinerary = async (id: string) => {
    try {
      await deleteSavedItinerary(id);
      setItineraries((prev) => prev.filter((it) => it.id !== id));
      if (selectedItineraryDetail?.id === id) {
        setSelectedItineraryDetail(null);
      }
      showToast('Đã xóa lịch trình đã lưu.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Không thể xóa lịch trình.');
    }
  };

  // Xem, sửa plan (UC-AI-03): trang #plan/<id>.
  const handleViewItineraryDetail = (id: string) => go({ view: 'plan', id });

  // Logout Handlers
  const handleLogoutCurrent = async () => {
    await logout();
    onNavigateHome();
  };

  const handleLogoutAllDevices = async () => {
    if (window.confirm('Bạn có chắc chắn muốn đăng xuất khỏi tất cả các thiết bị không?')) {
      await logoutAll();
      onNavigateHome();
    }
  };

  const displayName = user?.displayName || user?.fullName || 'Khách Quý';
  const displayBio = user?.bio || 'Cùng người thương khám phá những góc hẹn hò và ẩm thực thi vị nhất Sài Gòn.';

  return (
    <div className="min-h-screen bg-[#FAF7F2] text-[#2B1E1E] flex flex-col justify-between selection:bg-[#B83E4D]/20 selection:text-[#4D1F22]">
      {/* Top Header Navigation */}
      <header className="w-full max-w-[1240px] mx-auto px-4 sm:px-6 py-5 flex items-center justify-between border-b border-[#EBDAD7]/60">
        <button
          onClick={onNavigateHome}
          className="flex items-center gap-2.5 group cursor-pointer focus:outline-none"
          title="Quay lại Trang Chủ"
        >
          <div className="w-8 h-8 rounded-lg bg-[#4D1F22] text-[#FFF9F7] flex items-center justify-center font-bold text-xs tracking-tighter shrink-0 shadow-xs">
            CA
          </div>
          <div className="text-left">
            <span className="text-xs sm:text-sm font-bold tracking-widest uppercase text-[#4D1F22] block font-sans">
              Couple Assistant
            </span>
            <span className="text-[9px] sm:text-[10px] text-[#7A5E61] tracking-wider uppercase block font-sans">
              TP. Hồ Chí Minh
            </span>
          </div>
        </button>

        {/* Action Navigation */}
        <div className="flex items-center gap-2 sm:gap-3">
          <button
            onClick={onNavigateItinerary}
            className="hidden sm:inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#B83E4D] font-medium transition-colors cursor-pointer px-3 py-1.5"
          >
            <Calendar className="w-3.5 h-3.5 text-[#B83E4D]" />
            <span>Lên Lịch Trình</span>
          </button>

          {!isAuthenticated && (
            <button
              onClick={onNavigateAuth}
              className="inline-flex items-center gap-1.5 text-xs text-[#4D1F22] hover:text-[#B83E4D] border border-[#EBDAD7] hover:border-[#B83E4D] bg-white px-3.5 py-1.5 rounded-full transition-all cursor-pointer shadow-2xs font-semibold"
            >
              <LogIn className="w-3.5 h-3.5 text-[#B83E4D]" />
              <span>Đăng Nhập</span>
            </button>
          )}

          <button
            onClick={onNavigateHome}
            className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#4D1F22] border border-[#E5DFD5] hover:border-[#B83E4D] bg-white/80 hover:bg-white px-3.5 py-1.5 rounded-full transition-all cursor-pointer shadow-2xs"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            <span className="hidden xs:inline">Trang Chủ</span>
          </button>
        </div>
      </header>

      {/* Main Container */}
      <main className="flex-1 max-w-[1080px] w-full mx-auto px-4 sm:px-6 py-6 sm:py-10">
        {/* Toast Notification */}
        {toastMessage && (
          <div className="mb-6 p-4 bg-[#F2F8F5] border border-[#CDE5D8] text-[#1E5638] rounded-xl text-xs flex items-center justify-between shadow-xs animate-in fade-in duration-200">
            <div className="flex items-center gap-2.5">
              <span className="w-2 h-2 rounded-full bg-emerald-500" />
              <span>{toastMessage}</span>
            </div>
            <button
              onClick={() => setToastMessage(null)}
              className="text-[#1E5638] hover:text-black cursor-pointer p-1"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        )}

        {/* Global Error Alert */}
        {errorMessage && (
          <div className="mb-6 p-4 bg-[#FDEEED] border border-[#F4CBC6] text-[#B83E4D] rounded-xl text-xs flex items-center justify-between shadow-xs">
            <div className="flex items-center gap-2.5">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{errorMessage}</span>
            </div>
            <button
              onClick={() => setErrorMessage(null)}
              className="text-[#B83E4D] hover:text-black cursor-pointer p-1"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        )}

        {/* Guest Mode Banner (if not authenticated) */}
        {!isAuthenticated && (
          <div className="mb-8 p-4 sm:p-5 bg-[#FFF9F7] border border-[#F4CBC6] rounded-2xl flex flex-col sm:flex-row items-start sm:items-center justify-between gap-4 shadow-2xs">
            <div className="flex items-start gap-3">
              <div className="w-9 h-9 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center shrink-0 mt-0.5">
                <Info className="w-4 h-4" />
              </div>
              <div>
                <div className="flex items-center gap-2">
                  <span className="text-xs font-bold uppercase tracking-wider text-[#4D1F22]">
                    Chế độ Khách — Chưa Đăng Nhập
                  </span>
                  <span className="px-2 py-0.5 rounded-full bg-[#B83E4D]/10 text-[#B83E4D] text-[10px] font-semibold">
                    Guest Mode
                  </span>
                </div>
                <p className="text-xs text-[#7A5E61] mt-1 font-sans leading-relaxed">
                  Đăng nhập tài khoản để đồng bộ danh sách quán ăn yêu thích, lưu trữ lịch trình hẹn hò và quản lý thông tin cá nhân trên mọi thiết bị.
                </p>
              </div>
            </div>

            <button
              onClick={onNavigateAuth}
              className="shrink-0 w-full sm:w-auto px-5 py-2.5 bg-[#B83E4D] hover:bg-[#9E3C3C] text-white rounded-full text-xs font-semibold tracking-wider uppercase cursor-pointer transition-colors flex items-center justify-center gap-1.5 shadow-2xs"
            >
              <LogIn className="w-3.5 h-3.5" />
              <span>Đăng Nhập / Đăng Ký</span>
            </button>
          </div>
        )}

        {/* Profile Card Header */}
        <div className="bg-white/95 border border-[#EBDAD7] rounded-3xl p-6 sm:p-8 shadow-xs mb-8">
          <div className="flex flex-col sm:flex-row items-center sm:items-start gap-6 sm:gap-8">
            {/* Avatar Circle */}
            <div className="relative group shrink-0">
              <div className="w-24 h-24 sm:w-28 sm:h-28 rounded-full border-2 border-[#EBDAD7] p-1 bg-[#FAF7F2] shadow-inner overflow-hidden flex items-center justify-center">
                {user?.avatarUrl ? (
                  <img
                    src={user.avatarUrl}
                    alt={displayName}
                    className="w-full h-full object-cover rounded-full"
                  />
                ) : (
                  <div className="w-full h-full rounded-full bg-gradient-to-tr from-[#EADFD4] to-[#F6EFE8] flex items-center justify-center text-[#4D1F22]">
                    <User className="w-12 h-12 text-[#9C8B8E]" />
                  </div>
                )}
              </div>

              {/* Tải ảnh lên: ẩn cho tới khi gắn S3 (ảnh đại diện nhận URL trong form chỉnh sửa) */}
              {isAuthenticated && AVATAR_UPLOAD_AVAILABLE && (
                <button
                  type="button"
                  onClick={() => fileInputRef.current?.click()}
                  disabled={isUploadingAvatar}
                  aria-label="Thay đổi ảnh đại diện"
                  className="absolute bottom-0 right-0 w-8 h-8 rounded-full bg-[#4D1F22] hover:bg-[#B83E4D] text-white flex items-center justify-center shadow-md transition-colors cursor-pointer"
                  title="Đổi ảnh đại diện"
                >
                  {isUploadingAvatar ? (
                    <Loader2 className="w-4 h-4 animate-spin" />
                  ) : (
                    <Camera className="w-4 h-4" />
                  )}
                </button>
              )}

              <input
                type="file"
                ref={fileInputRef}
                onChange={handleFileChange}
                accept="image/jpeg,image/png,image/webp"
                className="hidden"
              />
            </div>

            {/* Profile Info */}
            <div className="flex-1 text-center sm:text-left">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 mb-2">
                <div>
                  <h1 className="font-playfair text-2xl sm:text-3xl font-bold text-[#2B1E1E] tracking-tight">
                    {displayName}
                  </h1>
                  <div className="flex flex-wrap items-center justify-center sm:justify-start gap-2 mt-1">
                    <span className="text-[11px] font-sans font-medium uppercase tracking-wider text-[#7A5E61] bg-[#FAF7F2] px-2.5 py-0.5 rounded-full border border-[#E5DFD5]">
                      {isAuthenticated ? user?.email : 'Thành viên Khách • TP.HCM'}
                    </span>
                    {user?.phoneNumber && (
                      <span className="text-[11px] font-sans text-[#7A5E61] bg-[#FAF7F2] px-2.5 py-0.5 rounded-full border border-[#E5DFD5]">
                        {user.phoneNumber}
                      </span>
                    )}
                  </div>
                </div>

                {isAuthenticated && (
                  <div className="flex items-center justify-center sm:justify-end gap-2 pt-2 sm:pt-0">
                    <button
                      onClick={handleOpenEdit}
                      className="px-3.5 py-1.5 border border-[#E5DFD5] hover:border-[#B83E4D] bg-[#FAF7F2] hover:bg-white text-[#4D1F22] hover:text-[#B83E4D] rounded-full text-xs font-semibold tracking-wider transition-all cursor-pointer inline-flex items-center gap-1.5 shadow-2xs"
                    >
                      <Edit3 className="w-3.5 h-3.5 text-[#B83E4D]" />
                      <span>Sửa Hồ Sơ</span>
                    </button>
                    <button
                      hidden={!PASSWORD_CHANGE_AVAILABLE}
                      onClick={() => setIsChangePasswordOpen(true)}
                      className="px-3.5 py-1.5 border border-[#E5DFD5] hover:border-[#B83E4D] bg-[#FAF7F2] hover:bg-white text-[#4D1F22] hover:text-[#B83E4D] rounded-full text-xs font-semibold tracking-wider transition-all cursor-pointer inline-flex items-center gap-1.5 shadow-2xs"
                    >
                      <KeyRound className="w-3.5 h-3.5 text-[#B83E4D]" />
                      <span>Đổi Mật Khẩu</span>
                    </button>
                  </div>
                )}
              </div>

              <p className="font-sans text-xs sm:text-sm text-[#7A5E61] leading-relaxed max-w-2xl mt-3">
                {displayBio}
              </p>

              {/* Quick stats badges */}
              <div className="flex flex-wrap items-center justify-center sm:justify-start gap-4 sm:gap-6 mt-6 pt-4 border-t border-[#FAF7F2] text-xs text-[#7A5E61]">
                <div className="flex items-center gap-1.5">
                  <Heart className="w-3.5 h-3.5 text-[#B83E4D]" />
                  <span className="font-semibold text-[#2B1E1E]">{favorites.length}</span>
                  <span>Quán yêu thích</span>
                </div>
                <div className="flex items-center gap-1.5">
                  <Calendar className="w-3.5 h-3.5 text-[#B83E4D]" />
                  <span className="font-semibold text-[#2B1E1E]">{itineraries.length}</span>
                  <span>Lịch trình lưu</span>
                </div>
              </div>
            </div>
          </div>
        </div>

        {/* Tabs Segmented Navigation */}
        <div className="flex border-b border-[#EBDAD7] mb-8 overflow-x-auto no-scrollbar">
          <button
            onClick={() => setActiveTab('favorites')}
            className={`flex items-center gap-2 pb-3.5 px-4 text-xs font-semibold uppercase tracking-wider transition-colors cursor-pointer shrink-0 border-b-2 -mb-px ${
              activeTab === 'favorites'
                ? 'border-[#B83E4D] text-[#B83E4D]'
                : 'border-transparent text-[#7A5E61] hover:text-[#2B1E1E]'
            }`}
          >
            <Heart className="w-4 h-4" />
            <span>Quán Ăn Yêu Thích ({favorites.length})</span>
          </button>

          <button
            onClick={() => setActiveTab('itineraries')}
            className={`flex items-center gap-2 pb-3.5 px-4 text-xs font-semibold uppercase tracking-wider transition-colors cursor-pointer shrink-0 border-b-2 -mb-px ${
              activeTab === 'itineraries'
                ? 'border-[#B83E4D] text-[#B83E4D]'
                : 'border-transparent text-[#7A5E61] hover:text-[#2B1E1E]'
            }`}
          >
            <Calendar className="w-4 h-4" />
            <span>Lịch Trình Đã Lưu ({itineraries.length})</span>
          </button>

          <button
            onClick={() => setActiveTab('security')}
            className={`flex items-center gap-2 pb-3.5 px-4 text-xs font-semibold uppercase tracking-wider transition-colors cursor-pointer shrink-0 border-b-2 -mb-px ${
              activeTab === 'security'
                ? 'border-[#B83E4D] text-[#B83E4D]'
                : 'border-transparent text-[#7A5E61] hover:text-[#2B1E1E]'
            }`}
          >
            <Shield className="w-4 h-4" />
            <span>Tài Khoản & Phiên Đăng Nhập</span>
          </button>
        </div>

        {/* Tab 1: Quán ăn yêu thích */}
        {activeTab === 'favorites' && (
          <div>
            {loadingFavorites ? (
              <div className="text-center py-12">
                <Loader2 className="w-6 h-6 animate-spin text-[#B83E4D] mx-auto mb-2" />
                <p className="text-xs text-[#7A5E61]">Đang tải danh sách quán yêu thích...</p>
              </div>
            ) : favorites.length > 0 ? (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {favorites.map((fav) => (
                  <div
                    key={fav.id}
                    className="bg-white border border-[#EBDAD7] hover:border-[#D9C4C0] rounded-2xl p-4 sm:p-5 flex gap-4 items-start shadow-xs transition-all relative group"
                  >
                    <div className="w-20 h-20 rounded-xl overflow-hidden bg-[#FAF7F2] shrink-0 border border-[#EBDAD7]">
                      <img
                        src={fav.image_url || '/picture/placeholder.png'}
                        alt={fav.restaurant_name}
                        className="w-full h-full object-cover"
                      />
                    </div>
                    <div className="flex-1 min-w-0">
                      <div className="flex items-center justify-between gap-2 mb-1">
                        <span className="text-[10px] font-mono tracking-wider uppercase text-[#B83E4D] font-bold truncate">
                          {fav.category || 'Ẩm thực'}
                        </span>
                        <button
                          type="button"
                          onClick={() => handleRemoveFavorite(fav.id)}
                          title="Xóa khỏi yêu thích"
                          className="text-[#9C8B8E] hover:text-[#B83E4D] p-1 transition-colors cursor-pointer"
                        >
                          <Trash2 className="w-3.5 h-3.5" />
                        </button>
                      </div>
                      <h4 className="font-playfair font-bold text-base text-[#4D1F22] truncate mb-1">
                        {fav.restaurant_name}
                      </h4>
                      <p className="text-xs text-[#7A5E61] flex items-center gap-1 mb-1 truncate">
                        <MapPin className="w-3 h-3 text-[#B83E4D] shrink-0" />
                        <span>{fav.district}</span>
                      </p>
                      {fav.address && (
                        <p className="text-[11px] text-[#7A5E61] truncate">
                          {fav.address}
                        </p>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            ) : (
              <div className="bg-white/80 border border-[#EBDAD7] rounded-3xl p-8 sm:p-12 text-center max-w-2xl mx-auto shadow-2xs">
                <div className="w-14 h-14 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center mx-auto mb-4">
                  <Heart className="w-6 h-6 fill-[#B83E4D]/20" />
                </div>
                <h3 className="font-playfair text-xl sm:text-2xl font-bold text-[#2B1E1E] mb-2">
                  Bạn chưa có quán ăn yêu thích nào
                </h3>
                <p className="text-xs sm:text-sm text-[#7A5E61] leading-relaxed max-w-md mx-auto mb-6">
                  Khám phá hơn 3.072 địa điểm hẹn hò tại TP.HCM. Khi tìm thấy không gian ưng ý cho buổi tối lãng mạn, bạn có thể lưu lại vào đây.
                </p>
                <button
                  onClick={onNavigateItinerary}
                  className="inline-flex items-center gap-2 px-6 py-3 bg-[#2B1E1E] hover:bg-[#1D1414] text-white rounded-full text-xs font-semibold tracking-wider uppercase cursor-pointer transition-colors shadow-sm"
                >
                  <Compass className="w-4 h-4 text-[#F4CBC6]" />
                  <span>Khám Phá Địa Điểm Hẹn Hò</span>
                </button>
              </div>
            )}
          </div>
        )}

        {/* Tab 2: Lịch trình đã lưu */}
        {activeTab === 'itineraries' && (
          <div>
            {loadingItineraries ? (
              <div className="text-center py-12">
                <Loader2 className="w-6 h-6 animate-spin text-[#B83E4D] mx-auto mb-2" />
                <p className="text-xs text-[#7A5E61]">Đang tải danh sách lịch trình đã lưu...</p>
              </div>
            ) : itineraries.length > 0 ? (
              <div className="space-y-4">
                {itineraries.map((it) => (
                  <div
                    key={it.id}
                    className="bg-white border border-[#EBDAD7] hover:border-[#D9C4C0] rounded-2xl p-5 flex flex-col sm:flex-row items-start sm:items-center justify-between gap-4 shadow-xs transition-all"
                  >
                    <div>
                      <div className="flex items-center gap-2 mb-1.5">
                        <span className="text-[10px] font-mono font-bold uppercase tracking-wider px-2.5 py-0.5 rounded-full bg-[#FDEEED] text-[#B83E4D] border border-[#F4CBC6]">
                          {it.total_stops} CHẶNG
                        </span>
                        {it.trip_date && (
                          <span className="text-xs text-[#7A5E61]">
                            • {it.trip_date}
                          </span>
                        )}
                        {it.is_couple && (
                          <span className="text-[10px] font-bold uppercase tracking-wider px-2 py-0.5 rounded-full bg-[#4D1F22] text-white">
                            Plan chung
                          </span>
                        )}
                        {it.is_shared && (
                          <span className="text-[10px] font-bold uppercase tracking-wider px-2 py-0.5 rounded-full border border-[#EBDAD7] text-[#7A5E61]">
                            Đã chia sẻ
                          </span>
                        )}
                        {it.can_edit === false && (
                          <span className="text-[10px] font-bold uppercase tracking-wider px-2 py-0.5 rounded-full border border-[#EBDAD7] text-[#7A5E61]">
                            Chỉ xem
                          </span>
                        )}
                      </div>
                      <h4 className="font-playfair text-lg font-bold text-[#4D1F22] mb-1">
                        {it.title}
                      </h4>
                      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-[#7A5E61]">
                        {it.total_distance_km !== undefined && (
                          <span>Khoảng cách ước tính: ~{it.total_distance_km} km (đường chim bay)</span>
                        )}
                        {it.total_cost_min !== undefined && (
                          <span>
                            Ngân sách: ~{it.total_cost_min.toLocaleString('vi-VN')} đ
                          </span>
                        )}
                      </div>
                    </div>

                    <div className="flex items-center gap-2 self-end sm:self-auto shrink-0">
                      <button
                        type="button"
                        onClick={() => handleViewItineraryDetail(it.id)}
                        disabled={loadingDetailId === it.id}
                        className="px-4 py-2 bg-[#FAF7F2] hover:bg-white border border-[#EBDAD7] hover:border-[#B83E4D] text-[#4D1F22] hover:text-[#B83E4D] rounded-xl text-xs font-semibold tracking-wider transition-all cursor-pointer flex items-center gap-1.5"
                      >
                        {loadingDetailId === it.id ? (
                          <Loader2 className="w-3.5 h-3.5 animate-spin text-[#B83E4D]" />
                        ) : (
                          <Calendar className="w-3.5 h-3.5 text-[#B83E4D]" />
                        )}
                        <span>Xem Chi Tiết</span>
                      </button>

                      <button
                        type="button"
                        onClick={() => handleDeleteItinerary(it.id)}
                        title="Xóa lịch trình"
                        className="p-2 border border-[#EBDAD7] hover:border-[#B83E4D] text-[#7A5E61] hover:text-[#B83E4D] rounded-xl transition-all cursor-pointer"
                      >
                        <Trash2 className="w-4 h-4" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            ) : (
              <div className="bg-white/80 border border-[#EBDAD7] rounded-3xl p-8 sm:p-12 text-center max-w-2xl mx-auto shadow-2xs">
                <div className="w-14 h-14 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center mx-auto mb-4">
                  <Calendar className="w-6 h-6 text-[#B83E4D]" />
                </div>
                <h3 className="font-playfair text-xl sm:text-2xl font-bold text-[#2B1E1E] mb-2">
                  Chưa có lịch trình được lưu
                </h3>
                <p className="text-xs sm:text-sm text-[#7A5E61] leading-relaxed max-w-md mx-auto mb-6">
                  AI của Couple Assistant tự động kết nối 3 chặng hẹn hò tinh tế từ bữa tối ấm cúng đến cafe ngắm cảnh và quán cocktail bar lắng đọng.
                </p>
                <button
                  onClick={onNavigateItinerary}
                  className="inline-flex items-center gap-2 px-6 py-3 bg-[#B83E4D] hover:bg-[#9E3C3C] text-white rounded-full text-xs font-semibold tracking-wider uppercase cursor-pointer transition-colors shadow-sm"
                >
                  <Calendar className="w-4 h-4" />
                  <span>Tạo Lịch Trình Mới Ngay</span>
                </button>
              </div>
            )}
          </div>
        )}

        {/* Tab 3: Tài khoản & Phiên đăng nhập */}
        {activeTab === 'security' && (
          <div className="space-y-6 max-w-2xl mx-auto">
            <div className="bg-white border border-[#EBDAD7] rounded-2xl p-6 shadow-xs space-y-4">
              <h3 className="font-playfair text-lg font-bold text-[#4D1F22] flex items-center gap-2">
                <Shield className="w-5 h-5 text-[#B83E4D]" />
                <span>Phiên Đăng Nhập & Thiết Bị</span>
              </h3>
              <p className="text-xs text-[#7A5E61] leading-relaxed">
                Quản lý các phiên hoạt động và bảo vệ an toàn cho tài khoản của bạn trên mọi thiết bị.
              </p>

              <div className="pt-3 border-t border-[#FAF7F2] flex flex-col sm:flex-row gap-3">
                <button
                  onClick={handleLogoutCurrent}
                  className="px-4 py-2.5 bg-white border border-[#EBDAD7] hover:border-[#B83E4D] text-[#4D1F22] hover:text-[#B83E4D] rounded-xl text-xs font-semibold tracking-wider uppercase transition-all cursor-pointer flex items-center justify-center gap-2"
                >
                  <LogOut className="w-3.5 h-3.5 text-[#B83E4D]" />
                  <span>Đăng Xuất Thiết Bị Này</span>
                </button>

                <button
                  hidden
                  onClick={handleLogoutAllDevices}
                  className="px-4 py-2.5 bg-[#FDEEED] hover:bg-[#F9DDDA] border border-[#F4CBC6] text-[#982E3D] rounded-xl text-xs font-semibold tracking-wider uppercase transition-all cursor-pointer flex items-center justify-center gap-2"
                >
                  <Shield className="w-3.5 h-3.5 text-[#982E3D]" />
                  <span>Đăng Xuất Khỏi Tất Cả Thiết Bị</span>
                </button>
              </div>
            </div>
          </div>
        )}
      </main>

      {/* Edit Profile Modal */}
      {isEditing && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-xs">
          <div className="bg-[#FFFDFC] border border-[#EBDAD7] rounded-2xl max-w-lg w-full p-6 sm:p-8 shadow-2xl animate-in fade-in zoom-in-95 duration-200 overflow-y-auto max-h-[90vh]">
            <div className="flex items-center justify-between pb-4 border-b border-[#EBDAD7]">
              <div>
                <h3 className="font-playfair text-xl font-bold text-[#2B1E1E]">
                  Chỉnh Sửa Hồ Sơ Cá Nhân
                </h3>
                <span className="text-[11px] text-[#7A5E61] font-sans">
                  Lưu trữ trực tiếp trên cơ sở dữ liệu
                </span>
              </div>
              <button
                type="button"
                onClick={() => setIsEditing(false)}
                className="text-[#9C8B8E] hover:text-[#2B1E1E] p-1.5 rounded-full hover:bg-[#FAF7F2] transition-colors cursor-pointer"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <form onSubmit={handleSaveEdit} className="space-y-4 pt-5">
              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  Tên hiển thị
                </label>
                <input
                  type="text"
                  value={editDisplayName}
                  onChange={(e) => setEditDisplayName(e.target.value)}
                  maxLength={50}
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
              </div>

              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  URL ảnh đại diện
                </label>
                <input
                  type="url"
                  value={editPhone}
                  onChange={(e) => setEditPhone(e.target.value)}
                  placeholder="https://..."
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
              </div>

              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  Giới thiệu ngắn (Bio)
                </label>
                <textarea
                  rows={3}
                  value={editBio}
                  onChange={(e) => setEditBio(e.target.value)}
                  maxLength={200}
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
                <span className="text-[10px] text-[#7A5E61] block text-right">
                  {editBio.length}/200 ký tự
                </span>
              </div>

              <div className="flex justify-end gap-2 pt-3 border-t border-[#EBDAD7]">
                <button
                  type="button"
                  onClick={() => setIsEditing(false)}
                  className="px-4 py-2 border border-[#E5DFD5] rounded-lg text-xs font-semibold text-[#7A5E61] hover:bg-[#FAF7F2] cursor-pointer"
                >
                  Hủy
                </button>
                <button
                  type="submit"
                  disabled={isSavingProfile}
                  className="px-5 py-2 bg-[#2B1E1E] hover:bg-[#1D1414] text-white rounded-lg text-xs font-semibold tracking-wider uppercase cursor-pointer flex items-center gap-1.5"
                >
                  {isSavingProfile ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Check className="w-3.5 h-3.5" />
                  )}
                  <span>Lưu Thay Đổi</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Change Password Modal */}
      {isChangePasswordOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-xs">
          <div className="bg-[#FFFDFC] border border-[#EBDAD7] rounded-2xl max-w-md w-full p-6 sm:p-8 shadow-2xl animate-in fade-in zoom-in-95 duration-200">
            <div className="flex items-center justify-between pb-4 border-b border-[#EBDAD7]">
              <div>
                <h3 className="font-playfair text-xl font-bold text-[#2B1E1E]">
                  Đổi Mật Khẩu
                </h3>
                <span className="text-[11px] text-[#7A5E61] font-sans">
                  Mật khẩu mới tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt
                </span>
              </div>
              <button
                type="button"
                onClick={() => setIsChangePasswordOpen(false)}
                className="text-[#9C8B8E] hover:text-[#2B1E1E] p-1.5 rounded-full hover:bg-[#FAF7F2] transition-colors cursor-pointer"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            {passwordError && (
              <div className="my-3 p-3 bg-[#FDEEED] border border-[#F4CBC6] rounded-lg text-xs text-[#B83E4D] flex items-center gap-2">
                <AlertCircle className="w-4 h-4 shrink-0" />
                <span>{passwordError}</span>
              </div>
            )}

            {passwordSuccess && (
              <div className="my-3 p-3 bg-[#F2F8F5] border border-[#CDE5D8] rounded-lg text-xs text-[#1E5638] flex items-center gap-2">
                <Check className="w-4 h-4 shrink-0" />
                <span>{passwordSuccess}</span>
              </div>
            )}

            <form onSubmit={handleChangePassword} className="space-y-4 pt-3">
              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  Mật khẩu hiện tại
                </label>
                <input
                  type="password"
                  value={oldPassword}
                  onChange={(e) => setOldPassword(e.target.value)}
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
              </div>

              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  Mật khẩu mới
                </label>
                <input
                  type="password"
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  placeholder="Tối thiểu 8 ký tự"
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
              </div>

              <div>
                <label className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1">
                  Xác nhận mật khẩu mới
                </label>
                <input
                  type="password"
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  className="w-full px-3.5 py-2.5 bg-white border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] focus:outline-none focus:border-[#4D1F22]"
                />
              </div>

              <div className="flex justify-end gap-2 pt-3 border-t border-[#EBDAD7]">
                <button
                  type="button"
                  onClick={() => setIsChangePasswordOpen(false)}
                  className="px-4 py-2 border border-[#E5DFD5] rounded-lg text-xs font-semibold text-[#7A5E61] hover:bg-[#FAF7F2] cursor-pointer"
                >
                  Hủy
                </button>
                <button
                  type="submit"
                  disabled={isChangingPassword}
                  className="px-5 py-2 bg-[#2B1E1E] hover:bg-[#1D1414] text-white rounded-lg text-xs font-semibold tracking-wider uppercase cursor-pointer flex items-center gap-1.5"
                >
                  {isChangingPassword ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Check className="w-3.5 h-3.5" />
                  )}
                  <span>Xác Nhận Đổi Mật Khẩu</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Itinerary Detail Snapshot Modal */}
      {selectedItineraryDetail && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-xs">
          <div className="bg-[#FFFDFC] border border-[#EBDAD7] rounded-2xl max-w-2xl w-full p-6 sm:p-8 shadow-2xl animate-in fade-in zoom-in-95 duration-200 overflow-y-auto max-h-[90vh]">
            <div className="flex items-center justify-between pb-4 border-b border-[#EBDAD7]">
              <div>
                <span className="text-[10px] font-mono uppercase tracking-widest text-[#B83E4D] font-bold block">
                  LỊCH TRÌNH ĐÃ LƯU
                </span>
                <h3 className="font-playfair text-xl font-bold text-[#2B1E1E] mt-0.5">
                  {selectedItineraryDetail.title}
                </h3>
              </div>
              <button
                type="button"
                onClick={() => setSelectedItineraryDetail(null)}
                className="text-[#9C8B8E] hover:text-[#2B1E1E] p-1.5 rounded-full hover:bg-[#FAF7F2] transition-colors cursor-pointer"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            {/* List of stops */}
            <div className="py-4 space-y-3">
              {selectedItineraryDetail.itinerary_data?.stops?.map((stop, sIdx) => (
                <div
                  key={stop.stop_order || sIdx}
                  className="bg-[#FFF9F7] border border-[#F4E4E1] rounded-xl p-3.5 flex items-start gap-3"
                >
                  <div className="w-6 h-6 rounded-full bg-[#B83E4D] text-white font-mono font-bold text-xs flex items-center justify-center shrink-0 mt-0.5">
                    {stop.stop_order}
                  </div>
                  <div className="flex-1 min-w-0">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-[11px] font-mono text-[#B83E4D] uppercase font-bold">
                        {stop.role_title || stop.stop_role}
                      </span>
                      <span className="text-[11px] text-[#7A5E61]">
                        {stop.scheduled_start_time} - {stop.scheduled_end_time}
                      </span>
                    </div>
                    <h5 className="font-playfair font-bold text-base text-[#4D1F22] truncate">
                      {stop.name}
                    </h5>
                    <p className="text-xs text-[#7A5E61] flex items-center gap-1 mt-0.5">
                      <MapPin className="w-3 h-3 text-[#B83E4D] shrink-0" />
                      <span>{stop.district} • {stop.address || ''}</span>
                    </p>
                  </div>
                </div>
              ))}
            </div>

            {/* Modal Footer */}
            <div className="flex items-center justify-between pt-4 border-t border-[#EBDAD7]">
              {selectedItineraryDetail.itinerary_data?.google_maps_full_route_url ? (
                <a
                  href={selectedItineraryDetail.itinerary_data.google_maps_full_route_url}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="text-xs text-[#B83E4D] hover:underline font-semibold flex items-center gap-1"
                >
                  <span>Mở Google Maps</span>
                  <ExternalLink className="w-3 h-3" />
                </a>
              ) : <div />}

              <button
                type="button"
                onClick={() => setSelectedItineraryDetail(null)}
                className="px-4 py-2 bg-[#2B1E1E] text-white rounded-lg text-xs font-semibold uppercase tracking-wider cursor-pointer"
              >
                Đóng
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Minimal Footer for Profile Page */}
      <footer className="w-full max-w-[1240px] mx-auto px-4 sm:px-6 py-4 text-center text-[11px] text-[#7A5E61] font-sans border-t border-[#EFEAE2]">
        © 2026 Couple Assistant. Thiết kế theo phong cách Luxury Editorial.
      </footer>
    </div>
  );
};
