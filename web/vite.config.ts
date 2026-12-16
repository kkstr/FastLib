import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Dev: `npm run dev` serves the UI and forwards /api to the .NET app (Development profile, port 5136).
// Build: output goes to dist/, which the .NET app embeds as wwwroot.
export default defineConfig({
  plugins: [react()],
  // three.js makes one ~700 kB chunk; fine for a page served from the local exe.
  build: { chunkSizeWarningLimit: 1500 },
  server: {
    proxy: {
      '/api': 'http://127.0.0.1:5136',
    },
  },
})
