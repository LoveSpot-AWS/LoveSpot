import React, { createContext, useContext, useState, useEffect, useCallback } from 'react';
import {
  login as apiLogin,
  register as apiRegister,
  logout as apiLogout,
  logoutAll as apiLogoutAll,
  confirmRegistration as apiConfirmRegistration,
  completeNewPassword as apiCompleteNewPassword,
  signIn,
  getAuthConfig,
  AuthMode,
  LoginOutcome,
  LoginPayload,
  RegisterPayload,
  SignInResult
} from '../services/authApi';
import { getProfile, UserProfile } from '../services/profileApi';
import { currentToken, onAuthEvent, clearAccessToken } from '../services/apiClient';

/** Bước còn lại sau khi gửi form: 'done' là đã vào; còn lại là bước của Cognito. */
export type AuthStep = LoginOutcome['step'];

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
  /**
   * Tài khoản đang bị khóa có thời hạn hoặc vĩnh viễn (BR-MOD-09): chỉ vào được màn hình giới hạn (lý do, thời hạn, kháng nghị).
   * restriction là xử phạt khóa mới nhất đang hiệu lực, lấy từ kết quả sign-in.
   */
  isRestricted: boolean;
  restriction: SignInResult['restriction'] | null;
  /** Staging bật chế độ Demo: hiện dải "DEMO – dữ liệu thử". */
  isDemo: boolean;
  /** Cách đăng nhập của môi trường: cognito (mật khẩu thật), demo (mã truy cập chung), dev (không mật khẩu). */
  authMode: AuthMode;
  login: (payload: LoginPayload) => Promise<AuthStep>;
  register: (payload: RegisterPayload) => Promise<AuthStep>;
  /** Cognito: nhập mã xác nhận email sau khi đăng ký, rồi đăng nhập. */
  confirmRegistration: (email: string, code: string, password: string) => Promise<AuthStep>;
  /** Cognito: Staff đặt mật khẩu mới ở lần đăng nhập đầu. */
  completeNewPassword: (newPassword: string) => Promise<AuthStep>;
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
  const [authMode, setAuthMode] = useState<AuthMode>('dev');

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
    // Cấu hình trước (Cognito: cấu hình Amplify), rồi mới đọc token.
    await getAuthConfig();
    if (!(await currentToken())) {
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
    getAuthConfig().then((c) => {
      if (!mounted) return;
      setIsDemo(c.demo);
      setAuthMode(c.mode);
    });
    refreshSession().finally(() => mounted && setIsLoading(false));
    const unsubscribe = onAuthEvent((event) => {
      if (event.type === 'LOGOUT') {
        setSession(null);
        setUser(null);
      } else if (event.type === 'RESTRICTED') {
        // Bị khóa trong lúc đang dùng: đọc lại trạng thái để chuyển sang màn hình giới hạn.
        void refreshSession();
      }
    });
    return () => {
      mounted = false;
      unsubscribe();
    };
  }, [refreshSession]);

  const apply = async (outcome: LoginOutcome): Promise<AuthStep> => {
    if (outcome.step === 'done') {
      await applySignIn(outcome.result);
    }
    return outcome.step;
  };

  const login = async (payload: LoginPayload) => apply(await apiLogin(payload));
  const register = async (payload: RegisterPayload) => apply(await apiRegister(payload));
  const confirmRegistration = async (email: string, code: string, password: string) =>
    apply(await apiConfirmRegistration(email, code, password));
  const completeNewPassword = async (newPassword: string) => apply(await apiCompleteNewPassword(newPassword));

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
  const isRestricted = Boolean(session?.profileCompleted && (session.status === 'suspended' || session.status === 'banned'));

  return (
    <AuthContext.Provider
      value={{
        user,
        isAuthenticated: user !== null,
        isLoading,
        needsProfile,
        needsConsent,
        isRestricted,
        restriction: session?.restriction ?? null,
        isDemo,
        authMode,
        login,
        register,
        confirmRegistration,
        completeNewPassword,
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
