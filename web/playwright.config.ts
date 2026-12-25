import { defineConfig } from '@playwright/test'

// The page in a real browser, with a made-up program behind it (tests/program.ts): no SOLIDWORKS, vault or settings.
// Uses the browser that is already there: Edge on Windows, Chrome on GitHub's runners. Nothing is downloaded.
const port = 5197

export default defineConfig({
  testDir: 'tests',
  fullyParallel: true,
  forbidOnly: Boolean(process.env.CI),
  workers: 4,
  timeout: 20_000,
  expect: { timeout: 4_000 },
  use: { baseURL: `http://localhost:${port}`, channel: process.env.CI ? 'chrome' : 'msedge', viewport: { width: 1440, height: 900 } },
  webServer: { command: `npm run dev -- --port ${port} --strictPort`, port, reuseExistingServer: false },
})
