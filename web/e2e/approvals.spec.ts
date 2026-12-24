import { expect, test } from "@playwright/test";

import { loginAsAdmin, loginWithPassword, navLink, screenshot, signOut } from "./helpers";
import { loadState } from "./state";

test.describe("Approvals Inbox", () => {
  test("second user changes password, submits requests; admin approves one and rejects one with reason", async ({ page }) => {
    const state = loadState();

    await loginWithPassword(page, state.approverEmail, state.approverInitialPassword);
    await expect(page.getByRole("heading", { name: "Change your password to continue" })).toBeVisible();
    await expect(page.getByText("Password change required")).toBeVisible();

    const passwordDialog = page.getByRole("dialog", { name: "Change password" });
    await expect(passwordDialog).toBeVisible();
    await passwordDialog.getByLabel("Current password").fill(state.approverInitialPassword);
    await passwordDialog.getByLabel("New password").fill(state.approverPassword);
    await passwordDialog.getByRole("button", { name: "Change password" }).click();
    await expect(passwordDialog.getByText("Password changed.")).toBeVisible();
    await passwordDialog.getByRole("button", { name: "Close" }).first().click();
    await expect(page.getByRole("heading", { name: /Welcome/u })).toBeVisible();
    await expect(page.getByText("Password change required")).toBeHidden();
    await signOut(page);

    await loginWithPassword(page, state.approverEmail, state.approverPassword);
    await expect(page.getByRole("heading", { name: /Welcome/u })).toBeVisible();
    await navLink(page, "Approvals Inbox").click();
    await expect(page.getByRole("heading", { name: "Approvals Inbox" })).toBeVisible();

    await page.getByLabel("Title").fill("Site 42 purchase request");
    await page.getByLabel("Amount").fill("1500");
    await page.getByRole("button", { name: "Submit request" }).click();
    await expect(page.getByText(/Request WF-\d{4}-\d{6} submitted/u)).toBeVisible();

    await page.getByLabel("Title").fill("Site 42 rejection request");
    await page.getByLabel("Amount").fill("900");
    await page.getByRole("button", { name: "Submit request" }).click();
    await expect(page.getByText("Site 42 rejection request")).toBeVisible();

    const ownCard = page.locator("div.rounded-lg", { hasText: "Site 42 purchase request" });
    await ownCard.getByRole("button", { name: "Approve", exact: true }).click();
    await expect(page.getByText("The requester cannot act on their own request.")).toBeVisible();
    await signOut(page);

    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);
    await navLink(page, "Approvals Inbox").click();
    await expect(page.getByText("Site 42 purchase request")).toBeVisible();
    await expect(page.getByText("Site 42 rejection request")).toBeVisible();
    await screenshot(page, "approvals-inbox.png");

    const purchaseCard = page.locator("div.rounded-lg", { hasText: "Site 42 purchase request" });
    const purchaseBox = (await purchaseCard.boundingBox())!;
    await page.mouse.move(purchaseBox.x + purchaseBox.width - 40, purchaseBox.y + 24);
    await page.mouse.down();
    await page.mouse.move(purchaseBox.x + purchaseBox.width - 140, purchaseBox.y + 24, { steps: 4 });
    await page.mouse.move(purchaseBox.x + purchaseBox.width - 240, purchaseBox.y + 24, { steps: 6 });
    await page.mouse.up();
    const quickApprove = page.getByRole("button", { name: /Quick approve/u });
    await expect(quickApprove).toBeVisible();
    await quickApprove.click();
    await expect(page.getByText("Site 42 purchase request")).toHaveCount(0);

    const rejectCard = page.locator("div.rounded-lg", { hasText: "Site 42 rejection request" });
    await rejectCard.getByRole("button", { name: "Reject", exact: true }).click();
    const rejectDialog = page.getByRole("dialog", { name: "Reject task" });
    await expect(rejectDialog).toBeVisible();
    await rejectDialog.getByLabel("Reason").fill("Missing quote");
    await rejectDialog.getByRole("button", { name: "Reject task" }).click();
    await expect(page.getByText("Site 42 rejection request")).toHaveCount(0);
  });
});
