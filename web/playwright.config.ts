import { defineConfig, devices } from '@playwright/test';

/**
 * E2E web người dùng. Mặc định chạy local: Playwright tự bật API (Development, database dev, đăng nhập /api/dev/token) và bản
 * build của web qua `vite preview` (có header CSP lấy từ deploy/Caddyfile). Chạy: `npm run e2e`.
 *
 * Web quản trị (admin/) chạy cùng lúc qua `vite preview` ở http://localhost:4175/admin/ (cùng API).
 *
 * Chạy với staging: E2E_BASE_URL=https://<staging> DEMO_ACCESS_CODE=<mã> npm run e2e — không bật server local; mã truy cập Demo
 * chỉ lấy từ biến môi trường, không ghi vào code.
 */
const external = process.env.E2E_BASE_URL;

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL: external ?? 'http://localhost:4174',
    locale: 'vi-VN',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure'
  },
  projects: [
    // @mobile: chạy cả desktop và điện thoại. @mobile-only: chỉ điện thoại.
    { name: 'desktop', use: { ...devices['Desktop Chrome'] }, grepInvert: /@mobile-only/ },
    { name: 'mobile', use: { ...devices['Pixel 7'] }, grep: /@mobile/ }
  ],
  webServer: external
    ? undefined
    : [
        {
          command: 'dotnet run --project ../backend/src/Lovespot.Api --launch-profile http',
          url: 'http://localhost:5080/health',
          reuseExistingServer: true,
          timeout: 180_000
        },
        {
          command: 'npm run build && npx vite preview',
          url: 'http://localhost:4174',
          reuseExistingServer: false,
          timeout: 180_000
        },
        {
          // Web quản trị (admin/, base /admin/): e2e admin-*.spec.ts.
          command: 'npm run build && npx vite preview',
          cwd: '../admin',
          url: 'http://localhost:4175/admin/',
          reuseExistingServer: false,
          timeout: 180_000
        }
      ]
});
