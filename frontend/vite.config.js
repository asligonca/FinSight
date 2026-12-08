import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// The backend has no CORS config, so the dev server proxies /api to it.
// Override the target with VITE_API_TARGET if the backend is not on 8080.
const target = process.env.VITE_API_TARGET || 'http://localhost:8080'

export default defineConfig({
  plugins: [react()],
  server: { port: 5173, proxy: { '/api': { target, changeOrigin: true } } },
  preview: { port: 5173, proxy: { '/api': { target, changeOrigin: true } } },
})
