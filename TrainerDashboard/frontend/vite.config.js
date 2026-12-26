import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
  ],
  build: {
    // The Express deployment rewrites cross-chunk exports in public/*.js
    // as CommonJS. Keep the dashboard entry self-contained in production.
    rolldownOptions: {
      output: { codeSplitting: false },
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.DASHBOARD_PROXY_TARGET || 'http://localhost:3000',
        changeOrigin: true,
      },
      '/health': {
        target: process.env.DASHBOARD_PROXY_TARGET || 'http://localhost:3000',
        changeOrigin: true,
      },
    },
  },
});
