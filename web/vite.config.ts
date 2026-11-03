import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Web người dùng chạy cổng 5174 (web quản trị dùng 5173). /api và /hubs chuyển sang backend.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/api': 'http://localhost:5080',
      '/hubs': { target: 'http://localhost:5080', ws: true },
    },
  },
})
