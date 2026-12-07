import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// base './' keeps asset URLs relative, so the host can serve dist/ from a virtual host folder.
export default defineConfig({
  base: './',
  plugins: [react()],
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    // The page's CSP allows fonts only from 'self', so no asset is inlined as a data: URL.
    assetsInlineLimit: 0,
    // React, React Flow and the editor ship as one chunk that WebView2 loads from disk.
    chunkSizeWarningLimit: 700,
  },
  server: {
    // tokens.css lives in docs/design/ and is imported at the app root.
    fs: { allow: ['..'] },
  },
  test: {
    environment: 'node',
    include: ['src/**/*.test.{ts,tsx}', 'scripts/**/*.test.mjs'],
  },
});
