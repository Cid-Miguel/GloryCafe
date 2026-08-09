/// <reference types="vitest/config" />
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  test: {
    // jsdom, not node: the cart persists through zustand's localStorage
    // middleware, and its expiry-on-rehydrate is one of the things worth
    // testing. Without a DOM the store under test is not the store that
    // ships.
    environment: 'jsdom',
    globals: true,
    include: ['src/**/*.test.ts', 'src/**/*.test.tsx'],
  },
})
