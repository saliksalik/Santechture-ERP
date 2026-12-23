import { expect, test } from "@playwright/test";

import { loginAsAdmin, loginWithPassword, navLink, screenshot, signOut } from "./helpers";
import { loadState } from "./state";

test.describe("Phase 2 · Procure-to-Pay, Inventory & GL", () => {
  test("requisition → PO → receipt → three-way match → stock & trial balance through the UI", async ({ page }) => {
    const state = loadState();

    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);
    await navLink(page, "Vendors").click();
    await expect(page.getByRole("heading", { name: "Vendors", exact: true })).toBeVisible();
    await expect(page.getByText("V-1000", { exact: true })).toBeVisible();
    await expect(page.getByText("Etisalat Wholesale Supplies")).toBeVisible();

    await navLink(page, "Requisitions").click();
    await expect(page.getByRole("heading", { name: "Requisitions", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "New requisition" }).click();
    const requisitionDialog = page.getByRole("dialog", { name: "New purchase requisition" });
    await expect(requisitionDialog).toBeVisible();
    await requisitionDialog.getByPlaceholder("e.g. Fiber optics for site upgrade").fill("Site 42 fiber replenishment");
    await requisitionDialog.getByLabel("Line item").selectOption({ label: "ITM-1000 · Fiber Optic Patch Cord SC/APC" });
    await requisitionDialog.getByLabel("Quantity").fill("20");
    await requisitionDialog.getByPlaceholder("e.g. supplier-quote.pdf").fill("supplier-quote.pdf");
    await expect(requisitionDialog.getByText("Total 250.00")).toBeVisible();
    await requisitionDialog.getByRole("button", { name: "Create draft" }).click();
    const requisitionCreated = page.getByText(/Requisition PR-\d{4}-\d{6} created as draft/u);
    await expect(requisitionCreated).toBeVisible();
    const prNo = ((await requisitionCreated.textContent()) ?? "").match(/PR-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(prNo).not.toBe("");

    const prRow = page.locator("tr", { hasText: prNo });
    await prRow.getByRole("button", { name: "Submit", exact: true }).click();
    await expect(page.getByText(new RegExp(`Requisition ${prNo} submitted for approval`, "u"))).toBeVisible();
    await expect(prRow.getByText("Pending", { exact: true })).toBeVisible();
    await screenshot(page, "phase2-requisitions.png");
    await signOut(page);

    await loginWithPassword(page, state.approverEmail, state.approverPassword);
    await expect(page.getByRole("heading", { name: /Welcome/u })).toBeVisible();
    await navLink(page, "Approvals Inbox").click();
    const prTask = page.locator("div.rounded-lg", { hasText: "Site 42 fiber replenishment" });
    await expect(prTask).toBeVisible();
    await prTask.getByRole("button", { name: "Approve", exact: true }).click();
    await expect(page.getByText("Site 42 fiber replenishment")).toHaveCount(0);
    await signOut(page);

    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);
    await navLink(page, "Requisitions").click();
    const approvedPrRow = page.locator("tr", { hasText: prNo });
    await expect(approvedPrRow.getByText("Approved", { exact: true })).toBeVisible();
    await approvedPrRow.getByRole("button", { name: "Create PO" }).click();
    const poDialog = page.getByRole("dialog", { name: `Create purchase order — ${prNo}` });
    await expect(poDialog).toBeVisible();
    await poDialog.getByLabel("Vendor").selectOption({ label: "V-1000 · Etisalat Wholesale Supplies" });
    await poDialog.getByRole("button", { name: "Create PO" }).click();
    const poCreated = page.getByText(/Purchase order PO-\d{4}-\d{6} created as draft/u);
    await expect(poCreated).toBeVisible();
    const poNo = ((await poCreated.textContent()) ?? "").match(/PO-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(poNo).not.toBe("");

    await navLink(page, "Purchase Orders").click();
    await expect(page.getByRole("heading", { name: "Purchase Orders", exact: true })).toBeVisible();
    const draftPoRow = page.locator("tr", { hasText: poNo });
    await draftPoRow.getByRole("button", { name: "Submit", exact: true }).click();
    await expect(page.getByText(new RegExp(`Purchase order ${poNo} is now Pending`, "u"))).toBeVisible();
    await signOut(page);

    await loginWithPassword(page, state.approverEmail, state.approverPassword);
    await navLink(page, "Approvals Inbox").click();
    const poTask = page.locator("div.rounded-lg", { hasText: `PO ${poNo}` });
    await expect(poTask).toBeVisible();
    await poTask.getByRole("button", { name: "Approve", exact: true }).click();
    await expect(page.getByText(`PO ${poNo}`)).toHaveCount(0);
    await signOut(page);

    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);
    await navLink(page, "Purchase Orders").click();
    const approvedPoRow = page.locator("tr", { hasText: poNo });
    await expect(approvedPoRow.getByText("Approved", { exact: true })).toBeVisible();
    await approvedPoRow.getByRole("button", { name: "Pre-audit" }).click();
    const gateDialog = page.getByRole("dialog", { name: `Pre-audit gate — ${poNo}` });
    await expect(gateDialog).toBeVisible();
    await expect(gateDialog.getByText("Current fiscal period is open.")).toBeVisible();
    await expect(gateDialog.getByText(/Available budget/u)).toBeVisible();
    await gateDialog.getByRole("button", { name: "Close" }).last().click();
    await approvedPoRow.getByRole("button", { name: "Confirm" }).click();
    await expect(page.getByText(new RegExp(`Purchase order ${poNo} is now Confirmed`, "u"))).toBeVisible();
    await screenshot(page, "phase2-purchase-orders.png");

    await navLink(page, "Goods Receipts").click();
    await expect(page.getByRole("heading", { name: "Goods Receipts", exact: true })).toBeVisible();
    const receiptCard = page.locator("section", { has: page.getByRole("heading", { name: "Post goods receipt", exact: true }) });
    await receiptCard.getByLabel("Purchase order").selectOption({ label: `${poNo} · Etisalat Wholesale Supplies · USD 250.00` });
    await receiptCard.getByLabel("Store").selectOption({ label: "ST-CENTRAL · Central Store" });
    await receiptCard.getByLabel("Bin").selectOption({ label: "BIN-A1 · Rack A1" });
    await receiptCard.getByPlaceholder(/e\.g\. B-/u).fill("B-PO-01");
    await receiptCard.getByRole("button", { name: "Post goods receipt" }).click();
    await expect(page.getByText(/Goods receipt GRN-\d{4}-\d{6} posted/u)).toBeVisible();

    await navLink(page, "Three-Way Match").click();
    await expect(page.getByRole("heading", { name: "Three-Way Match Workbench" })).toBeVisible();
    const captureCard = page.locator("section", { has: page.getByRole("heading", { name: "Capture vendor invoice", exact: true }) });
    await captureCard.getByLabel("Purchase order").selectOption({ label: `${poNo} · Etisalat Wholesale Supplies · Received` });
    await captureCard.getByLabel("Vendor invoice number").fill("VINV-9001");
    await captureCard.getByRole("button", { name: /VAT 15%/u }).click();
    await captureCard.getByRole("button", { name: "Capture & run three-way match" }).click();
    await expect(page.getByText(/matched clean/u)).toBeVisible();
    await screenshot(page, "phase2-three-way-match.png");

    await navLink(page, "Stock On-hand").click();
    await expect(page.getByRole("heading", { name: "Stock On-hand" })).toBeVisible();
    const stockRow = page.locator("tr", { hasText: "B-PO-01" });
    await expect(stockRow).toContainText("ITM-1000");
    await expect(stockRow).toContainText("Unrestricted");
    await expect(stockRow).toContainText("20");
    await expect(stockRow).toContainText("250.00");
    await screenshot(page, "phase2-stock-onhand.png");

    await navLink(page, "Finance Overview").click();
    await expect(page.getByRole("heading", { name: "Finance Overview" })).toBeVisible();
    await expect(page.getByText("Balanced", { exact: true }).first()).toBeVisible();
    await expect(page.getByText("Reconciled")).toBeVisible();
    await screenshot(page, "phase2-finance-overview.png");

    await navLink(page, "Stock Ledger").click();
    await expect(page.getByRole("heading", { name: "Stock Ledger" })).toBeVisible();
    const ledgerRow = page.locator("tr", { hasText: "B-PO-01" });
    await expect(ledgerRow).toContainText("GRN");
    await expect(ledgerRow).toContainText("+20");
  });
});
