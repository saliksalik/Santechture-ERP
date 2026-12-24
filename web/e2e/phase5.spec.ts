import { expect, test } from "@playwright/test";

import { loginAsAdmin, navLink, screenshot, selectByText } from "./helpers";
import { loadState } from "./state";

test.describe("Phase 5 · Order-to-Cash, Fixed Assets & Reporting", () => {
  test("credit hold and release, dispatch, invoice, collections, complaints, fixed assets and dashboards through the UI", async ({ page }) => {
    test.setTimeout(240_000);
    const state = loadState();
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    // Customers, price lists and exposure
    await navLink(page, "Customers & Pricing").click();
    await expect(page.getByRole("heading", { name: "Customers & Price Lists", exact: true })).toBeVisible();
    const customersCard = page.locator("section", { has: page.getByRole("heading", { name: "Customers", exact: true }) });
    await expect(customersCard.locator("tr", { hasText: "CUST-1001" })).toBeVisible();
    await expect(customersCard.locator("tr", { hasText: "CUST-1002" })).toBeVisible();
    await expect(customersCard.locator("tr", { hasText: "CUST-1003" })).toBeVisible();
    const pricesCard = page.locator("section", { has: page.getByRole("heading", { name: "Price lists", exact: true }) });
    const desertPriceRow = pricesCard.locator("tr", { hasText: "CUST-1002" }).filter({ hasText: "ITM-2000" });
    await expect(desertPriceRow).toContainText("640.00");

    await customersCard.locator("tr", { hasText: "CUST-1002" }).getByRole("button", { name: "Exposure", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Exposure & statement — Desert Site Contractors", exact: true })).toBeVisible();
    await expect(page.getByText("8,000.00").first()).toBeVisible();
    await customersCard.locator("tr", { hasText: "CUST-1002" }).getByRole("button", { name: "Hide", exact: true }).click();

    await page.getByRole("button", { name: "New customer", exact: true }).click();
    const customerDialog = page.getByRole("dialog", { name: "New customer" });
    await expect(customerDialog).toBeVisible();
    await customerDialog.getByLabel("Code", { exact: true }).fill("CUST-1004");
    await customerDialog.getByLabel("Name", { exact: true }).fill("E2E Marine Logistics");
    await customerDialog.getByLabel("Contact person", { exact: true }).fill("Omar Haddad");
    await customerDialog.getByLabel("Credit limit", { exact: true }).fill("5000");
    await customerDialog.getByLabel("Terms (days)", { exact: true }).fill("30");
    await customerDialog.getByRole("button", { name: "Create customer", exact: true }).click();
    await expect(page.getByText("Customer CUST-1004 created.", { exact: true })).toBeVisible();
    await expect(customersCard.locator("tr", { hasText: "CUST-1004" })).toBeVisible();

    await page.getByRole("button", { name: "Upsert price", exact: true }).click();
    const priceDialog = page.getByRole("dialog", { name: "Upsert price list entry" });
    await expect(priceDialog).toBeVisible();
    await selectByText(priceDialog.getByLabel("Customer", { exact: true }), "CUST-1004");
    await selectByText(priceDialog.getByLabel("Item", { exact: true }), "ITM-7000");
    await priceDialog.getByLabel("Unit price", { exact: true }).fill("1500");
    await priceDialog.getByRole("button", { name: "Save price", exact: true }).click();
    await expect(page.getByText("Price saved: CUST-1004 · ITM-7000 at 1,500.00.", { exact: true })).toBeVisible();
    await screenshot(page, "phase5-customers.png");

    // Quotation uses the active price list; conversion hits the credit limit and finance releases it
    await navLink(page, "Quotations & Orders").click();
    await expect(page.getByRole("heading", { name: "Quotations & Orders", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "New quotation", exact: true }).click();
    const quotationDialog = page.getByRole("dialog", { name: "New quotation" });
    await expect(quotationDialog).toBeVisible();
    await selectByText(quotationDialog.getByLabel("Quotation customer", { exact: true }), "CUST-1002");
    await selectByText(quotationDialog.getByLabel("Line 1 item", { exact: true }), "ITM-2000");
    await quotationDialog.getByLabel("Line 1 quantity", { exact: true }).fill("13");
    await quotationDialog.getByLabel("Notes", { exact: true }).fill("Phase 5 E2E site expansion quotation");
    await quotationDialog.getByRole("button", { name: "Create quotation", exact: true }).click();
    const quotationCreated = page.getByText(/Quotation QTN-\d{4}-\d{6} created \(8,320\.00\)\./u);
    await expect(quotationCreated).toBeVisible();
    const qtnNo = ((await quotationCreated.textContent()) ?? "").match(/QTN-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(qtnNo).not.toBe("");

    const quotationsCard = page.locator("section", { has: page.getByRole("heading", { name: "Quotations", exact: true }) });
    await quotationsCard.locator("tr", { hasText: qtnNo }).getByRole("button", { name: "Convert to order", exact: true }).click();
    const convertDialog = page.getByRole("dialog", { name: `Convert ${qtnNo}` });
    await expect(convertDialog).toBeVisible();
    await convertDialog.getByLabel("Notes", { exact: true }).fill("E2E order from accepted quotation");
    await convertDialog.getByRole("button", { name: "Convert to order", exact: true }).click();
    const holdMessage = page.getByText(/Order SO-\d{4}-\d{6} created on credit hold: Credit limit exceeded/u);
    await expect(holdMessage).toBeVisible();
    const soNo = ((await holdMessage.textContent()) ?? "").match(/SO-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(soNo).not.toBe("");

    const ordersCard = page.locator("section", { has: page.getByRole("heading", { name: "Sales orders", exact: true }) });
    const orderRow = ordersCard.locator("tr", { hasText: soNo });
    await expect(orderRow).toContainText("Credit Hold");
    await orderRow.getByRole("button", { name: "Release credit", exact: true }).click();
    const releaseDialog = page.getByRole("dialog", { name: `Release credit hold — ${soNo}` });
    await expect(releaseDialog).toBeVisible();
    await releaseDialog.getByLabel("Release notes", { exact: true }).fill("Finance approved strategic override");
    await releaseDialog.getByRole("button", { name: "Release order", exact: true }).click();
    await expect(page.getByText(`Order ${soNo} released and confirmed.`, { exact: true })).toBeVisible();
    await expect(orderRow).toContainText("Confirmed");
    await orderRow.getByRole("button", { name: "Lines", exact: true }).click();
    await expect(ordersCard.locator("tr", { hasText: "ITM-2000" }).last()).toBeVisible();
    await screenshot(page, "phase5-orders.png");

    // Dispatch from the central store (FIFO) and post the invoice with VAT and WHT
    await navLink(page, "Deliveries & Invoices").click();
    await expect(page.getByRole("heading", { name: "Deliveries & Invoices", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "New delivery", exact: true }).click();
    const deliveryDialog = page.getByRole("dialog", { name: "New delivery note" });
    await expect(deliveryDialog).toBeVisible();
    await selectByText(deliveryDialog.getByLabel("Sales order", { exact: true }), soNo);
    await selectByText(deliveryDialog.getByLabel("Store", { exact: true }), "ST-CENTRAL");
    await deliveryDialog.getByLabel("Carrier", { exact: true }).fill("Suntech Logistics");
    await deliveryDialog.getByLabel("Tracking no", { exact: true }).fill("TRK-E2E-5001");
    await deliveryDialog.getByRole("button", { name: "Dispatch delivery", exact: true }).click();
    const deliveryMessage = page.getByText(/Delivery DN-\d{4}-\d{6} dispatched from ST-CENTRAL/u);
    await expect(deliveryMessage).toBeVisible();
    const dnNo = ((await deliveryMessage.textContent()) ?? "").match(/DN-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(dnNo).not.toBe("");

    await page.getByRole("button", { name: "New invoice", exact: true }).click();
    const invoiceDialog = page.getByRole("dialog", { name: "New sales invoice" });
    await expect(invoiceDialog).toBeVisible();
    await selectByText(invoiceDialog.getByLabel("Delivery note", { exact: true }), dnNo);
    await invoiceDialog.getByRole("button", { name: "Post invoice", exact: true }).click();
    const invoiceMessage = page.getByText(/Invoice SINV-\d{4}-\d{6} posted for 9,484\.80/u);
    await expect(invoiceMessage).toBeVisible();
    const sinvNo = ((await invoiceMessage.textContent()) ?? "").match(/SINV-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(sinvNo).not.toBe("");
    const invoicesCard = page.locator("section", { has: page.getByRole("heading", { name: "Sales invoices", exact: true }) });
    const invoiceRow = invoicesCard.locator("tr", { hasText: sinvNo });
    await expect(invoiceRow).toContainText("9,484.80");
    await expect(invoiceRow).toContainText("1,248.00");
    await expect(invoiceRow).toContainText("83.20");
    await screenshot(page, "phase5-fulfilment.png");

    // Collections: AR ageing, partial then final receipt, complaint log and resolution
    await navLink(page, "Collections & AR").click();
    await expect(page.getByRole("heading", { name: "Collections & AR", exact: true })).toBeVisible();
    const ageingCard = page.locator("section", { has: page.getByRole("heading", { name: "AR ageing", exact: true }) });
    await expect(ageingCard.locator("tr", { hasText: "CUST-1002" })).toContainText("9,484.80");

    await page.getByRole("button", { name: "New receipt", exact: true }).click();
    const partialReceiptDialog = page.getByRole("dialog", { name: "New customer receipt" });
    await expect(partialReceiptDialog).toBeVisible();
    await selectByText(partialReceiptDialog.getByLabel("Receipt customer", { exact: true }), "CUST-1002");
    await partialReceiptDialog.getByLabel("Receipt amount", { exact: true }).fill("5000");
    await partialReceiptDialog.getByLabel("Receipt method", { exact: true }).selectOption("bank_transfer");
    await partialReceiptDialog.getByLabel("Reference", { exact: true }).fill("TT-E2E-1");
    await partialReceiptDialog.getByRole("button", { name: "Record receipt", exact: true }).click();
    await expect(page.getByText(/Receipt RCPT-\d{4}-\d{6} recorded for 5,000\.00 — allocated 5,000\.00, unallocated 0\.00\./u)).toBeVisible();
    await expect(ageingCard.locator("tr", { hasText: "CUST-1002" })).toContainText("4,484.80");

    await page.getByRole("button", { name: "New receipt", exact: true }).click();
    const finalReceiptDialog = page.getByRole("dialog", { name: "New customer receipt" });
    await expect(finalReceiptDialog).toBeVisible();
    await selectByText(finalReceiptDialog.getByLabel("Receipt customer", { exact: true }), "CUST-1002");
    await finalReceiptDialog.getByLabel("Receipt amount", { exact: true }).fill("4484.8");
    await finalReceiptDialog.getByLabel("Reference", { exact: true }).fill("TT-E2E-2");
    await finalReceiptDialog.getByRole("button", { name: "Record receipt", exact: true }).click();
    await expect(page.getByText(/Receipt RCPT-\d{4}-\d{6} recorded for 4,484\.80 — allocated 4,484\.80, unallocated 0\.00\./u)).toBeVisible();
    await expect(ageingCard.getByText("No outstanding receivables — all invoices settled.", { exact: true })).toBeVisible();

    await page.getByRole("button", { name: "Log complaint", exact: true }).click();
    const complaintDialog = page.getByRole("dialog", { name: "Log customer complaint" });
    await expect(complaintDialog).toBeVisible();
    await selectByText(complaintDialog.getByLabel("Complaint customer", { exact: true }), "CUST-1002");
    await selectByText(complaintDialog.getByLabel("Complaint order", { exact: true }), soNo);
    await complaintDialog.getByLabel("Batch no (optional)", { exact: true }).fill("OPENING-P3-PROD");
    await complaintDialog.getByLabel("Complaint severity", { exact: true }).selectOption("high");
    await complaintDialog.getByLabel("Description", { exact: true }).fill("Antenna connector pin bent on arrival");
    await complaintDialog.getByRole("button", { name: "Log complaint", exact: true }).click();
    const complaintCreated = page.getByText(/Complaint CMP-\d{4}-\d{6} logged \(High\)\./u);
    await expect(complaintCreated).toBeVisible();
    const cmpNo = ((await complaintCreated.textContent()) ?? "").match(/CMP-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(cmpNo).not.toBe("");

    const complaintsCard = page.locator("section", { has: page.getByRole("heading", { name: "Customer complaints", exact: true }) });
    const complaintRow = complaintsCard.locator("tr", { hasText: cmpNo });
    await expect(complaintRow).toContainText("Open");
    await complaintRow.getByRole("button", { name: "Resolve", exact: true }).click();
    const resolveDialog = page.getByRole("dialog", { name: `Resolve complaint — ${cmpNo}` });
    await expect(resolveDialog).toBeVisible();
    await resolveDialog.getByLabel("Resolution notes", { exact: true }).fill("Replaced connector and credited handling");
    await resolveDialog.getByRole("button", { name: "Resolve complaint", exact: true }).click();
    await expect(page.getByText(`Complaint ${cmpNo} resolved.`, { exact: true })).toBeVisible();
    await expect(complaintRow).toContainText("Resolved");
    await screenshot(page, "phase5-collections.png");

    // Fixed assets: QR-tagged register, depreciation run, capitalisation, custody and disposal
    await navLink(page, "Fixed Assets").click();
    await expect(page.getByRole("heading", { name: "Fixed Assets", exact: true })).toBeVisible();
    const seededAsset = page.locator("section", { hasText: "5G Test Bench Spectrum Analyser" }).first();
    await expect(seededAsset).toBeVisible();
    await expect(seededAsset.locator("svg").first()).toBeVisible();
    await page.getByRole("button", { name: "Run depreciation", exact: true }).click();
    const depreciationDialog = page.getByRole("dialog", { name: "Run monthly depreciation" });
    await expect(depreciationDialog).toBeVisible();
    await depreciationDialog.getByRole("button", { name: "Post depreciation", exact: true }).click();
    await expect(page.getByText(/Depreciation run DEP-\d{4}-\d{6} posted 250\.00 across 1 asset/u)).toBeVisible();

    await page.getByRole("button", { name: "Capitalize asset", exact: true }).click();
    const capitalizeDialog = page.getByRole("dialog", { name: "Capitalize fixed asset" });
    await expect(capitalizeDialog).toBeVisible();
    await capitalizeDialog.getByLabel("Asset name", { exact: true }).fill("E2E Portable Signal Generator");
    await capitalizeDialog.getByLabel("Purchase cost", { exact: true }).fill("6000");
    await capitalizeDialog.getByLabel("Useful life (months)", { exact: true }).fill("24");
    await capitalizeDialog.getByLabel("Salvage value", { exact: true }).fill("0");
    await capitalizeDialog.getByLabel("Custodian", { exact: true }).fill("Lab Team");
    await capitalizeDialog.getByLabel("Location", { exact: true }).fill("Lab B");
    await capitalizeDialog.getByRole("button", { name: "Capitalize asset", exact: true }).click();
    const capitalizeMessage = page.getByText(/Asset FA-\d{4}-\d{6} capitalised at 6,000\.00 \(monthly 250\.00\)\./u);
    await expect(capitalizeMessage).toBeVisible();
    const faNo = ((await capitalizeMessage.textContent()) ?? "").match(/FA-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(faNo).not.toBe("");

    const newAssetCard = page.locator("section", { hasText: faNo }).first();
    await expect(newAssetCard).toBeVisible();
    await expect(newAssetCard.locator("svg").first()).toBeVisible();
    await newAssetCard.getByRole("button", { name: "Assign custody", exact: true }).click();
    const custodyDialog = page.getByRole("dialog", { name: `Assign custody — ${faNo}` });
    await expect(custodyDialog).toBeVisible();
    await custodyDialog.getByLabel("Custodian", { exact: true }).fill("Field Ops");
    await custodyDialog.getByLabel("Location", { exact: true }).fill("Riyadh DC");
    await custodyDialog.getByRole("button", { name: "Assign custody", exact: true }).click();
    await expect(page.getByText(`Custody of ${faNo} assigned to Field Ops (Riyadh DC).`, { exact: true })).toBeVisible();

    await newAssetCard.getByRole("button", { name: "Dispose", exact: true }).click();
    const disposeDialog = page.getByRole("dialog", { name: `Dispose asset — ${faNo}` });
    await expect(disposeDialog).toBeVisible();
    await disposeDialog.getByLabel("Proceeds", { exact: true }).fill("5500");
    await disposeDialog.getByLabel("Reason", { exact: true }).fill("Replaced by newer model");
    await disposeDialog.getByRole("button", { name: "Dispose asset", exact: true }).click();
    await expect(page.getByText(/Asset FA-\d{4}-\d{6} disposed for 5,500\.00 — loss 500\.00\./u)).toBeVisible();
    await screenshot(page, "phase5-fixed-assets.png");

    // Executive dashboard refresh with drill-through KPI cards
    await navLink(page, "Executive Dashboard").click();
    await expect(page.getByRole("heading", { name: "Executive Dashboard", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Refresh metrics", exact: true }).click();
    await expect(page.getByText(/Executive snapshot refreshed at/u)).toBeVisible();
    await expect(page.getByText("Revenue YTD", { exact: true })).toBeVisible();
    await expect(page.getByText("8,320.00").first()).toBeVisible();
    await expect(page.getByText("Credit-held orders", { exact: true })).toBeVisible();
    await screenshot(page, "phase5-executive-dashboard.png");

    // Operational reports across all seven tabs
    await navLink(page, "Operational Reports").click();
    await expect(page.getByRole("heading", { name: "Operational Reports", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Spend by category", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Top vendors by spend", exact: true })).toBeVisible();

    await page.getByRole("tab", { name: "Inventory", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Inventory health by item", exact: true })).toBeVisible();
    await expect(page.locator("tr", { hasText: "ITM-2000" }).first()).toBeVisible();

    await page.getByRole("tab", { name: "Production", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Production yield by order", exact: true })).toBeVisible();

    await page.getByRole("tab", { name: "Maintenance", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Reliability by asset", exact: true })).toBeVisible();

    await page.getByRole("tab", { name: "Quality", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Defect Pareto", exact: true })).toBeVisible();
    await expect(page.locator("tr", { hasText: "DEF-FW" })).toBeVisible();

    await page.getByRole("tab", { name: "Trace", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Stage funnel", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Stage reconciliation", exact: true })).toBeVisible();
    await screenshot(page, "phase5-reports.png");

    await page.getByRole("tab", { name: "AR Ageing", exact: true }).click();
    await expect(page.getByRole("heading", { name: "AR ageing by customer", exact: true })).toBeVisible();
    await expect(page.getByText("No outstanding receivables.", { exact: true })).toBeVisible();
  });
});
