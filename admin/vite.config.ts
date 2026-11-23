import { readFileSync } from 'node:fs'
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

const apiProxy = {
  '/api': { target: 'http://localhost:5080', changeOrigin: true },
  '/hubs': { target: 'http://localhost:5080', ws: true, changeOrigin: true },
}

/**
 * CSP của staging đọc từ deploy/Caddyfile (web quản trị nằm cùng site, dưới /admin), để e2e chạy với đúng chính sách thật.
 * Placeholder biến môi trường của Caddy ({$MEDIA_BASE_URL}, {$MEDIA_UPLOAD_ORIGIN}) để trống khi chạy local: kho ảnh giả cùng origin.
 */
function stagingCsp(): string | undefined {
  try {
    const caddy = readFileSync(new URL('../deploy/Caddyfile', import.meta.url), 'utf8')
    return /Content-Security-Policy(?:-Report-Only)?\s+"([^"]+)"/.exec(caddy)?.[1]?.replace(/\{\$[A-Z_]+\}/g, '').replace(/ {2,}/g, ' ')
  } catch {
    return undefined
  }
}

const csp = stagingCsp()

// Phục vụ dưới /admin (Caddy chuyển /admin* sang image admin). Chạy local: http://localhost:5173/admin/.
// Preview (bản build, cho e2e): http://localhost:4175/admin/, có header CSP như staging.
export default defineConfig({
  base: '/admin/',
  plugins: [react()],
  server: {
    port: 5173,
    proxy: apiProxy,
  },
  preview: {
    port: 4175,
    strictPort: true,
    proxy: apiProxy,
    headers: csp ? { 'Content-Security-Policy': csp } : {},
  },
})
