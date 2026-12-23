import { expect, test, type Locator } from "@playwright/test";

import { loginAsAdmin, navLink, screenshot } from "./helpers";
import { loadState } from "./state";

const baseUrl = process.env.E2E_BASE_URL ?? "https://localhost";
const deviceApiKey = "serp-demo-device-key-2026";

async function selectByText(select: Locator, text: string) {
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

test.describe("Phase 3 · Production, Costing & Maintenance", () => {
  test("BOM roll-up, production order lifecycle, MRP, variance and MES OEE through the UI", async ({ page }) => {
    const state = loadState();
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    await navLink(page, "Production Orders").click();
    await expect(page.getByRole("heading", { name: "Production Orders", exact: true })).toBeVisible();

    await page.getByRole("button", { name: "New production order", exact: true }).click();
    const newOrderDialog = page.getByRole("dialog", { name: "New production order" });
    await expect(newOrderDialog).toBeVisible();
    await selectByText(newOrderDialog.getByLabel("BOM"), "BOM-FG");
    await newOrderDialog.getByLabel("Quantity", { exact: true }).fill("2");
    await newOrderDialog.getByLabel("Store").selectOption({ label: "ST-CENTRAL · Central Store" });
    await newOrderDialog.getByLabel("Bin").selectOption({ label: "BIN-A1 · Rack A1" });
    await newOrderDialog.getByLabel("Notes", { exact: true }).fill("Site 42 site-kit build");
    await newOrderDialog.getByRole("button", { name: "Create order", exact: true }).click();

    const createdMessage = page.getByText(/Production order PRO-\d{4}-\d{6} created as planned\./u);
    await expect(createdMessage).toBeVisible();
    const orderNo = ((await createdMessage.textContent()) ?? "").match(/PRO-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(orderNo).not.toBe("");

    const orderRow = page.locator("tr", { hasText: orderNo });
    await orderRow.getByRole("button", { name: "Release", exact: true }).click();
    await expect(page.getByText(`Production order ${orderNo} released.`)).toBeVisible();

    await orderRow.getByRole("button", { name: "Issue materials", exact: true }).click();
    await expect(page.getByText(new RegExp(`Materials issued for ${orderNo} \\(`, "u"))).toBeVisible();

    await orderRow.getByRole("button", { name: "Confirm operations", exact: true }).click();
    await expect(page.getByText(`Confirmed 2 operations for ${orderNo}.`)).toBeVisible();

    await orderRow.getByRole("button", { name: "Receive output", exact: true }).click();
    const receiveDialog = page.getByRole("dialog", { name: `Receive output — ${orderNo}` });
    await expect(receiveDialog).toBeVisible();
    await receiveDialog.getByLabel("Good quantity", { exact: true }).fill("2");
    await receiveDialog.getByLabel("Scrap quantity", { exact: true }).fill("0.06");
    await receiveDialog.getByLabel("Batch number", { exact: true }).fill("LOT-P3-01");
    await receiveDialog.getByLabel("Notes", { exact: true }).fill("2% target scrap exceeded");
    await receiveDialog.getByRole("button", { name: "Receive output", exact: true }).click();
    await expect(page.getByText(`Production order ${orderNo} received (2 good, 0.06 scrap).`)).toBeVisible();

    await orderRow.getByRole("button", { name: "Close", exact: true }).click();
    await expect(page.getByText(`Production order ${orderNo} closed.`)).toBeVisible();

    const mesResponse = await page.request.post(`${baseUrl}/api/v1/mes/postback`, {
      headers: { "X-Api-Key": deviceApiKey },
      data: { orderNo, crew: "Crew A", workCentre: "WC-ASSY", goodCount: 10, rejectCount: 1, downtimeMinutes: 30 },
    });
    expect(mesResponse.ok()).toBeTruthy();

    await navLink(page, "BOM & Routing").click();
    await expect(page.getByRole("heading", { name: "BOM & Routing", exact: true })).toBeVisible();
    const bomsCard = page.locator("section", { has: page.getByRole("heading", { name: "Bills of material", exact: true }) });
    const fgBomRow = bomsCard.locator("tr", { hasText: "BOM-FG" });
    await fgBomRow.getByRole("button", { name: "Roll up", exact: true }).click();
    await expect(
      page.getByText(/Cost rolled up for BOM-FG: material 896\.01, labour 67\.50, overhead 25\.00, total 988\.51 per unit\./u),
    ).toBeVisible();
    await expect(page.getByRole("heading", { name: /Cost roll-up result — BOM-FG/u })).toBeVisible();
    await expect(page.getByText("Sub-assembly", { exact: true })).toBeVisible();
    await screenshot(page, "phase3-boms.png");

    await navLink(page, "MRP & Shortages").click();
    await expect(page.getByRole("heading", { name: "MRP & Shortages", exact: true })).toBeVisible();
    await selectByText(page.getByLabel("BOM"), "BOM-FG");
    await page.getByLabel("Build quantity", { exact: true }).fill("60");
    await page.getByRole("button", { name: "Run MRP", exact: true }).click();
    await expect(page.getByText(/MRP exploded \d+ leaf item\(s\) for ITM-7000 × 60/u)).toBeVisible();
    const requirementsCard = page.locator("section", {
      has: page.getByRole("heading", { name: "Exploded material requirements", exact: true }),
    });
    await expect(requirementsCard.locator("tr", { hasText: "ITM-2000" })).toContainText("Short");
    await expect(requirementsCard.locator("tr", { hasText: "ITM-8003" })).toContainText("Covered");
    await page.getByRole("button", { name: "Create draft PR", exact: true }).click();
    await expect(page.getByText(/Draft requisition PR-\d{4}-\d{6} created with \d+ line\(s\)\./u)).toBeVisible();
    await screenshot(page, "phase3-mrp.png");

    await navLink(page, "Costing & Variance").click();
    await expect(page.getByRole("heading", { name: "Costing & Variance", exact: true })).toBeVisible();
    const orderSelect = page.getByLabel("Production order");
    await expect(orderSelect).toBeVisible();
    await selectByText(orderSelect, orderNo);
    await expect(page.getByText("Total variance", { exact: true })).toBeVisible();
    const varianceRow = page.locator("tr", { hasText: "ITM-2000" });
    await expect(varianceRow).toContainText("450.00");
    await expect(varianceRow).toContainText("468.00");
    await expect(page.getByText("Rate variance", { exact: true })).toBeVisible();
    await expect(page.getByText("Yield variance", { exact: true })).toBeVisible();
    await expect(page.getByText("Unfavourable", { exact: true }).first()).toBeVisible();
    await screenshot(page, "phase3-costing.png");

    await navLink(page, "Production Orders").click();
    await expect(page.getByRole("heading", { name: "Production Orders", exact: true })).toBeVisible();
    const oeeCard = page.locator("section", {
      has: page.getByRole("heading", { name: "OEE-lite · MES postback", exact: true }),
    });
    await expect(oeeCard.locator("tr", { hasText: "Crew A" })).toContainText(orderNo);
    await expect(page.getByText("Good 10", { exact: true }).first()).toBeVisible();
    await screenshot(page, "phase3-production-orders.png");
  });

  test("maintenance board, asset register, CBM telemetry and machine health through the UI", async ({ page }) => {
    const state = loadState();
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    await navLink(page, "Maintenance Board").click();
    await expect(page.getByRole("heading", { name: "Maintenance Board", exact: true })).toBeVisible();

    await page.getByRole("button", { name: "New work order", exact: true }).click();
    const woDialog = page.getByRole("dialog", { name: "New work order" });
    await expect(woDialog).toBeVisible();
    await selectByText(woDialog.getByLabel("Asset"), "EQ-GNB-42");
    await woDialog.getByLabel("Title", { exact: true }).fill("Radio unit overheating");
    await woDialog.getByLabel("Description", { exact: true }).fill("Fan failure during peak load");
    await woDialog.getByLabel("Assigned to", { exact: true }).fill("Field Crew A");
    await woDialog.getByRole("button", { name: "Create work order", exact: true }).click();

    const woCreated = page.getByText(/Work order MWO-\d{4}-\d{6} created \(Breakdown · High\)\./u);
    await expect(woCreated).toBeVisible();
    const mwoNo = ((await woCreated.textContent()) ?? "").match(/MWO-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(mwoNo).not.toBe("");

    const woRow = page.locator("tr", { hasText: mwoNo });
    await woRow.getByRole("button", { name: "Start", exact: true }).click();
    await expect(page.getByText(new RegExp(`Work order ${mwoNo} started`, "u"))).toBeVisible();

    await woRow.getByRole("button", { name: "Issue part", exact: true }).click();
    const partDialog = page.getByRole("dialog", { name: `Issue part — ${mwoNo}` });
    await expect(partDialog).toBeVisible();
    await selectByText(partDialog.getByLabel("Spare item"), "ITM-9000");
    await partDialog.getByLabel("Store").selectOption({ label: "ST-CENTRAL · Central Store" });
    await partDialog.getByLabel("Bin").selectOption({ label: "BIN-A1 · Rack A1" });
    await partDialog.getByLabel("Quantity", { exact: true }).fill("1");
    await partDialog.getByLabel("Notes", { exact: true }).fill("Replace failed fan");
    await partDialog.getByRole("button", { name: "Issue part", exact: true }).click();
    await expect(page.getByText(`Part issued to ${mwoNo} — parts cost 35.00.`)).toBeVisible();

    await woRow.getByRole("button", { name: "Complete", exact: true }).click();
    const completeDialog = page.getByRole("dialog", { name: `Complete work order — ${mwoNo}` });
    await expect(completeDialog).toBeVisible();
    await completeDialog.getByLabel("Failure code", { exact: true }).fill("FAN_FAIL");
    await completeDialog.getByLabel("Cause code", { exact: true }).fill("BEARING_WEAR");
    await completeDialog
      .getByLabel("RCA text", { exact: true })
      .fill("Fan bearing seized due to dust ingress; replaced fan and cleaned filter.");
    await completeDialog.getByLabel("Actual hours", { exact: true }).fill("2");
    await completeDialog.getByLabel("Downtime minutes", { exact: true }).fill("150");
    await completeDialog.getByRole("button", { name: "Complete work order", exact: true }).click();
    await expect(page.getByText(`Work order ${mwoNo} completed — labour 90.00, downtime 150 min.`)).toBeVisible();

    await woRow.getByRole("button", { name: "Close", exact: true }).click();
    await expect(page.getByText(`Work order ${mwoNo} closed.`)).toBeVisible();

    await page.getByRole("button", { name: "Run due PM", exact: true }).click();
    await expect(page.getByText(/Generated \d+ preventive work order|No preventive schedules are due today\./u)).toBeVisible();

    await page.getByRole("button", { name: "New schedule", exact: true }).click();
    const scheduleDialog = page.getByRole("dialog", { name: "New preventive schedule" });
    await expect(scheduleDialog).toBeVisible();
    await selectByText(scheduleDialog.getByLabel("Asset"), "EQ-GEN-42");
    await scheduleDialog.getByLabel("Schedule name", { exact: true }).fill("Generator oil and coolant check");
    await scheduleDialog.getByLabel("Task description", { exact: true }).fill("Check generator oil and coolant");
    await scheduleDialog.getByRole("button", { name: "Create schedule", exact: true }).click();
    await expect(page.getByText('Preventive schedule "Generator oil and coolant check" created for EQ-GEN-42.')).toBeVisible();

    await page.getByRole("button", { name: "Run due PM", exact: true }).click();
    await expect(page.getByText(/Generated 1 preventive work order\(s\): MWO-\d{4}-\d{6}\./u)).toBeVisible();
    await expect(page.getByText("Preventive: Generator oil and coolant check", { exact: true })).toBeVisible();
    await screenshot(page, "phase3-maintenance-board.png");

    await navLink(page, "Asset Register").click();
    await expect(page.getByRole("heading", { name: "Asset Register", exact: true })).toBeVisible();
    const radioRow = page.locator("tr", { hasText: "5G gNodeB Radio Unit" });
    await expect(radioRow).toContainText("EQ-GNB-42");
    await expect(radioRow).toContainText("SHL-42");
    await expect(radioRow).toContainText("temperature > 75");
    const shelterRow = page.locator("tr", { hasText: "Shelter S-42" });
    await expect(shelterRow).toContainText("SHL-42");
    await expect(shelterRow).toContainText("TWR-42");

    await page.getByRole("button", { name: "New asset", exact: true }).click();
    const assetDialog = page.getByRole("dialog", { name: "New asset" });
    await expect(assetDialog).toBeVisible();
    await assetDialog.getByLabel("Asset code", { exact: true }).fill("EQ-ANT-01");
    await assetDialog.getByLabel("Asset name", { exact: true }).fill("Test Radio Unit");
    await selectByText(assetDialog.getByLabel("Parent asset"), "SHL-42");
    await assetDialog.getByLabel("Operating hours", { exact: true }).fill("500");
    await assetDialog.getByLabel("Monitored metric", { exact: true }).fill("temperature");
    await assetDialog.getByLabel("Alert threshold", { exact: true }).fill("70");
    await assetDialog.getByLabel("Manufacturer", { exact: true }).fill("Nokia");
    await assetDialog.getByLabel("Model", { exact: true }).fill("TestModel");
    await assetDialog.getByLabel("Serial number", { exact: true }).fill("SN-ANT-01");
    await assetDialog.getByRole("button", { name: "Create asset", exact: true }).click();
    await expect(page.getByText("Asset EQ-ANT-01 created.")).toBeVisible();

    const newAssetRow = page.locator("tr", { hasText: "EQ-ANT-01" });
    await expect(newAssetRow).toContainText("SHL-42");
    await expect(newAssetRow).toContainText("temperature > 70");

    await newAssetRow.getByRole("button", { name: "Edit", exact: true }).click();
    const editDialog = page.getByRole("dialog", { name: "Edit asset — EQ-ANT-01" });
    await expect(editDialog).toBeVisible();
    await editDialog.getByLabel("Asset status").selectOption("maintenance");
    await editDialog.getByRole("button", { name: "Save changes", exact: true }).click();
    await expect(page.getByText("Asset EQ-ANT-01 updated.")).toBeVisible();
    await expect(page.locator("tr", { hasText: "EQ-ANT-01" })).toContainText("Maintenance");
    await screenshot(page, "phase3-assets.png");

    const safeResponse = await page.request.post(`${baseUrl}/api/v1/maintenance/sensor-readings`, {
      headers: { "X-Api-Key": deviceApiKey },
      data: { assetCode: "EQ-GNB-42", metric: "temperature", value: 62, unit: "C" },
    });
    expect(safeResponse.ok()).toBeTruthy();
    const safeBody = (await safeResponse.json()) as { breached: boolean };
    expect(safeBody.breached).toBe(false);

    const unauthorized = await page.request.post(`${baseUrl}/api/v1/maintenance/sensor-readings`, {
      data: { assetCode: "EQ-GNB-42", metric: "temperature", value: 82, unit: "C" },
    });
    expect(unauthorized.status()).toBe(401);

    const breachResponse = await page.request.post(`${baseUrl}/api/v1/maintenance/sensor-readings`, {
      headers: { "X-Api-Key": deviceApiKey },
      data: { assetCode: "EQ-GNB-42", metric: "temperature", value: 82, unit: "C" },
    });
    expect(breachResponse.ok()).toBeTruthy();
    const breachBody = (await breachResponse.json()) as { breached: boolean; workOrderNo: string | null };
    expect(breachBody.breached).toBe(true);
    expect(breachBody.workOrderNo).toMatch(/^MWO-/u);

    await navLink(page, "Machine Health").click();
    await expect(page.getByRole("heading", { name: "Machine Health", exact: true })).toBeVisible();

    const reliabilityCard = page.locator("section", { has: page.getByRole("heading", { name: "Asset reliability", exact: true }) });
    const reliabilityRow = reliabilityCard.locator("tr", { hasText: "EQ-GNB-42" });
    await expect(reliabilityRow).toContainText("99.9%");
    await expect(reliabilityRow).toContainText("125.00");
    await expect(reliabilityRow).toContainText("2.5");

    const readingsCard = page.locator("section", {
      has: page.getByRole("heading", { name: "Condition-based monitoring readings", exact: true }),
    });
    const breachRow = readingsCard.locator("tr", { hasText: "82 C" });
    await expect(breachRow).toContainText("Breached");
    await expect(breachRow).toContainText(breachBody.workOrderNo ?? "");
    await expect(readingsCard.locator("tr", { hasText: "62 C" })).toContainText("Normal");
    await screenshot(page, "phase3-machine-health.png");

    await navLink(page, "Maintenance Board").click();
    await expect(page.getByRole("heading", { name: "Maintenance Board", exact: true })).toBeVisible();
    const cbmRow = page.locator("tr", { hasText: breachBody.workOrderNo ?? "CBM alert" });
    await expect(cbmRow).toContainText("CBM alert: 5G gNodeB Radio Unit temperature 82C");
    await expect(cbmRow).toContainText("Sensor");
  });
});
