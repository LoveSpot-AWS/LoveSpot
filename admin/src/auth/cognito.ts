// Đăng nhập web quản trị bằng Amazon Cognito qua Amplify v6, cùng user pool và app client với web người dùng
// (deploy/cognito-setup.md): SRP, mật khẩu không gửi qua mạng. Cấu hình lấy từ GET /api/auth/config lúc mở trang.
// Staff do Admin tạo nhận mật khẩu tạm qua email (BR-ADM-13): lần đầu phải đặt mật khẩu mới.
// Lỗi đăng nhập báo chung chung, không cho biết email có tài khoản hay không.
import { Amplify } from 'aws-amplify'
import { confirmSignIn, fetchAuthSession, signIn, signOut } from 'aws-amplify/auth'

export type CognitoConfig = { region: string; userPoolId: string; clientId: string }

let configured = false

export function configureCognito(config: CognitoConfig) {
  if (configured) return
  Amplify.configure({
    Auth: { Cognito: { userPoolId: config.userPoolId, userPoolClientId: config.clientId, loginWith: { email: true } } },
  })
  configured = true
}

export type SignInStep = 'done' | 'newPassword'

export const PASSWORD_RULE = 'Mật khẩu tối thiểu 8 ký tự, có chữ hoa, chữ thường, số và ký tự đặc biệt.'

export class CognitoAuthError extends Error {
  readonly code: string
  constructor(message: string, code: string) {
    super(message)
    this.code = code
  }
}

function translate(err: unknown): CognitoAuthError {
  const name = (err as { name?: string })?.name ?? 'Unknown'
  switch (name) {
    case 'NotAuthorizedException':
    case 'UserNotFoundException':
      return new CognitoAuthError('Email hoặc mật khẩu không đúng.', name)
    case 'InvalidPasswordException':
      return new CognitoAuthError(PASSWORD_RULE, name)
    case 'LimitExceededException':
    case 'TooManyRequestsException':
    case 'TooManyFailedAttemptsException':
      return new CognitoAuthError('Quá nhiều lần thử. Thử lại sau.', name)
    case 'UserNotConfirmedException':
      return new CognitoAuthError('Tài khoản chưa xác thực email. Xác thực trên trang Lovespot rồi đăng nhập lại.', name)
    default:
      return new CognitoAuthError('Không kết nối được dịch vụ đăng nhập. Thử lại sau.', name)
  }
}

function toStep(step: string): SignInStep {
  if (step === 'DONE') return 'done'
  if (step === 'CONFIRM_SIGN_IN_WITH_NEW_PASSWORD_REQUIRED') return 'newPassword'
  // MFA, đăng ký chưa xác nhận…: pool không bật cho Staff, Admin.
  throw new CognitoAuthError('Bước đăng nhập này chưa được hỗ trợ trên web quản trị.', step)
}

export async function cognitoSignIn(email: string, password: string): Promise<SignInStep> {
  try {
    try {
      return toStep((await signIn({ username: email, password })).nextStep.signInStep)
    } catch (err) {
      if ((err as { name?: string })?.name !== 'UserAlreadyAuthenticatedException') throw err
      await signOut()
      return toStep((await signIn({ username: email, password })).nextStep.signInStep)
    }
  } catch (err) {
    throw err instanceof CognitoAuthError ? err : translate(err)
  }
}

export async function cognitoCompleteNewPassword(newPassword: string): Promise<SignInStep> {
  try {
    return toStep((await confirmSignIn({ challengeResponse: newPassword })).nextStep.signInStep)
  } catch (err) {
    throw err instanceof CognitoAuthError ? err : translate(err)
  }
}

export async function cognitoSignOut() {
  try {
    await signOut()
  } catch {
    // Mất mạng: token trong máy bị xóa ở lần đăng nhập sau.
  }
}

/** ID token hiện tại (Amplify tự làm mới); null khi chưa đăng nhập. */
export async function cognitoIdToken(): Promise<string | null> {
  try {
    return (await fetchAuthSession()).tokens?.idToken?.toString() ?? null
  } catch {
    return null
  }
}
