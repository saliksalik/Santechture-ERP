import type { PurchaseOrderResponse } from "./api/client";
import { humanize, money, qty } from "./ops";

export function printPurchaseOrder(order: PurchaseOrderResponse) {
  const rows = order.lines
    .map(
      (line) => `<tr>
        <td>${line.itemCode} — ${line.itemName}</td>
        <td style="text-align:right">${qty(line.quantity)} ${line.uom}</td>
        <td style="text-align:right">${money(line.unitPrice)}</td>
        <td style="text-align:right">${money(line.lineTotal)}</td>
      </tr>`,
    )
    .join("");
  const html = `<!doctype html><html><head><title>${order.poNo}</title>
    <style>
      body{font-family:Segoe UI,Arial,sans-serif;color:#101828;padding:32px;max-width:820px;margin:0 auto}
      h1{font-size:22px;margin:0 0 4px} h2{font-size:15px;margin:0 0 4px}
      .muted{color:#667085;font-size:12px} .grid{display:grid;grid-template-columns:1fr 1fr;gap:8px;margin:20px 0;font-size:13px}
      table{width:100%;border-collapse:collapse;font-size:13px;margin-top:12px}
      th,td{padding:8px 10px;border-bottom:1px solid #e4e7ec;text-align:left}
      th{background:#f5f7fb;font-size:11px;text-transform:uppercase;letter-spacing:.04em;color:#667085}
      .total{text-align:right;font-weight:700;margin-top:12px;font-size:15px}
      .header{display:flex;justify-content:space-between;align-items:flex-start;border-bottom:2px solid #1a66d6;padding-bottom:14px}
      .brand{font-weight:800;color:#1a66d6;font-size:18px}
    </style></head><body>
    <div class="header">
      <div><div class="brand">SERP</div><div class="muted">SERP Demo Company</div></div>
      <div style="text-align:right"><h1>Purchase Order</h1><div class="muted">${order.poNo}</div></div>
    </div>
    <div class="grid">
      <div><strong>Vendor</strong><br/>${order.vendorCode} — ${order.vendorName}</div>
      <div><strong>Status</strong><br/>${humanize(order.status)}</div>
      <div><strong>Order date</strong><br/>${new Date(order.orderDate).toLocaleString()}</div>
      <div><strong>Expected date</strong><br/>${order.expectedDate ?? "—"}</div>
      <div><strong>Cost centre / Account</strong><br/>${order.costCentre} / ${order.accountCode}</div>
      <div><strong>Currency / Incoterms</strong><br/>${order.currency}${order.incoterms ? ` / ${order.incoterms}` : ""}${order.lcReference ? ` / LC ${order.lcReference}` : ""}</div>
      <div><strong>Source requisition</strong><br/>${order.prNo ?? "—"}</div>
    </div>
    <h2>Line items</h2>
    <table><thead><tr><th>Item</th><th style="text-align:right">Quantity</th><th style="text-align:right">Unit price</th><th style="text-align:right">Line total</th></tr></thead>
    <tbody>${rows}</tbody></table>
    <div class="total">Total ${order.currency} ${money(order.totalAmount)}</div>
    ${order.notes ? `<p class="muted" style="margin-top:16px"><strong>Notes:</strong> ${order.notes}</p>` : ""}
    <p class="muted" style="margin-top:28px">Generated from SERP — maker-checker approved and pre-audit gated.</p>
    <script>window.onload = () => window.print();</script>
    </body></html>`;
  const win = window.open("", "_blank", "width=900,height=700");
  if (!win) {
    return;
  }
  win.document.open();
  win.document.write(html);
  win.document.close();
}
