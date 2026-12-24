import { expect, test } from "@playwright/test";

import { loginWithPassword, navLink, screenshot, signOut } from "./helpers";
import { saveState } from "./state";
import { totp } from "./totp";

const adminEmail = "admin@santechture.local";
const adminPassword = "Santechture#Admin2026";
const roleName = "Finance Approver";
const approverEmail = "approver@santechture.local";
const approverInitialPassword = "Approver#Initial2026";
const approverPassword = "Approver#Updated2026";

test.describe("01 · Login + MFA", () => {
  test("wrong password shows a generic error", async ({ page }) => {
    await loginWithPassword(page, adminEmail, "Wrong#Password2026");

    await expect(page.getByText("Invalid email or password.")).toBeVisible();
    await expect(page).toHaveURL(/\/login$/u);
  });

  test("dark mode toggle switches theme and persists", async ({ page }) => {
    await page.goto("/login");
    const html = page.locator("html");
    await expect(html).not.toHaveClass(/dark/u);

    await page.getByRole("button", { name: "Dark mode" }).click();
    await expect(html).toHaveClass(/dark/u);
    await expect(page.getByRole("button", { name: "Light mode" })).toBeVisible();

    await page.reload();
    await expect(html).toHaveClass(/dark/u);

    await page.getByRole("button", { name: "Light mode" }).click();
    await expect(html).not.toHaveClass(/dark/u);
  });

  test("admin enrolls TOTP, creates role and user, and signs in with MFA challenge", async ({ page }) => {
    await loginWithPassword(page, adminEmail, adminPassword);
    await expect(page.getByRole("heading", { name: "Set up multi-factor authentication" })).toBeVisible();
    const enrollDialog = page.getByRole("dialog", { name: "Set up authenticator app" });
    await expect(enrollDialog).toBeVisible();
    await screenshot(page, "mfa-setup-required.png");
    const secretElement = page.getByTestId("mfa-secret");
    await expect(secretElement).toBeVisible();
    const secret = (await secretElement.textContent())?.trim() ?? "";
    expect(secret.length).toBeGreaterThanOrEqual(16);

    await enrollDialog.getByPlaceholder("123456").fill(totp(secret));
    await enrollDialog.getByRole("button", { name: "Confirm code" }).click();

    const recoveryDialog = page.getByRole("dialog", { name: "Save your recovery codes" });
    await expect(recoveryDialog).toBeVisible();
    await expect(page.getByTestId("recovery-codes").locator("span")).toHaveCount(8);
    await recoveryDialog.getByRole("button", { name: "Done" }).click();
    await expect(page.getByRole("button", { name: "Set up authenticator" })).toBeHidden();
    await expect(page.getByRole("heading", { name: /Welcome, System Administrator/u })).toBeVisible();
    await expect(page.locator('svg[aria-label="Audit events per day over the last 14 days"]')).toBeVisible();
    await screenshot(page, "dashboard.png");

    await navLink(page, "Workflow Definitions").click();
    await expect(page.getByRole("heading", { name: "Workflow Definitions Monitor" })).toBeVisible();
    await expect(page.getByText("sample-document")).toBeVisible();
    await expect(page.getByText("Approver sign-off")).toBeVisible();

    await navLink(page, "Sessions Monitor").click();
    await expect(page.getByRole("heading", { name: "Sessions Monitor" })).toBeVisible();
    await expect(page.getByText("This session")).toBeVisible();
    await expect(page.getByText(adminEmail).first()).toBeVisible();

    await navLink(page, "Roles & Permissions").click();
    await expect(page.getByRole("heading", { name: "Roles & Permissions" })).toBeVisible();
    const newRoleCard = page.locator("section", { has: page.getByRole("heading", { name: "New role", exact: true }) });
    await newRoleCard.getByLabel("Role name").fill(roleName);
    await newRoleCard.getByLabel("Description").fill("Phase 1 approver role");
    await newRoleCard.locator("label", { hasText: "workflow.task.read" }).locator("input").check();
    await newRoleCard.locator("label", { hasText: "workflow.task.act" }).locator("input").check();
    await newRoleCard.locator("label", { hasText: "trace.override.request" }).locator("input").check();
    await newRoleCard.locator("label", { hasText: "trace.unit.read" }).locator("input").check();
    await newRoleCard.getByRole("button", { name: "Create role" }).click();

    const stepUpDialog = page.getByRole("dialog", { name: "Confirm with authenticator" });
    await expect(stepUpDialog).toBeVisible();
    await stepUpDialog.getByPlaceholder("123456").fill(totp(secret));
    await stepUpDialog.getByRole("button", { name: "Verify" }).click();
    await expect(page.getByText(/Role Finance Approver created with 4 permission/u)).toBeVisible();

    await navLink(page, "Users").click();
    await expect(page.getByRole("heading", { name: "Users", exact: true })).toBeVisible();
    const newUserCard = page.locator("section", { has: page.getByRole("heading", { name: "New user", exact: true }) });
    await newUserCard.getByLabel("Email").fill(approverEmail);
    await newUserCard.getByLabel("Full name").fill("Second Approver");
    await newUserCard.getByLabel("Initial password").fill(approverInitialPassword);
    await expect(newUserCard.getByText("Administrator", { exact: true })).toBeVisible();
    await newUserCard.locator("label", { hasText: roleName }).locator("input").check();
    await newUserCard.getByRole("button", { name: "Create user" }).click();
    await expect(page.getByText(new RegExp(`User ${approverEmail.replace(".", "\\.")} created`, "u"))).toBeVisible();

    await signOut(page);

    await loginWithPassword(page, adminEmail, adminPassword);
    const mfaDialog = page.getByRole("dialog", { name: "Two-factor verification" });
    await expect(mfaDialog).toBeVisible();
    await screenshot(page, "login-mfa.png");
    await mfaDialog.getByPlaceholder("123456").fill(totp(secret));
    await mfaDialog.getByRole("button", { name: "Verify" }).click();
    await expect(page.getByRole("heading", { name: /Welcome, System Administrator/u })).toBeVisible();

    saveState({
      adminEmail,
      adminPassword,
      adminSecret: secret,
      roleName,
      approverEmail,
      approverInitialPassword,
      approverPassword,
    });
  });
});
