import fs from "node:fs";
import path from "node:path";
import { expect, type Locator, type Page } from "@playwright/test";

import { totp } from "./totp";

const screenshotsDir = path.resolve("..", "docs", "screenshots");

export async function screenshot(page: Page, name: string) {
  fs.mkdirSync(screenshotsDir, { recursive: true });
  await page.screenshot({ path: path.join(screenshotsDir, name), fullPage: true });
}

export async function loginWithPassword(page: Page, email: string, password: string) {
  await page.goto("/login");
  await page.getByLabel("Email Address", { exact: true }).fill(email);
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
}

export async function loginAsAdmin(page: Page, email: string, password: string, secret: string) {
  await loginWithPassword(page, email, password);
  const dialog = page.getByRole("dialog", { name: "Two-factor verification" });
  await expect(dialog).toBeVisible();
  await dialog.getByPlaceholder("123456").fill(totp(secret));
  await dialog.getByRole("button", { name: "Verify" }).click();
  await expect(page.getByRole("heading", { name: /Welcome/u })).toBeVisible();
}

export function navLink(page: Page, name: string) {
  return page.getByRole("navigation").getByRole("link", { name, exact: true });
}

export async function selectByText(select: Locator, text: string) {
  let value = "";
  await expect
    .poll(
      async () => {
        const options = await select.evaluate((element) =>
          Array.from((element as HTMLSelectElement).options).map((option) => ({ value: option.value, label: option.textContent ?? "" })),
        );
        value = options.find((option) => option.label.includes(text))?.value ?? "";
        return value;
      },
      { message: `option containing "${text}"`, timeout: 10_000 },
    )
    .not.toBe("");
  await select.selectOption(value);
}

export async function signOut(page: Page) {
  await page.getByRole("button", { name: "Sign out" }).click();
  await expect(page).toHaveURL(/\/login$/u);
}
