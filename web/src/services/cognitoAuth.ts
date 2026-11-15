/**
 * Đăng nhập bằng Amazon Cognito qua Amplify v6 (deploy/cognito-setup.md): form của nhóm, SRP (mật khẩu không gửi qua mạng),
 * không dùng managed login. Cấu hình (region, user pool, app client) lấy từ GET /api/auth/config lúc mở trang, không có biến build.
 * Token do Amplify giữ trong localStorage và tự làm mới bằng refresh token; API nhận ID token.
 *
 * Lỗi đăng nhập, quên mật khẩu báo chung chung, không cho biết email có tài khoản hay không (pool bật Prevent user existence errors).
 */
import { Amplify } from 'aws-amplify';
import {
  signIn as amplifySignIn,
  signUp as amplifySignUp,
  confirmSignUp as amplifyConfirmSignUp,
  resendSignUpCode,
  confirmSignIn,
  resetPassword,
  confirmResetPassword,
  signOut as amplifySignOut,
  fetchAuthSession
} from 'aws-amplify/auth';

export interface CognitoConfig {
  region: string;
  userPoolId: string;
  clientId: string;
}

let configured = false;

export function configureCognito(config: CognitoConfig): void {
  if (configured) return;
  Amplify.configure({
    Auth: {
      Cognito: {
        userPoolId: config.userPoolId,
        userPoolClientId: config.clientId,
        loginWith: { email: true }
      }
    }
  });
  configured = true;
}

/** Bước tiếp theo sau khi gửi email, mật khẩu. */
export type CognitoStep = 'done' | 'confirmSignUp' | 'newPassword' | 'resetPassword';

/** Lỗi đã dịch sang tiếng Việt, không lộ email có tài khoản hay không. */
export class CognitoAuthError extends Error {
  constructor(message: string, readonly code: string) {
    super(message);
    this.name = 'CognitoAuthError';
  }
}

export const PASSWORD_RULE = 'Mật khẩu tối thiểu 8 ký tự, có chữ hoa, chữ thường, số và ký tự đặc biệt.';

/** Cùng chính sách mật khẩu của pool (C1), để báo lỗi trước khi gửi. */
export function passwordProblem(password: string): string | null {
  const ok =
    password.length >= 8 &&
    /[A-Z]/.test(password) &&
    /[a-z]/.test(password) &&
    /[0-9]/.test(password) &&
    /[^A-Za-z0-9]/.test(password);
  return ok ? null : PASSWORD_RULE;
}

function translate(err: unknown): CognitoAuthError {
  const name = (err as { name?: string })?.name ?? 'Unknown';
  switch (name) {
    case 'NotAuthorizedException':
    case 'UserNotFoundException':
      return new CognitoAuthError('Email hoặc mật khẩu không đúng.', name);
    case 'UsernameExistsException':
      return new CognitoAuthError(
        'Không đăng ký được bằng email này. Nếu bạn đã có tài khoản, hãy đăng nhập hoặc dùng "Quên mật khẩu".',
        name
      );
    case 'CodeMismatchException':
      return new CognitoAuthError('Mã xác nhận không đúng.', name);
    case 'ExpiredCodeException':
      return new CognitoAuthError('Mã xác nhận đã hết hạn. Hãy gửi lại mã mới.', name);
    case 'InvalidPasswordException':
      return new CognitoAuthError(PASSWORD_RULE, name);
    case 'LimitExceededException':
    case 'TooManyRequestsException':
    case 'TooManyFailedAttemptsException':
      return new CognitoAuthError('Hệ thống tạm thời không xử lý được yêu cầu (quá nhiều lần thử hoặc hết hạn mức gửi email). Thử lại sau.', name);
    case 'InvalidParameterException':
      return new CognitoAuthError('Thông tin chưa hợp lệ. Kiểm tra lại email và mật khẩu.', name);
    default:
      return new CognitoAuthError('Không kết nối được dịch vụ đăng nhập. Thử lại sau.', name);
  }
}

async function attempt<T>(work: () => Promise<T>): Promise<T> {
  try {
    return await work();
  } catch (err) {
    throw translate(err);
  }
}

function toStep(signInStep: string): CognitoStep {
  switch (signInStep) {
    case 'DONE':
      return 'done';
    case 'CONFIRM_SIGN_UP':
      return 'confirmSignUp';
    case 'CONFIRM_SIGN_IN_WITH_NEW_PASSWORD_REQUIRED':
      return 'newPassword';
    case 'RESET_PASSWORD':
      return 'resetPassword';
    default:
      // MFA, chọn cách đăng nhập: pool không bật (No MFA, chỉ SRP).
      throw new CognitoAuthError('Bước đăng nhập này chưa được hỗ trợ.', signInStep);
  }
}

/** Đăng nhập bằng SRP. Còn phiên cũ của tài khoản khác thì đăng xuất trước. */
export async function cognitoSignIn(email: string, password: string): Promise<CognitoStep> {
  return attempt(async () => {
    try {
      const { nextStep } = await amplifySignIn({ username: email, password });
      return toStep(nextStep.signInStep);
    } catch (err) {
      const name = (err as { name?: string })?.name;
      if (name === 'UserNotConfirmedException') return 'confirmSignUp';
      if (name === 'UserAlreadyAuthenticatedException') {
        await amplifySignOut();
        const { nextStep } = await amplifySignIn({ username: email, password });
        return toStep(nextStep.signInStep);
      }
      throw err;
    }
  });
}

/** Đăng ký (BR-ACC-13): Cognito gửi mã 6 số tới email; hồ sơ Lovespot tạo ở bước hoàn tất hồ sơ. */
export async function cognitoSignUp(email: string, password: string): Promise<void> {
  await attempt(() => amplifySignUp({ username: email, password, options: { userAttributes: { email } } }));
}

export async function cognitoConfirmSignUp(email: string, code: string): Promise<void> {
  await attempt(() => amplifyConfirmSignUp({ username: email, confirmationCode: code.trim() }));
}

export async function cognitoResendCode(email: string): Promise<void> {
  await attempt(() => resendSignUpCode({ username: email }));
}

/** Staff đăng nhập lần đầu bằng mật khẩu tạm (BR-ADM-13): đặt mật khẩu mới. */
export async function cognitoCompleteNewPassword(newPassword: string): Promise<CognitoStep> {
  return attempt(async () => toStep((await confirmSignIn({ challengeResponse: newPassword })).nextStep.signInStep));
}

/** Quên mật khẩu, chỉ qua email (BR-ACC-12). Không báo email có tài khoản hay không. */
export async function cognitoForgotPassword(email: string): Promise<void> {
  await attempt(() => resetPassword({ username: email }));
}

export async function cognitoConfirmForgotPassword(email: string, code: string, newPassword: string): Promise<void> {
  await attempt(() => confirmResetPassword({ username: email, confirmationCode: code.trim(), newPassword }));
}

export async function cognitoSignOut(): Promise<void> {
  try {
    await amplifySignOut();
  } catch {
    // Mất mạng: token trong máy vẫn bị xóa ở lần đăng nhập sau.
  }
}

/** ID token hiện tại (Amplify tự làm mới khi sắp hết hạn); null khi chưa đăng nhập. */
export async function cognitoIdToken(): Promise<string | null> {
  try {
    return (await fetchAuthSession()).tokens?.idToken?.toString() ?? null;
  } catch {
    return null;
  }
}
