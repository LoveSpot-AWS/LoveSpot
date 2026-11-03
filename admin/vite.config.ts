import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Khi chạy local, /api và /hubs được chuyển sang backend ở cổng 5080.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5080',
      '/hubs': { target: 'http://localhost:5080', ws: true },
    },
  },
})
