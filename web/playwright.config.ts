import { defineConfig } from "@playwright/test";

export default defineConfig({
  testDir: "./e2e",
  globalSetup: "./e2e/global-setup.ts",
  timeout: 90_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [["list"]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? "https://localhost",
    ignoreHTTPSErrors: true,
    viewport: { width: 1440, height: 900 },
    colorScheme: "light",
    browserName: "chromium",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [
    { name: "auth", testMatch: /auth\.spec\.ts/ },
    { name: "approvals", testMatch: /approvals\.spec\.ts/, dependencies: ["auth"] },
    { name: "audit", testMatch: /audit\.spec\.ts/, dependencies: ["approvals"] },
    { name: "phase2", testMatch: /phase2\.spec\.ts/, dependencies: ["audit"] },
    { name: "phase3", testMatch: /phase3\.spec\.ts/, dependencies: ["phase2"] },
    { name: "phase4", testMatch: /phase4\.spec\.ts/, dependencies: ["phase3"] },
    { name: "phase5", testMatch: /phase5\.spec\.ts/, dependencies: ["phase4"] },
  ],
});
