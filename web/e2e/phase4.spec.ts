import { expect, test } from "@playwright/test";

import { loginAsAdmin, loginWithPassword, navLink, screenshot, selectByText, signOut } from "./helpers";
import { loadState } from "./state";
import { totp } from "./totp";

const baseUrl = process.env.E2E_BASE_URL ?? "https://localhost";
const deviceApiKey = "serp-demo-device-key-2026";

test.describe("Phase 4 · Track & Trace + Quality", () => {
  test("receipt to decommission, QC gate, override, packing, NCM/CAPA and analytics through the UI", async ({ page }) => {
    test.setTimeout(240_000);
    const state = loadState();
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    // Control tower baseline
    await navLink(page, "Trace Control Tower").click();
    await expect(page.getByRole("heading", { name: "Trace Control Tower", exact: true })).toBeVisible();
    await expect(page.getByText("Balanced", { exact: true })).toBeVisible();
    await expect(page.getByText("QC gate", { exact: true }).first()).toBeVisible();
    await screenshot(page, "phase4-control-tower.png");

    // Receive supplier carton with a declared/counted discrepancy
    await navLink(page, "Serials & Packing").click();
    await expect(page.getByRole("heading", { name: "Serials & Packing", exact: true })).toBeVisible();
    const receiveCard = page.locator("section", { has: page.getByRole("heading", { name: "Receive supplier carton", exact: true }) });
    await receiveCard.getByLabel("Declared quantity", { exact: true }).fill("3");
    await receiveCard.getByLabel("Counted quantity", { exact: true }).fill("2");
    await receiveCard.getByLabel("Supplier", { exact: true }).fill("Gulf Telecom Supply");
    await receiveCard.getByLabel("Location", { exact: true }).fill("Dock A");
    await receiveCard.getByRole("button", { name: "Receive carton", exact: true }).click();
    await expect(receiveCard.getByText(/Discrepancy · TEX-\d{4}-\d{6}/u)).toBeVisible();
    const cartonText = (await receiveCard.textContent()) ?? "";
    const cartonSerial = cartonText.match(/CTN-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(cartonSerial).not.toBe("");
    const childSerials = (await receiveCard.locator("tbody tr td:first-child").allTextContents()).map((value) => value.trim());
    expect(childSerials.length).toBe(2);
    const [device1, device2] = childSerials;
    expect(device1).toMatch(/^DV-\d{4}-\d{6}$/u);
    expect(device2).toMatch(/^DV-\d{4}-\d{6}$/u);

    // Print QR labels for the received devices
    const labelCard = page.locator("section", { has: page.getByRole("heading", { name: "Label & QR print", exact: true }) });
    await labelCard.getByRole("button", { name: "Print labels", exact: true }).click();
    await expect(labelCard.getByText(device1, { exact: true })).toBeVisible();
    await expect(labelCard.locator("svg").first()).toBeVisible();
    await expect(labelCard.getByText("T1|D|", { exact: false }).first()).toBeVisible();
    await screenshot(page, "phase4-packing.png");

    // Scan console: advance both devices to TESTING; device2 hits the QC gate leaving TESTING
    await navLink(page, "Scan Console").click();
    await expect(page.getByRole("heading", { name: "Scan Console", exact: true })).toBeVisible();
    const scanCard = page.locator("section", { has: page.getByRole("heading", { name: "Post a scan event", exact: true }) });
    const sendScan = async (serial: string, stageCode: string) => {
      await scanCard.getByLabel("Unit serial", { exact: true }).fill(serial);
      await scanCard.getByLabel("Scan type", { exact: true }).selectOption("out");
      await selectByText(scanCard.getByLabel("Stage", { exact: true }), stageCode);
      await scanCard.getByRole("button", { name: "Send scan", exact: true }).click();
    };

    for (const stage of ["RECEIVING", "KITTING", "DISPATCH", "INSTALL"]) {
      await sendScan(device1, stage);
      await expect(page.getByText(new RegExp(`${device1} Out @ ${stage} accepted`, "u"))).toBeVisible();
    }
    for (const stage of ["RECEIVING", "KITTING", "DISPATCH", "INSTALL"]) {
      await sendScan(device2, stage);
      await expect(page.getByText(new RegExp(`${device2} Out @ ${stage} accepted`, "u"))).toBeVisible();
    }
    await sendScan(device2, "TESTING");
    await expect(page.getByText("QC_GATE_BLOCKED", { exact: true })).toBeVisible();
    await expect(page.getByText("HTTP 422", { exact: true })).toBeVisible();
    await screenshot(page, "phase4-scan-console.png");

    // Quality inspections: accept for device1 (clears QC gate) and device2 (QC confirmation before decommission)
    await navLink(page, "Inspections").click();
    await expect(page.getByRole("heading", { name: "Quality Inspections", exact: true })).toBeVisible();
    const inspectionCard = page.locator("section", { has: page.getByRole("heading", { name: "Record inspection", exact: true }) });
    await inspectionCard.getByLabel("Unit serial", { exact: true }).fill(device1);
    await selectByText(inspectionCard.getByLabel("Inspection template"), "TPL-TEST");
    await expect(inspectionCard.getByText("RF / VSWR check", { exact: true })).toBeVisible();
    await inspectionCard.getByLabel("Notes", { exact: true }).fill("All functional checks passed");
    await inspectionCard.getByRole("button", { name: "Record inspection", exact: true }).click();
    const inspectionCreated = page.getByText(/Inspection QCI-\d{4}-\d{6} recorded for/u);
    await expect(inspectionCreated).toBeVisible();
    const qci1 = ((await inspectionCreated.textContent()) ?? "").match(/QCI-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(qci1).not.toBe("");

    const dispose = async (inspectionNo: string) => {
      const row = page.locator("tr", { hasText: inspectionNo });
      await row.getByRole("button", { name: "Disposition", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: `Disposition - ${inspectionNo}` });
      await expect(dialog).toBeVisible();
      await dialog.getByLabel("Defect code").selectOption("");
      await dialog.getByLabel("Notes").fill("Accepted for acceptance testing");
      await dialog.getByRole("button", { name: "Record disposition", exact: true }).click();
      await expect(page.getByText(`Disposition Accept recorded for ${inspectionNo}.`)).toBeVisible();
    };
    await dispose(qci1);

    await inspectionCard.getByLabel("Unit serial", { exact: true }).fill(device2);
    await inspectionCard.getByRole("button", { name: "Record inspection", exact: true }).click();
    const inspection2Created = page.getByText(new RegExp(`Inspection QCI-\\d{4}-\\d{6} recorded for ${device2}`, "u"));
    await expect(inspection2Created).toBeVisible();
    const qci2 = ((await inspection2Created.textContent()) ?? "").match(/QCI-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(qci2).not.toBe("");
    await dispose(qci2);
    await screenshot(page, "phase4-inspections.png");

    // Back on the scan console: device1 clears the QC gate; device2 is overridden with MFA step-up
    await navLink(page, "Scan Console").click();
    await expect(page.getByRole("heading", { name: "Scan Console", exact: true })).toBeVisible();
    await sendScan(device1, "TESTING");
    await expect(page.getByText(new RegExp(`${device1} Out @ TESTING accepted`, "u"))).toBeVisible();
    await expect(page.getByText("Asset tag:", { exact: false })).toBeVisible();
    const scanResult = page.locator("section", { has: page.getByRole("heading", { name: "Post a scan event", exact: true }) });
    const assetTag = ((await scanResult.textContent()) ?? "").match(/AST-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(assetTag).not.toBe("");

    const overrideCard = page.locator("section", { has: page.getByRole("heading", { name: "Override / rescan (MFA step-up)", exact: true }) });
    await overrideCard.getByLabel("Unit serial", { exact: true }).fill(device2);
    await overrideCard.getByLabel("Stage", { exact: true }).selectOption("TESTING");
    await overrideCard.getByLabel("Scan type", { exact: true }).selectOption("out");
    await overrideCard.getByLabel("Second approver email", { exact: true }).fill(state.approverEmail);
    await overrideCard.getByLabel("Reason", { exact: true }).fill("Rework verified by QA witness");
    await overrideCard.getByRole("button", { name: "Request override", exact: true }).click();
    const mfaDialog = page.getByRole("dialog", { name: "Confirm override with authenticator" });
    await expect(mfaDialog).toBeVisible();
    await mfaDialog.getByPlaceholder("123456").fill(totp(state.adminSecret));
    await mfaDialog.getByRole("button", { name: "Verify", exact: true }).click();
    const pendingOverride = page.getByText(new RegExp(`Override request PENDING for ${device2} at TESTING - request ID [0-9a-f-]{36}`, "u"));
    await expect(pendingOverride).toBeVisible();
    const overrideId = ((await pendingOverride.textContent()) ?? "").match(/request ID ([0-9a-f-]{36})/u)?.[1] ?? "";
    expect(overrideId).not.toBe("");

    // Nominated second approver signs in and approves the pending override
    await signOut(page);
    await loginWithPassword(page, state.approverEmail, state.approverPassword);
    await expect(page.getByRole("heading", { name: /Welcome/u })).toBeVisible();
    await navLink(page, "Scan Console").click();
    await expect(page.getByRole("heading", { name: "Scan Console", exact: true })).toBeVisible();
    const approveCard = page.locator("section", { has: page.getByRole("heading", { name: "Approve pending override", exact: true }) });
    await approveCard.getByLabel("Override request ID", { exact: true }).fill(overrideId);
    await approveCard.getByRole("button", { name: "Approve override", exact: true }).click();
    await expect(
      approveCard.getByText(new RegExp(`Override ${overrideId} OVERRIDE recorded for ${device2} at TESTING \\(approved by ${state.approverEmail.replace(".", "\\.")}\\)`, "u")),
    ).toBeVisible();
    await signOut(page);
    await loginAsAdmin(page, state.adminEmail, state.adminPassword, state.adminSecret);

    // Duplicate scan injection via device API key returns 409 with original event details
    const duplicateResponse = await page.request.post(`${baseUrl}/api/v1/trace/scans`, {
      headers: { "X-Api-Key": deviceApiKey, "Idempotency-Key": `e2e-dup-${Date.now()}` },
      data: { serial: device1, stageCode: "RECEIVING", scanType: "out", deviceId: "e2e-sim" },
    });
    expect(duplicateResponse.status()).toBe(409);
    const duplicateBody = (await duplicateResponse.json()) as { code: string; originalEventId: number; exceptionNo: string };
    expect(duplicateBody.code).toBe("TRACE_DUPLICATE_SCAN");
    expect(duplicateBody.originalEventId).toBeGreaterThan(0);
    expect(duplicateBody.exceptionNo).toMatch(/^TEX-/u);

    // Trace Explorer reconstructs the genealogy for device1
    await navLink(page, "Trace Explorer").click();
    await expect(page.getByRole("heading", { name: "Trace Explorer", exact: true })).toBeVisible();
    await page.getByLabel("Serial or asset tag", { exact: true }).fill(device1);
    await page.getByRole("button", { name: "Search", exact: true }).click();
    const unitRow = page.locator("tr", { hasText: device1 });
    await expect(unitRow).toBeVisible();
    await unitRow.getByRole("button", { name: "Trace", exact: true }).click();
    await expect(page.getByRole("heading", { name: device1, exact: true })).toBeVisible();
    await expect(page.getByText("Derived asset serial range", { exact: true })).toBeVisible();
    await expect(page.getByText(assetTag, { exact: false }).first()).toBeVisible();
    await expect(page.getByText(cartonSerial, { exact: false }).first()).toBeVisible();
    await expect(page.getByText("Ancestors (supplier carton → parent)", { exact: true })).toBeVisible();
    await expect(page.getByText("Event trail", { exact: false })).toBeVisible();
    await screenshot(page, "phase4-explorer.png");

    // NCM / CAPA lifecycle
    await navLink(page, "NCM / CAPA").click();
    await expect(page.getByRole("heading", { name: "NCM / CAPA", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "New NCM", exact: true }).click();
    const ncmDialog = page.getByRole("dialog", { name: "New non-conformance" });
    await expect(ncmDialog).toBeVisible();
    await ncmDialog.getByLabel("Title", { exact: true }).fill("Firmware mismatch found during site integration");
    await ncmDialog.getByLabel("Description", { exact: true }).fill("Unit booted with the wrong firmware baseline.");
    await ncmDialog.getByLabel("Unit serial (optional)", { exact: true }).fill(device2);
    await ncmDialog.getByLabel("Stage code (optional)", { exact: true }).fill("TESTING");
    await selectByText(ncmDialog.getByLabel("Defect code"), "DEF-FW");
    await ncmDialog.getByLabel("Owner", { exact: true }).fill("Quality Engineering");
    await ncmDialog.getByRole("button", { name: "Raise NCM", exact: true }).click();
    const ncmCreated = page.getByText(/NCM NCM-\d{4}-\d{6} raised\./u);
    await expect(ncmCreated).toBeVisible();
    const ncmNo = ((await ncmCreated.textContent()) ?? "").match(/NCM-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(ncmNo).not.toBe("");

    const ncmCard = page.locator("section", { hasText: ncmNo }).first();
    await ncmCard.getByRole("button", { name: "Add CAPA", exact: true }).click();
    const capaDialog = page.getByRole("dialog", { name: `Add CAPA - ${ncmNo}` });
    await expect(capaDialog).toBeVisible();
    await capaDialog.getByLabel("Owner", { exact: true }).fill("Quality Engineering");
    await capaDialog.getByLabel("Description", { exact: true }).fill("Re-flash firmware and verify checksum");
    await capaDialog.getByLabel("Root cause", { exact: true }).fill("Wrong firmware image used during staging");
    await capaDialog.getByRole("button", { name: "Add CAPA", exact: true }).click();
    await expect(page.getByText(`CAPA action added to ${ncmNo}.`)).toBeVisible();

    const capaRow = ncmCard.locator("tr", { hasText: "CAPA-" });
    await expect(capaRow).toBeVisible();
    const capaNo = ((await capaRow.textContent()) ?? "").match(/CAPA-\d{4}-\d{6}/u)?.[0] ?? "";
    expect(capaNo).not.toBe("");
    await capaRow.getByRole("button", { name: "Close", exact: true }).click();
    const closeCapaDialog = page.getByRole("dialog", { name: `Close CAPA - ${capaNo}` });
    await expect(closeCapaDialog).toBeVisible();
    await closeCapaDialog.getByLabel("Evidence file name", { exact: true }).fill("reflash-log.txt");
    await closeCapaDialog.getByLabel("Closure notes", { exact: true }).fill("Verified boot and firmware checksum");
    await closeCapaDialog.getByRole("button", { name: "Close CAPA", exact: true }).click();
    await expect(page.getByText(`CAPA ${capaNo} closed; NCM ${ncmNo} is now closed.`)).toBeVisible();
    await expect(ncmCard.getByText("Closed", { exact: true }).first()).toBeVisible();
    await screenshot(page, "phase4-ncm-capa.png");

    // Quality analytics and sampling lookup
    await navLink(page, "Quality Analytics").click();
    await expect(page.getByRole("heading", { name: "Quality Analytics", exact: true })).toBeVisible();
    await expect(page.getByText("Pass rate", { exact: true })).toBeVisible();
    await expect(page.locator("tr", { hasText: "DEF-FW" })).toBeVisible();
    await page.getByLabel("Lot size", { exact: true }).fill("120");
    await page.getByRole("button", { name: "Lookup sample size", exact: true }).click();
    await expect(page.getByText("Lot 120 → sample 20 · accept 1 · reject 2", { exact: true })).toBeVisible();
    await screenshot(page, "phase4-quality-analytics.png");

    // Decommission register
    await navLink(page, "Decommission Register").click();
    await expect(page.getByRole("heading", { name: "Decommission Register", exact: true })).toBeVisible();
    const decommissionCard = page.locator("section", { has: page.getByRole("heading", { name: "Record decommission", exact: true }) });
    await decommissionCard.getByLabel("Unit serial", { exact: true }).fill(device2);
    await decommissionCard.getByLabel("Witness name", { exact: true }).fill("Site Supervisor");
    await decommissionCard.getByLabel("Approver email", { exact: true }).fill(state.approverEmail);
    await decommissionCard.getByLabel("Reason", { exact: true }).fill("End of life at site");
    await decommissionCard.getByLabel("Notes (optional)", { exact: true }).fill("Recovered for parts");
    await decommissionCard.getByRole("button", { name: "Record decommission", exact: true }).click();
    await expect(page.getByText(new RegExp(`${device2} decommissioned \\(Scrap\\) at DECOMMISSION`, "u"))).toBeVisible();
    await expect(page.locator("tr", { hasText: device2 })).toContainText("Scrap");
    await screenshot(page, "phase4-decommission.png");

    // Control tower stays reconciled after the full flow
    await navLink(page, "Trace Control Tower").click();
    await expect(page.getByRole("heading", { name: "Trace Control Tower", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Refresh", exact: true }).click();
    await expect(page.getByText("Balanced", { exact: true })).toBeVisible();
    const duplicateCard = page.locator("section", { hasText: "Duplicate rejections" }).first();
    await expect(duplicateCard).toContainText(/[1-9]/u);
    const exceptionsCard = page.locator("section", { has: page.getByRole("heading", { name: "Open exceptions", exact: true }) });
    await expect(exceptionsCard.getByText("Duplicate Scan", { exact: false }).first()).toBeVisible();
    await screenshot(page, "phase4-control-tower-final.png");
  });
});
