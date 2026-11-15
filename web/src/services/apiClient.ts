/**
 * API client dùng chung, nối với backend LoveSpot (/api/*).
 *
 * - Đăng nhập dev/Demo: token giữ trong sessionStorage của tab, hết hạn thì đăng nhập lại.
 * - Đăng nhập Cognito: ID token lấy từ Amplify ở mỗi request (setTokenProvider), Amplify tự làm mới.
 * - Lỗi backend trả theo ProblemDetails (RFC 9457) kèm "code"; lớp này đổi sang ApiError mà các component đang dùng:
 *   code → errorCode, title → message, errors (lỗi từng trường) → details.
 */

/** Giữ lại cho tương thích với code cũ; backend LoveSpot không bọc dữ liệu trong { status, data }. */
export interface ApiResponse<T> {
  status: string;
  message?: string;
  data: T;
}

export class ApiError extends Error {
  status: number;
  errorCode?: string;
  details?: unknown;

  constructor(message: string, status: number, errorCode?: string, details?: unknown) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.errorCode = errorCode;
    this.details = details;
  }
}

const TOKEN_KEY = 'lovespot.accessToken';

function readToken(): string | null {
  try {
    return sessionStorage.getItem(TOKEN_KEY);
  } catch {
    return null;
  }
}

let memoryAccessToken: string | null = readToken();

export function getAccessToken(): string | null {
  return memoryAccessToken;
}

export function setAccessToken(token: string | null): void {
  memoryAccessToken = token;
  try {
    if (token) sessionStorage.setItem(TOKEN_KEY, token);
    else sessionStorage.removeItem(TOKEN_KEY);
  } catch {
    // Trình duyệt chặn storage: vẫn dùng được trong bộ nhớ.
  }
  notifyAuthListeners({ type: token ? 'LOGIN' : 'LOGOUT', token });
}

export function clearAccessToken(): void {
  setAccessToken(null);
}

/** RESTRICTED: API báo tài khoản vừa bị khóa (ACC_RESTRICTED) khi đang dùng; AuthContext gọi sign-in lại để hiện màn hình giới hạn. */
type AuthEvent = { type: 'LOGIN' | 'LOGOUT' | 'REFRESH' | 'RESTRICTED'; token?: string | null };
type AuthEventListener = (event: AuthEvent) => void;
const authListeners: Set<AuthEventListener> = new Set();

export function onAuthEvent(listener: AuthEventListener): () => void {
  authListeners.add(listener);
  return () => authListeners.delete(listener);
}

function notifyAuthListeners(event: AuthEvent) {
  authListeners.forEach((l) => l(event));
}

/**
 * Đăng nhập bằng Cognito: token lấy từ Amplify ở mỗi lần gọi (Amplify giữ trong localStorage và tự làm mới), không lưu ở
 * sessionStorage. Dev, Demo: không đặt, dùng token trong sessionStorage như trên.
 */
let tokenProvider: (() => Promise<string | null>) | null = null;

export function setTokenProvider(provider: (() => Promise<string | null>) | null): void {
  tokenProvider = provider;
}

/** Token gửi kèm request: của Amplify (Cognito) hoặc của đăng nhập Dev, Demo. */
export async function currentToken(): Promise<string | null> {
  return tokenProvider ? tokenProvider() : memoryAccessToken;
}

/** Không còn refresh token riêng: trả token hiện có (nếu còn) để code khởi động phiên vẫn chạy. */
export async function refreshAccessToken(): Promise<string | null> {
  return currentToken();
}

/** "FullName" → "fullName" để khớp tên trường của form. */
function camel(key: string): string {
  return key.length > 0 ? key[0].toLowerCase() + key.slice(1) : key;
}

/** Đổi thân lỗi ProblemDetails của backend sang ApiError. */
export async function toApiError(response: Response): Promise<ApiError> {
  let problem: any = null;
  try {
    problem = await response.json();
  } catch {
    // Không phải JSON.
  }

  let details: Record<string, string> | undefined;
  if (problem?.errors && typeof problem.errors === 'object') {
    details = {};
    for (const [key, messages] of Object.entries(problem.errors as Record<string, string[]>)) {
      details[camel(key)] = Array.isArray(messages) ? messages.join(' ') : String(messages);
    }
  }

  const message =
    (details && Object.values(details)[0]) ||
    problem?.title ||
    (response.status === 401
      ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'
      : response.status >= 500
        ? 'Máy chủ đang gặp sự cố. Vui lòng thử lại sau.'
        : `Yêu cầu không thành công (mã ${response.status}).`);
  return new ApiError(message, response.status, problem?.code ?? `HTTP_${response.status}`, details ?? problem);
}

/**
 * Gọi API kèm token. Trả về JSON đã đọc (hoặc undefined với 204). Lỗi thì ném ApiError.
 * 401 thì xóa token (đăng nhập lại).
 */
export async function fetchWithAuth<T = unknown>(url: string, options: RequestInit = {}): Promise<T> {
  const headers = new Headers(options.headers || {});
  headers.set('Accept', 'application/json');
  if (options.body && !(options.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  const token = await currentToken();
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  let response: Response;
  try {
    response = await fetch(url, { ...options, headers });
  } catch {
    throw new ApiError(
      'Không thể kết nối đến máy chủ. Vui lòng kiểm tra kết nối mạng và đảm bảo backend đang hoạt động.',
      0,
      'NETWORK_DISCONNECTED'
    );
  }

  if (!response.ok) {
    if (response.status === 401 && token) {
      clearAccessToken();
    }
    const error = await toApiError(response);
    if (error.errorCode === 'ACC_RESTRICTED') {
      notifyAuthListeners({ type: 'RESTRICTED' });
    }
    throw error;
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const text = await response.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** Tiện ích gọi JSON: api('GET', '/api/places'), api('POST', '/api/plans', body). */
export function api<T = unknown>(method: string, url: string, body?: unknown): Promise<T> {
  return fetchWithAuth<T>(url, {
    method,
    body: body === undefined ? undefined : JSON.stringify(body)
  });
}
