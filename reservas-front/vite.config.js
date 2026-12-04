import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Detrás del proxy reverso cada front vive en su ruta (VITE_BASE=/app/, /clientes/…); en desarrollo, en /
export default defineConfig({
  base: process.env.VITE_BASE || '/',
  plugins: [react()],
  resolve: { dedupe: ['react', 'react-dom', 'react-router-dom'] },
  server: { port: 5176, fs: { allow: ['..'] } },
})
