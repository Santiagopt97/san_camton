import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  // Detrás del proxy cada front sirve sus archivos bajo /a/<front>/ (los 5 generan /assets/ y chocarían); en desarrollo, /
  base: process.env.ASSETS_BASE ?? '/',
  resolve: { dedupe: ['react', 'react-dom', 'react-router-dom'] },
  server: { port: 5176, fs: { allow: ['..'] } },
})
