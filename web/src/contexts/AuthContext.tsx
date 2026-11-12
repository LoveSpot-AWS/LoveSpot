import React, { createContext, useContext, useState, useEffect, useCallback } from 'react';
import {
  login as apiLogin,
  register as apiRegister,
  logout as apiLogout,
  logoutAll as apiLogoutAll,
  signIn,
  isDemoMode,
  LoginPayload,
  RegisterPayload,
  SignInResult
} from '../services/authApi';
import { getProfile, UserProfile } from '../services/profileApi';
import { getAccessToken, onAuthEvent, clearAccessToken } from '../services/apiClient';

/**
 * Phiên đăng nhập với backend LoveSpot.
 * Sau khi có token, POST /api/me/sign-in cho biết:
 * - chưa có hồ sơ → needsProfile: hiện bước hoàn tất hồ sơ và đồng ý chính sách (BR-ACC-01, 02, 14, 15);
 * - phải đồng ý phiên bản chính sách mới → needsConsent (BR-ADM-15).
 */
interface AuthContextType {
  user: UserProfile | null;
  /** Có token và hồ sơ đã dùng được (đã hoàn tất, đã đồng ý chính sách). */
  isAuthenticated: boolean;
  isLoading: boolean;
  /** Đã đăng nhập nhưng chưa có hồ sơ LoveSpot. */
  needsProfile: boolean;
  /** Đã có hồ sơ nhưng phải đồng ý phiên bản chính sách hiện hành. */
  needsConsent: boolean;
  /** Staging bật chế độ Demo: hiện dải "DEMO – dữ liệu thử", ô mật khẩu là mã truy cập. */
  isDemo: boolean;
  login: (payload: LoginPayload) => Promise<void>;
  register: (payload: RegisterPayload) => Promise<void>;
  logout: () => Promise<void>;
  logoutAll: () => Promise<void>;
  refreshProfile: () => Promise<void>;
  /** Gọi lại sign-in sau khi hoàn tất hồ sơ hoặc đồng ý chính sách. */
  refreshSession: () => Promise<void>;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

export const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [session, setSession] = useState<SignInResult | null>(null);
  const [isDemo, setIsDemo] = useState<boolean>(false);

  const applySignIn = useCallback(async (result: SignInResult | null) => {
    setSession(result);
    if (result?.profileCompleted && !result.consentRequired) {
      try {
        setUser(await getProfile());
      } catch {
        setUser(null);
      }
    } else {
      setUser(null);
    }
  }, []);

  const refreshSession = useCallback(async () => {
    if (!getAccessToken()) {
      await applySignIn(null);
      return;
    }
    try {
      await applySignIn(await signIn());
    } catch {
      clearAccessToken();
      await applySignIn(null);
    }
  }, [applySignIn]);

  useEffect(() => {
    let mounted = true;
    isDemoMode().then((demo) => mounted && setIsDemo(demo));
    refreshSession().finally(() => mounted && setIsLoading(false));
    const unsubscribe = onAuthEvent((event) => {
      if (event.type === 'LOGOUT') {
        setSession(null);
        setUser(null);
      }
    });
    return () => {
      mounted = false;
      unsubscribe();
    };
  }, [refreshSession]);

  const login = async (payload: LoginPayload) => {
    await applySignIn(await apiLogin(payload));
  };

  const register = async (payload: RegisterPayload) => {
    await applySignIn(await apiRegister(payload));
  };

  const logout = async () => {
    await apiLogout();
    setSession(null);
    setUser(null);
  };

  const logoutAll = async () => {
    await apiLogoutAll();
    setSession(null);
    setUser(null);
  };

  const refreshProfile = async () => {
    if (user) {
      setUser(await getProfile());
    }
  };

  const needsProfile = Boolean(session && !session.profileCompleted);
  const needsConsent = Boolean(session?.profileCompleted && session.consentRequired);

  return (
    <AuthContext.Provider
      value={{
        user,
        isAuthenticated: user !== null,
        isLoading,
        needsProfile,
        needsConsent,
        isDemo,
        login,
        register,
        logout,
        logoutAll,
        refreshProfile,
        refreshSession
      }}
    >
      {children}
    </AuthContext.Provider>
  );
};

export function useAuth(): AuthContextType {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return context;
}
