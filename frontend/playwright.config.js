// Uçtan uca testler: gerçek C# backend + gerçek PostgreSQL + Vite frontend + SMTP yakalayıcı.
// Çalıştırma: `npm run test:e2e` (PostgreSQL localhost:5432'de açık olmalı, bkz. e2e/support/env.mjs).
import { defineConfig, devices } from '@playwright/test'
import { apiUrl, ports, sinkUrl, webUrl } from './e2e/support/env.mjs'

export default defineConfig({
  testDir: './e2e/tests',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 60_000,
  reporter: [['list']],
  use: {
    baseURL: webUrl,
    trace: 'off',
    locale: 'tr-TR',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      command: 'node e2e/support/smtp-sink.mjs',
      url: `${sinkUrl}/health`,
      reuseExistingServer: false,
      timeout: 15_000,
    },
    {
      command: 'node e2e/support/start-api.mjs',
      url: `${apiUrl}/api/health`,
      reuseExistingServer: false,
      timeout: 240_000,
      stdout: 'ignore',
      stderr: 'pipe',
    },
    {
      command: `npx vite --port ${ports.web} --strictPort`,
      url: webUrl,
      reuseExistingServer: false,
      timeout: 60_000,
      env: { VITE_API_TARGET: apiUrl },
    },
  ],
})
