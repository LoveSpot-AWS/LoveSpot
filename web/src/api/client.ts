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

// Access token giữ trong bộ nhớ (không localStorage). Refresh token sẽ nằm trong cookie HttpOnly
// khi module Accounts có luồng đăng nhập thật.
let accessToken: string | null = null

export function setAccessToken(token: string | null) {
  accessToken = token
}

export function getAccessToken() {
  return accessToken
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  if (init.body && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json')
  }
  if (accessToken) {
    headers.set('Authorization', `Bearer ${accessToken}`)
  }

  const response = await fetch(path, { ...init, headers, credentials: 'include' })

  if (!response.ok) {
    let code = `HTTP_${response.status}`
    let message = response.statusText
    try {
      const problem = await response.json()
      code = problem.code ?? code
      message = problem.title ?? message
    } catch {
      // Phản hồi không phải JSON.
    }
    throw new ApiError(response.status, code, message)
  }

  if (response.status === 204) {
    return undefined as T
  }
  return (await response.json()) as T
}

export type PageResult<T> = {
  items: T[]
  page: number
  pageSize: number
  hasMore: boolean
}
