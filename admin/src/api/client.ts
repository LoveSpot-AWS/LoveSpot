// API client dùng chung. Backend trả lỗi dạng ProblemDetails kèm "code" (vd. PLC_NOT_FOUND);
// FE xử lý theo code, không theo câu chữ.

export class ApiError extends Error {
  readonly status: number
  readonly code: string

  constructor(status: number, code: string, message: string) {
    super(message)
    this.status = status
    this.code = code
  }
}

// Nơi lấy token: Cognito (Amplify giữ token, tự làm mới) hoặc token dev giữ trong bộ nhớ (không localStorage).
let tokenProvider: (() => Promise<string | null>) | null = null

export function setTokenProvider(provider: (() => Promise<string | null>) | null) {
  tokenProvider = provider
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  if (init.body && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json')
  }
  const token = tokenProvider ? await tokenProvider() : null
  if (token) {
    headers.set('Authorization', `Bearer ${token}`)
  }

  const response = await fetch(path, { ...init, headers })

  if (!response.ok) {
    let code = `HTTP_${response.status}`
    let message = response.statusText
    try {
      const problem = await response.json()
      code = problem.code ?? code
      // Lỗi kiểm tra dữ liệu: câu báo nằm trong errors (theo trường); lỗi nghiệp vụ: title.
      const firstError = problem.errors ? (Object.values(problem.errors) as string[][]).flat()[0] : undefined
      message = firstError ?? problem.title ?? message
    } catch {
      // Phản hồi không phải JSON.
    }
    throw new ApiError(response.status, code, message)
  }

  if (response.status === 204) {
    return undefined as T
  }
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export type PageResult<T> = {
  items: T[]
  page: number
  pageSize: number
  hasMore: boolean
}
