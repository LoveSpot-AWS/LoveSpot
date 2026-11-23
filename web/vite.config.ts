import { readFileSync } from 'node:fs';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

const apiProxy = {
  '/api': { target: 'http://localhost:5080', changeOrigin: true },
  '/hubs': { target: 'http://localhost:5080', ws: true, changeOrigin: true }
};

/**
 * Chuỗi Content-Security-Policy của staging, đọc từ deploy/Caddyfile để e2e chạy với đúng chính sách thật.
 * Bản preview gửi dạng chặn thật (không phải Report-Only) để vi phạm hiện rõ trong console và e2e bắt được.
 */
function stagingCsp(): string | undefined {
  try {
    const caddy = readFileSync(new URL('../deploy/Caddyfile', import.meta.url), 'utf8');
    // Placeholder biến môi trường của Caddy ({$MEDIA_BASE_URL}, {$MEDIA_UPLOAD_ORIGIN}) để trống khi chạy local (kho ảnh giả cùng origin).
    return /Content-Security-Policy(?:-Report-Only)?\s+"([^"]+)"/.exec(caddy)?.[1]?.replace(/\{\$[A-Z_]+\}/g, '').replace(/ {2,}/g, ' ');
  } catch {
    return undefined;
  }
}

const csp = stagingCsp();

// Chạy local: web ở cổng 5174, API LoveSpot ở 5080 (/api và SignalR /hubs chuyển sang backend).
// Preview (bản build, dùng cho e2e Playwright): cổng 4174, có header CSP như staging.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5174,
    host: true,
    proxy: apiProxy
  },
  preview: {
    port: 4174,
    strictPort: true,
    proxy: apiProxy,
    headers: csp ? { 'Content-Security-Policy': csp } : {}
  }
});
