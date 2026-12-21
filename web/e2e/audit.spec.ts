import { expect, test } from "@playwright/test";

import { loginAsAdmin, navLink, screenshot } from "./helpers";
import { loadState } from "./state";

test.describe("Audit Explorer", () => {
  test("filters audit events, shows before/after detail and verifies the hash chain", async ({ page }) => {
    const state = loadState();
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    await navLink(page, "Audit Explorer").click();
    await expect(page.getByRole("heading", { name: "Audit Explorer" })).toBeVisible();

    await page.getByLabel("Action").fill("role.created");
    await page.getByRole("button", { name: "Apply filters" }).click();
    const firstRoleEvent = page.getByRole("cell", { name: "role.created", exact: true }).first();
    await expect(firstRoleEvent).toBeVisible();
    await firstRoleEvent.click();

    const detail = page.getByRole("dialog", { name: /role\.created/u });
    await expect(detail).toBeVisible();
    await expect(detail.getByText("After", { exact: true })).toBeVisible();
    await expect(detail.getByText("Event hash", { exact: true })).toBeVisible();
    await expect(detail.getByText("Previous hash", { exact: true })).toBeVisible();
    await detail.getByRole("button", { name: "Close" }).first().click();

    await page.getByRole("button", { name: "Reset" }).click();
    await page.getByRole("button", { name: "Verify chain" }).click();
    await expect(page.getByText("Chain verified")).toBeVisible();
    await expect(page.getByText(/last #\d+ · head [0-9a-f]{24}/u)).toBeVisible();
    await screenshot(page, "audit-verified.png");
  });
});
