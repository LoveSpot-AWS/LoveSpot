import React, { useState } from 'react';
import { Mail, Lock, Eye, EyeOff, User, ArrowLeft, Info, CheckCircle2, Calendar, Heart, Loader2, AlertCircle } from 'lucide-react';
import { useAuth, AuthStep } from '../../contexts/AuthContext';
import { forgotPassword, confirmForgotPassword, resendConfirmationCode } from '../../services/authApi';
import { passwordProblem, PASSWORD_RULE } from '../../services/cognitoAuth';

/** Bước của Cognito hiện thay cho form: nhập mã xác nhận email, đặt mật khẩu mới (Staff), quên mật khẩu. */
type Step = 'form' | 'confirmSignUp' | 'newPassword' | 'forgot' | 'forgotConfirm';

interface AuthPageProps {
  initialMode?: 'login' | 'register';
  onNavigateHome: () => void;
  onNavigateItinerary?: () => void;
}

export const AuthPage: React.FC<AuthPageProps> = ({
  initialMode = 'login',
  onNavigateHome,
  onNavigateItinerary
}) => {
  const { login, register, authMode, confirmRegistration, completeNewPassword } = useAuth();
  // Cognito: mật khẩu thật. Demo (Staging): mã truy cập chung thay mật khẩu. Máy dev: không cần mật khẩu.
  const cognito = authMode === 'cognito';
  const passwordLabel = cognito ? 'Mật khẩu' : 'Mã truy cập';
  const usesPassword = cognito || authMode === 'demo';
  const [mode, setMode] = useState<'login' | 'register'>(initialMode);
  const [step, setStep] = useState<Step>('form');
  const [code, setCode] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [newPasswordConfirm, setNewPasswordConfirm] = useState('');
  const [stepInfo, setStepInfo] = useState<string | null>(null);

  // Form Fields
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);

  // Loading & Submission State
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [serverError, setServerError] = useState<string | null>(null);

  // Errors state
  const [errors, setErrors] = useState<{
    displayName?: string;
    email?: string;
    password?: string;
    confirmPassword?: string;
  }>({});

  // Forgot password modal
  const [feedbackNotice, setFeedbackNotice] = useState<{
    isOpen: boolean;
    title: string;
    message: string;
  } | null>(null);

  // Switch between Login and Register with error reset
  const handleSwitchMode = (newMode: 'login' | 'register') => {
    setMode(newMode);
    setStep('form');
    setStepInfo(null);
    setErrors({});
    setServerError(null);
    setFeedbackNotice(null);
  };

  // Validation Logic
  const validateForm = (): boolean => {
    const newErrors: typeof errors = {};
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

    // Email validation
    if (!email.trim()) {
      newErrors.email = 'Vui lòng nhập địa chỉ email.';
    } else if (!emailRegex.test(email.trim())) {
      newErrors.email = 'Địa chỉ email không hợp lệ (VD: name@example.com).';
    }

    // Cognito: mật khẩu. Demo: mã truy cập chung của môi trường thử.
    if (usesPassword && !password) {
      newErrors.password = cognito ? 'Vui lòng nhập mật khẩu.' : 'Vui lòng nhập mã truy cập.';
    }

    // Register-specific validation
    if (mode === 'register') {
      if (!displayName.trim()) {
        newErrors.displayName = 'Vui lòng nhập tên hiển thị của bạn.';
      } else if (displayName.trim().length < 2) {
        newErrors.displayName = 'Tên hiển thị phải có ít nhất 2 ký tự.';
      }

      if (cognito && password) {
        const problem = passwordProblem(password);
        if (problem) newErrors.password = problem;
        if (confirmPassword !== password) newErrors.confirmPassword = 'Mật khẩu xác nhận không khớp.';
      }
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setServerError(null);

    if (!validateForm()) {
      return;
    }

    await run(async () => {
      if (mode === 'login') {
        afterStep(await login({ email: email.trim(), password }));
      } else {
        // Tên hiển thị được điền sẵn ở bước hoàn tất hồ sơ.
        try {
          sessionStorage.setItem('lovespot.pendingName', displayName.trim());
        } catch {
          // Bỏ qua khi trình duyệt chặn storage.
        }
        afterStep(await register({ email: email.trim(), password, fullName: displayName.trim() }));
      }
    });
  };

  /** Chạy một thao tác của form, hiện lỗi chung. */
  const run = async (work: () => Promise<void>) => {
    setServerError(null);
    setIsSubmitting(true);
    try {
      await work();
    } catch (err: any) {
      setServerError(err?.message || 'Đã có lỗi xảy ra trong quá trình xác thực.');
    } finally {
      setIsSubmitting(false);
    }
  };

  const afterStep = (next: AuthStep) => {
    setCode('');
    switch (next) {
      case 'done':
        onNavigateHome();
        break;
      case 'confirmSignUp':
        setStepInfo(`Mã xác nhận 6 số đã được gửi tới ${email.trim()}. Xem cả thư mục Spam/Quảng cáo.`);
        setStep('confirmSignUp');
        break;
      case 'newPassword':
        setStepInfo('Đây là lần đăng nhập đầu bằng mật khẩu tạm. Hãy đặt mật khẩu mới.');
        setStep('newPassword');
        break;
      case 'resetPassword':
        setStepInfo('Tài khoản cần đặt lại mật khẩu. Nhập email để nhận mã.');
        setStep('forgot');
        break;
    }
  };

  const newPasswordErrors = (): string | null =>
    passwordProblem(newPassword) ?? (newPassword !== newPasswordConfirm ? 'Mật khẩu xác nhận không khớp.' : null);

  const submitStep = async (e: React.FormEvent) => {
    e.preventDefault();
    if (step === 'confirmSignUp') {
      if (!/^\d{6}$/.test(code.trim())) return setServerError('Mã xác nhận gồm 6 chữ số.');
      await run(async () => afterStep(await confirmRegistration(email.trim(), code, password)));
    } else if (step === 'newPassword') {
      const problem = newPasswordErrors();
      if (problem) return setServerError(problem);
      await run(async () => afterStep(await completeNewPassword(newPassword)));
    } else if (step === 'forgot') {
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim())) return setServerError('Địa chỉ email không hợp lệ.');
      await run(async () => {
        await forgotPassword(email);
        // Không cho biết email có tài khoản hay không (Prevent user existence errors).
        setStepInfo(`Nếu ${email.trim()} có tài khoản, mã đặt lại mật khẩu đã được gửi tới email này.`);
        setStep('forgotConfirm');
      });
    } else if (step === 'forgotConfirm') {
      const problem = !/^\d{6}$/.test(code.trim()) ? 'Mã xác nhận gồm 6 chữ số.' : newPasswordErrors();
      if (problem) return setServerError(problem);
      await run(async () => {
        await confirmForgotPassword(email, code, newPassword);
        backToLogin('Đã đặt lại mật khẩu. Hãy đăng nhập bằng mật khẩu mới.');
      });
    }
  };

  const backToLogin = (info: string | null = null) => {
    setStep('form');
    setMode('login');
    setPassword('');
    setCode('');
    setNewPassword('');
    setNewPasswordConfirm('');
    setServerError(null);
    setStepInfo(info);
  };

  const handleForgotPassword = (e: React.MouseEvent) => {
    e.preventDefault();
    setServerError(null);
    setStepInfo(null);
    setStep('forgot');
  };

  const inputClass =
    'w-full pl-10 pr-4 py-3 bg-white/90 border border-[#E5DFD5] rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:bg-white focus:border-[#4D1F22] transition-all';
  const labelClass = 'block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5 font-sans';
  const stepTitle: Record<Exclude<Step, 'form'>, string> = {
    confirmSignUp: 'Xác nhận email',
    newPassword: 'Đặt mật khẩu mới',
    forgot: 'Quên mật khẩu',
    forgotConfirm: 'Đặt lại mật khẩu'
  };

  return (
    <div className="min-h-screen bg-[#FAF7F2] text-[#2B1E1E] flex flex-col justify-between selection:bg-[#B83E4D]/20 selection:text-[#4D1F22]">
      {/* Top Navigation Bar inside Auth */}
      <header className="w-full max-w-[1440px] mx-auto px-6 sm:px-10 py-6 flex items-center justify-between z-20">
        {/* Brand Logo & Name */}
        <button
          onClick={onNavigateHome}
          className="flex items-center gap-2.5 group cursor-pointer focus:outline-none"
          title="Quay lại Trang Chủ"
        >
          <span className="w-2.5 h-2.5 rounded-full bg-[#B83E4D] group-hover:scale-125 transition-transform" />
          <span className="font-playfair text-lg sm:text-xl font-bold tracking-tight text-[#4D1F22] group-hover:text-[#B83E4D] transition-colors">
            Couple Assistant
          </span>
        </button>

        {/* Action: Return to Itinerary or Home */}
        <div className="flex items-center gap-2.5 sm:gap-3">
          {onNavigateItinerary && (
            <button
              onClick={onNavigateItinerary}
              className="hidden sm:inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#B83E4D] font-medium transition-colors cursor-pointer px-3 py-1.5"
            >
              <Calendar className="w-3.5 h-3.5 text-[#B83E4D]" />
              <span>Xem Lịch Trình</span>
            </button>
          )}

          <button
            onClick={onNavigateHome}
            className="inline-flex items-center gap-1.5 text-xs text-[#7A5E61] hover:text-[#4D1F22] border border-[#E5DFD5] hover:border-[#B83E4D] bg-white/80 hover:bg-white px-3.5 py-1.5 rounded-full transition-all cursor-pointer shadow-2xs"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            <span>Trang Chủ</span>
          </button>
        </div>
      </header>

      {/* Main Content: Split Two-Column Layout on Desktop */}
      <main className="flex-1 max-w-[1440px] w-full mx-auto px-4 sm:px-10 py-4 sm:py-8 flex items-center justify-center">
        <div className="w-full grid grid-cols-1 lg:grid-cols-12 gap-8 lg:gap-12 items-center bg-[#FAF7F2] rounded-2xl overflow-hidden">
          {/* Left Column: Form Section */}
          <div className="lg:col-span-6 xl:col-span-5 max-w-[460px] w-full mx-auto py-4 sm:py-8">
            {/* Mode Switcher Segmented Control */}
            <div className="inline-flex p-1 bg-[#EFEAE2] rounded-full mb-8 shadow-inner">
              <button
                type="button"
                onClick={() => handleSwitchMode('login')}
                className={`px-5 py-2 text-xs font-semibold rounded-full transition-all duration-200 cursor-pointer ${
                  mode === 'login'
                    ? 'bg-white text-[#2B1E1E] shadow-sm'
                    : 'text-[#7A5E61] hover:text-[#2B1E1E]'
                }`}
              >
                Đăng Nhập
              </button>
              <button
                type="button"
                onClick={() => handleSwitchMode('register')}
                className={`px-5 py-2 text-xs font-semibold rounded-full transition-all duration-200 cursor-pointer ${
                  mode === 'register'
                    ? 'bg-white text-[#2B1E1E] shadow-sm'
                    : 'text-[#7A5E61] hover:text-[#2B1E1E]'
                }`}
              >
                Đăng Ký
              </button>
            </div>

            {/* Header Titles */}
            <div className="mb-6">
              <h1 className="font-playfair text-3xl sm:text-4xl lg:text-[42px] font-bold text-[#2B1E1E] tracking-tight leading-[1.15] mb-3">
                {mode === 'login' ? 'Chào mừng trở lại' : 'Bắt đầu hành trình của bạn'}
              </h1>
              <p className="font-playfair italic text-sm sm:text-base text-[#7A5E61] leading-relaxed">
                {mode === 'login'
                  ? 'Mỗi cuộc hẹn đều bắt đầu từ một khoảnh khắc.'
                  : 'Cùng người thương lưu giữ những điểm hẹn đáng nhớ tại TP.HCM.'}
              </p>
            </div>

            {/* Server Error Alert */}
            {serverError && (
              <div className="mb-5 p-3.5 bg-[#FDEEED] border border-[#F4CBC6] rounded-xl text-xs text-[#B83E4D] flex items-center gap-2.5">
                <AlertCircle className="w-4 h-4 shrink-0" />
                <span>{serverError}</span>
              </div>
            )}

            {/* Thông báo của bước Cognito (mã đã gửi, đặt lại mật khẩu xong...) */}
            {stepInfo && (
              <div className="mb-5 p-3.5 bg-[#F1F7EE] border border-[#CFE3C6] rounded-xl text-xs text-[#3E6B34] flex items-center gap-2.5">
                <CheckCircle2 className="w-4 h-4 shrink-0" />
                <span>{stepInfo}</span>
              </div>
            )}

            {/* Bước của Cognito: thay cho form đăng nhập, đăng ký */}
            {step !== 'form' ? (
              <form onSubmit={submitStep} noValidate className="space-y-4 sm:space-y-5">
                <h2 className="font-playfair text-xl font-bold text-[#2B1E1E]">{stepTitle[step]}</h2>

                {(step === 'forgot' || step === 'forgotConfirm' || step === 'confirmSignUp') && (
                  <div>
                    <label htmlFor="stepEmail" className={labelClass}>Địa chỉ Email</label>
                    <div className="relative">
                      <Mail className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                      <input
                        id="stepEmail"
                        type="email"
                        autoComplete="email"
                        value={email}
                        disabled={step !== 'forgot'}
                        onChange={(e) => setEmail(e.target.value)}
                        className={inputClass}
                      />
                    </div>
                  </div>
                )}

                {(step === 'confirmSignUp' || step === 'forgotConfirm') && (
                  <div>
                    <label htmlFor="code" className={labelClass}>Mã xác nhận</label>
                    <div className="relative">
                      <CheckCircle2 className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                      <input
                        id="code"
                        inputMode="numeric"
                        autoComplete="one-time-code"
                        maxLength={6}
                        placeholder="6 chữ số trong email"
                        value={code}
                        onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
                        className={inputClass}
                      />
                    </div>
                  </div>
                )}

                {(step === 'newPassword' || step === 'forgotConfirm') && (
                  <>
                    <div>
                      <label htmlFor="newPassword" className={labelClass}>Mật khẩu mới</label>
                      <div className="relative">
                        <Lock className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                        <input
                          id="newPassword"
                          type={showPassword ? 'text' : 'password'}
                          autoComplete="new-password"
                          placeholder={PASSWORD_RULE}
                          value={newPassword}
                          onChange={(e) => setNewPassword(e.target.value)}
                          className={inputClass}
                        />
                      </div>
                    </div>
                    <div>
                      <label htmlFor="newPasswordConfirm" className={labelClass}>Xác nhận mật khẩu mới</label>
                      <div className="relative">
                        <Lock className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                        <input
                          id="newPasswordConfirm"
                          type={showPassword ? 'text' : 'password'}
                          autoComplete="new-password"
                          placeholder="Nhập lại mật khẩu mới"
                          value={newPasswordConfirm}
                          onChange={(e) => setNewPasswordConfirm(e.target.value)}
                          className={inputClass}
                        />
                      </div>
                    </div>
                  </>
                )}

                <div className="pt-2">
                  <button
                    type="submit"
                    disabled={isSubmitting}
                    className="w-full bg-[#2B1E1E] hover:bg-[#1D1414] disabled:opacity-60 text-[#FAF7F2] font-semibold text-xs uppercase tracking-[0.14em] py-3.5 rounded-lg shadow-sm hover:shadow active:scale-[0.99] transition-all duration-200 cursor-pointer flex items-center justify-center gap-2"
                  >
                    {isSubmitting ? (
                      <>
                        <Loader2 className="w-4 h-4 animate-spin text-white" />
                        <span>Đang xử lý...</span>
                      </>
                    ) : (
                      <span>{step === 'forgot' ? 'Gửi mã' : 'Xác nhận'}</span>
                    )}
                  </button>
                </div>

                <div className="flex items-center justify-between text-xs text-[#7A5E61] pt-1">
                  <button
                    type="button"
                    onClick={() => backToLogin()}
                    className="inline-flex items-center gap-1 hover:text-[#2B1E1E] cursor-pointer"
                  >
                    <ArrowLeft className="w-3.5 h-3.5" />
                    <span>Quay lại đăng nhập</span>
                  </button>
                  {step === 'confirmSignUp' && (
                    <button
                      type="button"
                      disabled={isSubmitting}
                      onClick={() =>
                        run(async () => {
                          await resendConfirmationCode(email);
                          setStepInfo(`Đã gửi lại mã tới ${email.trim()}.`);
                        })
                      }
                      className="font-semibold text-[#2B1E1E] hover:text-[#B83E4D] underline cursor-pointer"
                    >
                      Gửi lại mã
                    </button>
                  )}
                </div>
              </form>
            ) : (
            <form onSubmit={handleSubmit} noValidate className="space-y-4 sm:space-y-5">
              {/* Register: Display Name */}
              {mode === 'register' && (
                <div>
                  <label
                    htmlFor="displayName"
                    className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5 font-sans"
                  >
                    Họ và tên
                  </label>
                  <div className="relative">
                    <User className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                    <input
                      id="displayName"
                      name="displayName"
                      type="text"
                      autoComplete="name"
                      placeholder="VD: Nguyễn Văn A"
                      value={displayName}
                      onChange={(e) => {
                        setDisplayName(e.target.value);
                        if (errors.displayName) setErrors((prev) => ({ ...prev, displayName: undefined }));
                      }}
                      className={`w-full pl-10 pr-4 py-3 bg-white/90 border rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:bg-white transition-all ${
                        errors.displayName
                          ? 'border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]'
                          : 'border-[#E5DFD5] focus:border-[#4D1F22]'
                      }`}
                    />
                  </div>
                  {errors.displayName && (
                    <p className="text-[11px] text-[#B83E4D] mt-1.5 flex items-center gap-1">
                      <span className="w-1 h-1 rounded-full bg-[#B83E4D]" />
                      {errors.displayName}
                    </p>
                  )}
                </div>
              )}

              {/* Email */}
              <div>
                <label
                  htmlFor="email"
                  className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5 font-sans"
                >
                  Địa chỉ Email
                </label>
                <div className="relative">
                  <Mail className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="email"
                    name="email"
                    type="email"
                    autoComplete="email"
                    placeholder="name@example.com"
                    value={email}
                    onChange={(e) => {
                      setEmail(e.target.value);
                      if (errors.email) setErrors((prev) => ({ ...prev, email: undefined }));
                    }}
                    className={`w-full pl-10 pr-4 py-3 bg-white/90 border rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:bg-white transition-all ${
                      errors.email
                        ? 'border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]'
                        : 'border-[#E5DFD5] focus:border-[#4D1F22]'
                    }`}
                  />
                </div>
                {errors.email && (
                  <p className="text-[11px] text-[#B83E4D] mt-1.5 flex items-center gap-1">
                    <span className="w-1 h-1 rounded-full bg-[#B83E4D]" />
                    {errors.email}
                  </p>
                )}
              </div>

              {/* Mã truy cập (chỉ chế độ Demo); máy dev không cần */}
              {usesPassword && (
              <div>
                <label
                  htmlFor="password"
                  className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5 font-sans"
                >
                  {passwordLabel}
                </label>
                <div className="relative">
                  <Lock className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="password"
                    name="password"
                    type={showPassword ? 'text' : 'password'}
                    // Demo: mã truy cập chung, không để trình duyệt lưu và tự điền mã cũ (gây 401). Cognito: mật khẩu thật.
                    autoComplete={!cognito ? 'off' : mode === 'login' ? 'current-password' : 'new-password'}
                    placeholder={cognito ? (mode === 'register' ? PASSWORD_RULE : 'Mật khẩu của bạn') : 'Mã truy cập do nhóm cung cấp'}
                    value={password}
                    onChange={(e) => {
                      setPassword(e.target.value);
                      if (errors.password) setErrors((prev) => ({ ...prev, password: undefined }));
                    }}
                    className={`w-full pl-10 pr-11 py-3 bg-white/90 border rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:bg-white transition-all ${
                      errors.password
                        ? 'border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]'
                        : 'border-[#E5DFD5] focus:border-[#4D1F22]'
                    }`}
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword(!showPassword)}
                    aria-label={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                    className="absolute right-3.5 top-1/2 -translate-y-1/2 text-[#9C8B8E] hover:text-[#4D1F22] transition-colors cursor-pointer"
                  >
                    {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                  </button>
                </div>
                {errors.password && (
                  <p className="text-[11px] text-[#B83E4D] mt-1.5 flex items-center gap-1">
                    <span className="w-1 h-1 rounded-full bg-[#B83E4D]" />
                    {errors.password}
                  </p>
                )}
              </div>
              )}

              {/* Xác nhận mật khẩu: chỉ khi đăng ký bằng Cognito */}
              {mode === 'register' && cognito && (
                <div>
                  <label
                    htmlFor="confirmPassword"
                    className="block text-xs font-medium uppercase tracking-wider text-[#4D1F22] mb-1.5 font-sans"
                  >
                    Xác nhận mật khẩu
                  </label>
                  <div className="relative">
                    <Lock className="w-4 h-4 text-[#9C8B8E] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                    <input
                      id="confirmPassword"
                      name="confirmPassword"
                      type={showConfirmPassword ? 'text' : 'password'}
                      autoComplete="new-password"
                      placeholder="Nhập lại mật khẩu"
                      value={confirmPassword}
                      onChange={(e) => {
                        setConfirmPassword(e.target.value);
                        if (errors.confirmPassword) setErrors((prev) => ({ ...prev, confirmPassword: undefined }));
                      }}
                      className={`w-full pl-10 pr-11 py-3 bg-white/90 border rounded-lg text-sm text-[#2B1E1E] placeholder-[#B5A8A6] focus:outline-none focus:bg-white transition-all ${
                        errors.confirmPassword
                          ? 'border-[#B83E4D] focus:ring-1 focus:ring-[#B83E4D]'
                          : 'border-[#E5DFD5] focus:border-[#4D1F22]'
                      }`}
                    />
                    <button
                      type="button"
                      onClick={() => setShowConfirmPassword(!showConfirmPassword)}
                      aria-label={showConfirmPassword ? 'Ẩn mật khẩu xác nhận' : 'Hiện mật khẩu xác nhận'}
                      className="absolute right-3.5 top-1/2 -translate-y-1/2 text-[#9C8B8E] hover:text-[#4D1F22] transition-colors cursor-pointer"
                    >
                      {showConfirmPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                    </button>
                  </div>
                  {errors.confirmPassword && (
                    <p className="text-[11px] text-[#B83E4D] mt-1.5 flex items-center gap-1">
                      <span className="w-1 h-1 rounded-full bg-[#B83E4D]" />
                      {errors.confirmPassword}
                    </p>
                  )}
                </div>
              )}

              {/* Login Extra Row: Remember Me & Forgot Password */}
              {mode === 'login' && (
                <div className="flex items-center justify-between text-xs pt-1">
                  <label className="flex items-center gap-2 cursor-pointer select-none text-[#7A5E61] hover:text-[#2B1E1E]">
                    <input
                      type="checkbox"
                      checked={rememberMe}
                      onChange={(e) => setRememberMe(e.target.checked)}
                      className="w-3.5 h-3.5 rounded border-[#E5DFD5] text-[#2B1E1E] focus:ring-0 cursor-pointer accent-[#2B1E1E]"
                    />
                    <span>Ghi nhớ tôi</span>
                  </label>

                  <button
                    type="button"
                    hidden={!cognito}
                    onClick={handleForgotPassword}
                    className="text-[#7A5E61] hover:text-[#B83E4D] hover:underline cursor-pointer transition-colors"
                  >
                    Quên mật khẩu?
                  </button>
                </div>
              )}

              {/* Submit Button */}
              <div className="pt-2">
                <button
                  type="submit"
                  disabled={isSubmitting}
                  className="w-full bg-[#2B1E1E] hover:bg-[#1D1414] disabled:opacity-60 text-[#FAF7F2] font-semibold text-xs uppercase tracking-[0.14em] py-3.5 rounded-lg shadow-sm hover:shadow active:scale-[0.99] transition-all duration-200 cursor-pointer flex items-center justify-center gap-2"
                >
                  {isSubmitting ? (
                    <>
                      <Loader2 className="w-4 h-4 animate-spin text-white" />
                      <span>Đang xử lý...</span>
                    </>
                  ) : (
                    <span>{mode === 'login' ? 'Đăng Nhập' : 'Tạo Tài Khoản'}</span>
                  )}
                </button>
              </div>

              {/* Bottom Switch Link */}
              <div className="text-center pt-3 text-xs text-[#7A5E61]">
                {mode === 'login' ? (
                  <p>
                    Chưa có tài khoản?{' '}
                    <button
                      type="button"
                      onClick={() => handleSwitchMode('register')}
                      className="font-bold text-[#2B1E1E] hover:text-[#B83E4D] underline cursor-pointer ml-1"
                    >
                      Đăng ký ngay
                    </button>
                  </p>
                ) : (
                  <p>
                    Đã có tài khoản?{' '}
                    <button
                      type="button"
                      onClick={() => handleSwitchMode('login')}
                      className="font-bold text-[#2B1E1E] hover:text-[#B83E4D] underline cursor-pointer ml-1"
                    >
                      Đăng nhập ngay
                    </button>
                  </p>
                )}
              </div>
            </form>
            )}
          </div>

          {/* Right Column: Visual Artwork (Desktop Only) */}
          <div className="hidden lg:block lg:col-span-6 xl:col-span-7 h-full min-h-[560px] relative rounded-2xl overflow-hidden shadow-xs border border-[#EFEAE2]">
            <div className="absolute inset-0">
              <img
                src="/picture/auth-romance-art.jpg"
                alt="Couple Assistant Romantic Visual"
                className="w-full h-full object-cover object-right"
              />
              <div className="absolute inset-0 bg-gradient-to-r from-[#FAF7F2] via-[#FAF7F2]/30 to-transparent" />
              <div className="absolute inset-0 bg-gradient-to-t from-[#FAF7F2]/40 via-transparent to-transparent" />
            </div>

            <div className="absolute bottom-8 left-8 right-8 z-10">
              <div className="inline-flex items-center gap-2 px-3 py-1 rounded-full bg-white/70 backdrop-blur-md border border-white/60 text-[11px] text-[#4D1F22] font-semibold uppercase tracking-wider mb-2">
                <Heart className="w-3 h-3 text-[#B83E4D] fill-[#B83E4D]" />
                <span>Couple Assistant • TP.HCM</span>
              </div>
              <p className="font-playfair text-sm text-[#2B1E1E]/90 italic drop-shadow-xs max-w-sm">
                "Khám phá những điểm hẹn lãng mạn, ẩm thực tinh hoa và lịch trình hoàn hảo cho hai người."
              </p>
            </div>
          </div>
        </div>
      </main>

      {/* Forgot Password Notice Modal */}
      {feedbackNotice && feedbackNotice.isOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/40 backdrop-blur-xs">
          <div className="bg-[#FFFDFC] border border-[#EBDAD7] rounded-xl max-w-md w-full p-6 shadow-2xl animate-in fade-in zoom-in-95 duration-200">
            <div className="flex items-start gap-3.5 mb-4">
              <div className="w-10 h-10 rounded-full bg-[#FDEEED] text-[#B83E4D] flex items-center justify-center shrink-0">
                <Info className="w-5 h-5" />
              </div>
              <div>
                <h3 className="font-playfair text-lg font-bold text-[#2B1E1E]">
                  {feedbackNotice.title}
                </h3>
                <p className="text-xs text-[#7A5E61] mt-1.5 leading-relaxed font-sans">
                  {feedbackNotice.message}
                </p>
              </div>
            </div>

            <div className="flex justify-end gap-2 pt-2 border-t border-[#EBDAD7]/60">
              <button
                type="button"
                onClick={() => setFeedbackNotice(null)}
                className="px-4 py-2 bg-[#2B1E1E] hover:bg-[#1D1414] text-white rounded-lg text-xs font-semibold uppercase tracking-wider cursor-pointer transition-colors"
              >
                Đã Hiểu
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Minimal Footer for Auth Page */}
      <footer className="w-full max-w-[1440px] mx-auto px-6 sm:px-10 py-4 text-center text-[11px] text-[#7A5E61] font-sans border-t border-[#EFEAE2]">
        © 2026 Couple Assistant. Thiết kế theo phong cách Luxury Editorial.
      </footer>
    </div>
  );
};
