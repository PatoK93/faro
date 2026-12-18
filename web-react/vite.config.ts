import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// Unit and component tests run in jsdom; the real browser is Playwright (e2e/). / Las pruebas unitarias y de componentes corren en jsdom; el navegador real es Playwright (e2e/).
export default defineConfig({
  plugins: [react()],
  build: { outDir: 'dist', sourcemap: false, target: 'es2022' },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
  },
});
