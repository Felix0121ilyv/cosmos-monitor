import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// La API corre solo en 127.0.0.1:5080. En desarrollo, Vite reenvía /api y /hubs a ella
// para que todo sea el mismo origen y la cookie de sesión (SameSite=Strict) funcione.
const api = 'http://127.0.0.1:5080'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    proxy: {
      '/api': { target: api, changeOrigin: false },
      '/hubs': { target: api, ws: true, changeOrigin: false },
      '/health': { target: api },
    },
  },
  build: {
    // El frontend compilado lo sirve la propia API desde wwwroot.
    outDir: '../src/CosmosMonitor.Api/wwwroot',
    emptyOutDir: true,
    // App local de una sola página: un paquete de ~1 MB (290 KB comprimido) es aceptable.
    chunkSizeWarningLimit: 1200,
  },
})
