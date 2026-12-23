import { request } from "@playwright/test";

export default async function globalSetup() {
  const baseURL = process.env.E2E_BASE_URL ?? "https://localhost";
  const context = await request.newContext({ baseURL, ignoreHTTPSErrors: true });
  try {
    await context.post("/api/v1/auth/refresh", { data: {} }).catch(() => undefined);
    // Warm the API (EF model build + Argon2 JIT) so the first browser login on a cold stack is not penalized.
    for (let attempt = 0; attempt < 4; attempt++) {
      const startedAt = Date.now();
      await context
        .post("/api/v1/auth/login", { data: { email: "warmup@invalid.local", password: "Warmup#Password2026" } })
        .catch(() => undefined);
      if (Date.now() - startedAt < 1500) {
        break;
      }
    }
  } finally {
    await context.dispose();
  }
}
