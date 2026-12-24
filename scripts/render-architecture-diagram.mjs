import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(path.resolve("web", "package.json"));
const { chromium } = require("@playwright/test");

const W = 2400;
const H = 1500;
const FONT = "'Segoe UI', Arial, sans-serif";
const MONO = "'Cascadia Code', Consolas, 'Courier New', monospace";
const C = {
  board: "#fbf8f1",
  panel: "#fdfbf6",
  card: "#fffdf8",
  border: "#d9a56b",
  borderText: "#c58436",
  dashed: "#bfc3c9",
  ink: "#111827",
  body: "#374151",
  muted: "#6b7280",
  sub: "#7b818a",
  line: "#4b5563",
};

const svg = [];
const add = (markup) => svg.push(markup);
const esc = (value) =>
  String(value)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");

function text(x, y, value, { size = 12, weight = 400, fill = C.body, anchor = "middle", font = FONT, spacing = 0, opacity = 1 } = {}) {
  add(
    `<text x="${x}" y="${y}" text-anchor="${anchor}" font-family="${font}" font-size="${size}" font-weight="${weight}" fill="${fill}"${
      spacing ? ` letter-spacing="${spacing}"` : ""
    }${opacity !== 1 ? ` opacity="${opacity}"` : ""}>${esc(value)}</text>`,
  );
}

function rect(x, y, w, h, { fill = "none", stroke = "none", sw = 1.4, rx = 4, dash = null } = {}) {
  add(
    `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${rx}" fill="${fill}" stroke="${stroke}" stroke-width="${sw}"${
      dash ? ` stroke-dasharray="${dash}"` : ""
    }/>`,
  );
}

function line(x1, y1, x2, y2, { stroke = C.line, sw = 1.4, dash = null, marker = false } = {}) {
  add(
    `<line x1="${x1}" y1="${y1}" x2="${x2}" y2="${y2}" stroke="${stroke}" stroke-width="${sw}"${
      dash ? ` stroke-dasharray="${dash}"` : ""
    }${marker ? ` marker-end="url(#arrow)"` : ""}/>`,
  );
}

function arrowPath(d, { stroke = C.line, sw = 1.4, dash = null, marker = true, fill = "none" } = {}) {
  add(
    `<path d="${d}" fill="${fill}" stroke="${stroke}" stroke-width="${sw}"${dash ? ` stroke-dasharray="${dash}"` : ""}${
      marker ? ` marker-end="url(#arrow)"` : ""
    }/>`,
  );
}

function outerGroup(x, y, w, h, title) {
  rect(x, y, w, h, { fill: C.panel, stroke: C.border, sw: 1.5, rx: 4 });
  text(x + w / 2, y + 27, title, { size: 15, weight: 700, fill: C.borderText });
}

function innerGroup(x, y, w, h, title, { bg = C.panel } = {}) {
  rect(x, y, w, h, { stroke: C.dashed, sw: 1.3, rx: 2, dash: "5 4" });
  if (title) {
    const width = title.length * 6.5 + 22;
    rect(x + w / 2 - width / 2, y - 9, width, 18, { fill: bg });
    text(x + w / 2, y + 4, title, { size: 12.5, weight: 600, fill: "#1f2937" });
  }
}

function badge(cx, cy, number) {
  add(`<circle cx="${cx}" cy="${cy}" r="11" fill="${C.ink}"/>`);
  text(cx, cy + 4, String(number), { size: 11, weight: 700, fill: "#ffffff" });
}

function icon(cx, top, { size = 54, color, mono, fontSize = 14, badgeNumber = null }) {
  const left = cx - size / 2;
  rect(left, top, size, size, { fill: color, rx: 10 });
  text(cx, top + size / 2 + fontSize * 0.36, mono, { size: fontSize, weight: 700, fill: "#ffffff" });
  if (badgeNumber !== null) {
    badge(left - 9, top + 7, badgeNumber);
  }
}

function node(cx, top, { size = 54, color, mono, name, sub = [], badgeNumber = null, fontSize = null, nameSize = 12.5, subSize = 10, subGap = 12 }) {
  icon(cx, top, { size, color, mono, fontSize: fontSize ?? Math.round(size * 0.26), badgeNumber });
  text(cx, top + size + 17, name, { size: nameSize, weight: 600, fill: "#1f2937" });
  sub.forEach((lineText, index) => text(cx, top + size + 31 + index * subGap, lineText, { size: subSize, fill: C.sub }));
}

function card(x, y, w, h, { color, mono, title, lines, badgeNumber = null }) {
  rect(x, y, w, h, { fill: C.card, stroke: "#e3ddd0", sw: 1.1, rx: 4 });
  icon(x + 37, y + 14, { size: 46, color, mono, fontSize: 12, badgeNumber });
  text(x + 72, y + 32, title, { size: 14, weight: 700, fill: "#1f2937", anchor: "start" });
  lines.forEach((lineText, index) => text(x + 72, y + 51 + index * 16, lineText, { size: 10.5, fill: "#5b6470", anchor: "start" }));
}

function schemaBlock(x, y, w, h, { color, name, lines }) {
  rect(x, y, w, h, { fill: "#f8f6ef", stroke: "#e3ddd0", sw: 1, rx: 3 });
  add(`<circle cx="${x + 14}" cy="${y + 15}" r="4" fill="${color}"/>`);
  text(x + 24, y + 19, name, { size: 10.5, weight: 700, fill: "#1f2937", font: MONO, anchor: "start" });
  lines.forEach((lineText, index) => text(x + 12, y + 33 + index * 12, lineText, { size: 9.8, fill: "#5b6470", anchor: "start" }));
}

function legendItem(x, y, number, label) {
  add(`<circle cx="${x + 9}" cy="${y - 4}" r="9" fill="${C.ink}"/>`);
  text(x + 9, y - 1, String(number), { size: 10, weight: 700, fill: "#ffffff" });
  text(x + 26, y, label, { size: 11, fill: "#374151", anchor: "start" });
}

function buildSvg() {
  rect(0, 0, W, H, { fill: C.board, rx: 0 });
  text(60, 78, "Santechture ERP - System Architecture", { size: 34, weight: 700, fill: "#0f172a", anchor: "start" });
  add(
    `<text x="60" y="107" font-family="${FONT}" font-size="13.5" fill="#1f2937">` +
      `${esc("Phase 1 complete · modular monolith on .NET 10 · PostgreSQL 16 · Redis 7 · React 19 - for module details see ")}` +
      `<tspan fill="#2563eb" text-decoration="underline">${esc("docs/phase-1-evidence.md")}</tspan></text>`,
  );

  // Front end
  outerGroup(50, 150, 390, 560, "front end");
  innerGroup(68, 200, 354, 490, "web SPA · React 19 + Vite 6");
  node(155, 258, { color: "#3b48cc", mono: "WEB", name: "Web screens (7)", sub: ["Login + MFA · Users · Roles", "Workflow · Approvals · Audit"], badgeNumber: 1 });
  node(335, 258, { color: "#7c4dff", mono: "AUTH", name: "Auth context", sub: ["JWT claims · refresh", "step-up token state"] });
  node(155, 388, { color: "#059669", mono: "RBAC", name: "PermissionGate", sub: ["hides / disables actions", "by permission key"] });
  node(335, 388, { color: "#e7157b", mono: "Aa", name: "Theme toggle", sub: ["light / dark palette", "persisted · no flash"] });
  node(155, 513, { color: "#ed7100", mono: "API", name: "API client", sub: ["openapi-fetch · typed client", "schema.d.ts"], badgeNumber: 2 });
  node(335, 513, { color: "#0f9d8f", mono: "RT", name: "Session refresh", sub: ["HttpOnly cookie · rotate", "reuse detection → revoke"] });
  rect(88, 640, 314, 30, { fill: "#f4f1e8", stroke: "#e3ddd0", sw: 1, rx: 4 });
  text(245, 659, "JWT kept in memory · CSP script-src 'self' · no tokens in localStorage", { size: 9.6, fill: C.muted });

  // Edge
  outerGroup(510, 240, 270, 440, "edge · NGINX 1.27");
  innerGroup(528, 295, 234, 360, "TLS · SPA · reverse proxy");
  node(645, 330, { size: 50, color: "#6f9e1f", mono: "TLS", name: "TLS 1.3 + SPA", sub: ["serves React dist/", "HSTS · security headers"], nameSize: 12, subSize: 9.5 });
  node(645, 432, { size: 50, color: "#3b48cc", mono: "NGX", name: "API reverse proxy", sub: ["/api/v1/* → api:8080", "/health · /openapi · /scalar"], badgeNumber: 3, nameSize: 12, subSize: 9.5 });
  node(645, 534, { size: 50, color: "#7c4dff", mono: "CSP", name: "Content security", sub: ["script-src 'self'", "frame-ancestors 'none'"], nameSize: 12, subSize: 9.5 });

  // Backend
  outerGroup(850, 150, 880, 980, "backend · .NET 10 modular monolith");
  innerGroup(870, 205, 840, 150, "api host · Santechture.Api");
  node(978, 246, { size: 50, color: "#3b48cc", mono: "API", name: "Minimal APIs", sub: ["/api/v1/* endpoints"], badgeNumber: 4 });
  node(1198, 246, { size: 50, color: "#7c4dff", mono: "JWT", name: "Auth + filters", sub: ["RS256 · perm · step-up"] });
  node(1418, 246, { size: 50, color: "#ed7100", mono: "ERR", name: "ProblemDetails", sub: ["code · traceId · correlation"] });
  node(1630, 246, { size: 50, color: "#0f9d8f", mono: "OBS", name: "Health · OpenAPI", sub: ["/health · /scalar · /metrics"] });

  innerGroup(870, 380, 840, 420, "modules & shared kernel");
  rect(890, 403, 800, 42, { fill: "#e8f3ef", stroke: "#0f766e", sw: 1.1, rx: 6 });
  text(1290, 429, "Composition root · Santechture.Composition - DbContext + AuditSaveChangesInterceptor + Redis + module registry", { size: 11.2, weight: 600, fill: "#115e59" });
  card(890, 465, 390, 120, {
    color: "#3b48cc", mono: "IAM", title: "IAM - identity & access", badgeNumber: 5,
    lines: ["Argon2id passwords · policy · reuse · lockout", "JWT RS256 15m · refresh rotation · reuse detection", "sessions ≤3 · idle 30m · absolute 8h · Redis denylist", "MFA TOTP · recovery codes · step-up · RBAC + SoD"],
  });
  card(1300, 465, 390, 120, {
    color: "#ed7100", mono: "WF", title: "Workflow - maker-checker", badgeNumber: 6,
    lines: ["versioned JSON definitions (v1, v2, …)", "sequential · parallel · conditional steps", "approvals inbox · approve/reject/return/delegate", "SLA due dates · escalation · outbox per step"],
  });
  card(890, 600, 390, 120, {
    color: "#dd344c", mono: "AUD", title: "Audit - hash chain", badgeNumber: 7,
    lines: ["EF SaveChanges interceptor (before/after, actor, IP)", "audit.append_event() · advisory lock · SHA-256 chain", "append-only trigger blocks UPDATE / DELETE / TRUNCATE", "verify endpoint · nightly checkpoint · outbox events"],
  });
  card(1300, 600, 390, 120, {
    color: "#0f9d8f", mono: "SHR", title: "Shared kernel + Composition", badgeNumber: 8,
    lines: ["gap-free numbers (PR/PO/GRN/INV/WF-YYYY-NNNNNN)", "AES-256-GCM field cipher (MFA secrets) · seeds", "module contract · correlation · health checks", "12 modules wired via Santechture.Composition"],
  });
  rect(890, 738, 800, 44, { fill: "#f7f6f1", stroke: "#b8bdc4", sw: 1.2, rx: 4, dash: "5 4" });
  text(1290, 758, "Phase 2 planned - Procurement · Inventory · Finance (GL) plug into the same modules,", { size: 10.8, fill: "#6b7280" });
  text(1290, 773, "permissions, workflow engine, audit chain and gap-free numbering", { size: 10.8, fill: "#6b7280" });

  innerGroup(870, 825, 840, 185, "worker host · Santechture.Worker");
  node(985, 869, { size: 50, color: "#3b48cc", mono: "OUT", name: "Outbox dispatcher", sub: ["every 5s · pending → processed", "retry up to 5 attempts"], badgeNumber: 11 });
  node(1290, 869, { size: 50, color: "#ed7100", mono: "ESC", name: "Workflow escalation", sub: ["every 15m · overdue tasks", "emits workflow.task.escalated"] });
  node(1595, 869, { size: 50, color: "#dd344c", mono: "VER", name: "Audit verifier", sub: ["every 24h · verify chain", "writes audit_checkpoints"] });
  text(1290, 1066, "Every write runs in one transaction with audit append (advisory xact lock) · JWT validation checks Redis denylist on every request", { size: 10.7, fill: C.muted });
  text(1290, 1088, "Audit payloads never copy secrets: passwordHash · secretEncrypted · recoveryCodeHashes · tokenHash · keyHash", { size: 10.7, fill: C.muted });

  // Delivery / CI
  outerGroup(1800, 150, 550, 300, "delivery · GitHub Actions");
  innerGroup(1820, 205, 510, 225, "ci.yml · 4 jobs on every push / PR");
  node(1895, 230, { size: 44, color: "#24292f", mono: "GH", name: "main + feature", sub: ["saliksalik/Santechture-ERP"], badgeNumber: 13, nameSize: 11.5, subSize: 9, subGap: 11 });
  node(2075, 230, { size: 44, color: "#7c4dff", mono: "API", name: "API job", sub: ["build · 33 unit · 32 integration", "coverage · OpenAPI export"], nameSize: 11.5, subSize: 9, subGap: 11 });
  node(2255, 230, { size: 44, color: "#3b48cc", mono: "WEB", name: "Web job", sub: ["typecheck · contract diff", "pnpm build"], nameSize: 11.5, subSize: 9, subGap: 11 });
  node(1895, 332, { size: 44, color: "#0f9d8f", mono: "E2E", name: "E2E job", sub: ["fresh docker stack", "5 Playwright tests"], nameSize: 11.5, subSize: 9, subGap: 11 });
  node(2075, 332, { size: 44, color: "#ed7100", mono: "IMG", name: "Images job", sub: ["docker compose build", "api · worker · nginx · scan-sim"], nameSize: 11.5, subSize: 9, subGap: 11 });
  rect(2188, 330, 134, 46, { fill: "#e8f5ec", stroke: "#6f9e1f", sw: 1.2, rx: 6 });
  text(2255, 350, "main: passing", { size: 11.5, weight: 700, fill: "#3f6212" });
  text(2255, 366, "run 50803337068", { size: 9.5, fill: "#4d7c0f" });
  // Data
  outerGroup(1800, 480, 550, 650, "data");
  innerGroup(1820, 530, 510, 365, "PostgreSQL 16 · 12 schemas");
  icon(1868, 555, { size: 46, color: "#336791", mono: "PG", fontSize: 12, badgeNumber: 9 });
  text(1902, 575, "PostgreSQL 16", { size: 14, weight: 700, fill: "#1f2937", anchor: "start" });
  text(1902, 590, "Npgsql 10 · EF Core 10 · snake_case · jsonb", { size: 9.6, fill: C.sub, anchor: "start" });
  schemaBlock(1834, 620, 482, 54, {
    color: "#3b48cc",
    name: "iam",
    lines: [
      "users · roles · permissions · user_roles · role_permissions · sessions · refresh_tokens",
      "mfa_secrets · access_grants · password_history · sod_rules · api_keys",
    ],
  });
  schemaBlock(1834, 681, 482, 54, {
    color: "#ed7100",
    name: "workflow",
    lines: [
      "workflow_definitions · workflow_instances · workflow_tasks · workflow_delegations",
      "versioned JSON steps · SLA due_at · delegation valid_to · task status",
    ],
  });
  schemaBlock(1834, 742, 482, 54, {
    color: "#dd344c",
    name: "audit",
    lines: [
      "audit_events (append-only trigger · hash chain) · audit_checkpoints · outbox_messages",
      "audit.append_event(jsonb) - advisory xact lock + SHA-256(prev_hash + canonical event)",
    ],
  });
  schemaBlock(1834, 803, 482, 54, {
    color: "#0f9d8f",
    name: "core",
    lines: [
      "companies · document_sequence (gap-free PR / PO / GRN / INV / MO / WO / JE / WF)",
      "Phase 2 planned schemas: procurement · inventory · finance",
    ],
  });

  innerGroup(1820, 912, 510, 198, "Redis 7 · ephemeral state");
  icon(1868, 946, { size: 46, color: "#dc382d", mono: "RD", fontSize: 12, badgeNumber: 10 });
  text(1902, 966, "Redis 7", { size: 14, weight: 700, fill: "#1f2937", anchor: "start" });
  text(1902, 981, "StackExchange.Redis · AbortOnConnectFail=false", { size: 9.6, fill: C.sub, anchor: "start" });
  [
    "iam:revoked:sid:{id} - session denylist (TTL until session expiry)",
    "iam:lockout:{email} - failed-login counter (15 min lockout)",
    "iam:mfa:challenge:{token} · iam:mfa:stepup:{token} - 5 min TTL",
    "health: /health/ready pings PostgreSQL + Redis",
  ].forEach((lineText, index) =>
    text(1846, 1014 + index * 16, lineText, { size: 10, fill: "#5b6470", anchor: "start", font: index === 3 ? FONT : MONO }),
  );

  // Observability
  outerGroup(830, 1170, 1520, 220, "observability & operations");
  innerGroup(852, 1212, 1476, 158, "traces · metrics · logs");
  node(985, 1238, { size: 46, color: "#425cc7", mono: "OTLP", name: "OTel Collector", sub: ["traces + metrics (OTLP)", "service: santechture-api"], badgeNumber: 12, nameSize: 12, subSize: 9.5, subGap: 11 });
  node(1240, 1238, { size: 46, color: "#e6522c", mono: "PROM", name: "Prometheus", sub: ["scrapes /metrics", "metrics + alert rules"], nameSize: 12, subSize: 9.5, subGap: 11 });
  node(1495, 1238, { size: 46, color: "#f46800", mono: "GRAF", name: "Grafana", sub: ["dashboards", "dev admin login"], nameSize: 12, subSize: 9.5, subGap: 11 });
  node(1750, 1238, { size: 46, color: "#0f9d8f", mono: "VEC", name: "Vector", sub: ["Docker JSON logs", "SIEM-ready pipeline"], nameSize: 12, subSize: 9.5, subGap: 11 });
  node(2005, 1238, { size: 46, color: "#475569", mono: "LOG", name: "Log store / SIEM", sub: ["central JSON logs", "correlation ids"], nameSize: 12, subSize: 9.5, subGap: 11 });
  line(1012, 1261, 1213, 1261, { marker: true });
  line(1267, 1261, 1468, 1261, { marker: true });
  line(1777, 1261, 1978, 1261, { marker: true });

  // Legend
  outerGroup(50, 1170, 750, 220, "numbered architecture map");
  innerGroup(68, 1212, 714, 162, null);
  const legendLeft = [
    [1, "Web SPA - 7 screens + light/dark theme"],
    [2, "API client + auth context (JWT, refresh)"],
    [3, "NGINX edge - TLS, SPA, API proxy, CSP"],
    [4, "API host - permission + step-up filters"],
    [5, "IAM - Argon2id, sessions, MFA, RBAC/SoD"],
    [6, "Workflow - definitions, approvals, SLA"],
    [7, "Audit - interceptor + SHA-256 hash chain"],
  ];
  const legendRight = [
    [8, "Shared - numbering, field cipher, seeds"],
    [9, "PostgreSQL 16 - schemas + append-only log"],
    [10, "Redis 7 - denylist, lockout, MFA tokens"],
    [11, "Worker - outbox, escalation, audit verify"],
    [12, "Observability - OTel, Prometheus, Grafana"],
    [13, "CI - API · Web · E2E · Images (passing)"],
  ];
  legendLeft.forEach(([number, label], index) => legendItem(88, 1236 + index * 21, number, label));
  legendRight.forEach(([number, label], index) => legendItem(440, 1236 + index * 21, number, label));

  // Connectors
  line(442, 450, 506, 450, { marker: true });
  line(782, 450, 846, 450, { marker: true });
  text(814, 440, "HTTP", { size: 9.5, fill: C.muted });
  line(1290, 357, 1290, 378, { marker: true });
  line(1732, 620, 1818, 620, { marker: true });
  text(1775, 609, "EF Core", { size: 9.5, fill: C.muted });
  line(1732, 1012, 1818, 1012, { marker: true });
  text(1775, 1001, "Redis", { size: 9.5, fill: C.muted });
  line(985, 1132, 985, 1168, { marker: true });
  text(996, 1156, "OTLP", { size: 9.5, fill: C.muted, anchor: "start" });
  arrowPath("M 1670 1132 L 1670 1150 L 1750 1150 L 1750 1168");
  text(1761, 1156, "JSON logs", { size: 9.5, fill: C.muted, anchor: "start" });

  // Footer
  rect(60, 1424, 30, 30, { fill: "#0f766e", rx: 7 });
  text(75, 1445, "S", { size: 18, weight: 700, fill: "#ffffff" });
  text(102, 1447, "SANTECHTURE ERP", { size: 19, weight: 700, fill: "#0f766e", anchor: "start", font: MONO, spacing: 1.5 });
  text(60, 1476, "© 2026 Santechture ERP · Phase 1 architecture - Identity · Workflow · Audit · built on .NET 10", { size: 11, fill: C.muted, anchor: "start" });
}

const defs = `<defs>
  <marker id="arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
    <path d="M 0 0 L 10 5 L 0 10 z" fill="${C.line}"/>
  </marker>
</defs>`;

async function main() {
  buildSvg();
  const outputDir = path.resolve("docs", "diagrams");
  fs.mkdirSync(outputDir, { recursive: true });
  const svgMarkup = `<svg xmlns="http://www.w3.org/2000/svg" width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">${defs}\n${svg.join("\n")}</svg>`;
  const svgPath = path.join(outputDir, "architecture.svg");
  fs.writeFileSync(svgPath, svgMarkup);
  const htmlPath = path.join(outputDir, "architecture.html");
  fs.writeFileSync(
    htmlPath,
    `<!doctype html><html><head><meta charset="utf-8"><title>Santechture ERP - System Architecture</title><style>html,body{margin:0;padding:0;background:${C.board}}svg{display:block}</style></head><body>${svgMarkup}</body></html>`,
  );
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: W, height: H }, deviceScaleFactor: 2 });
  const page = await context.newPage();
  await page.goto(`file:///${htmlPath.replace(/\\/g, "/")}`);
  await page.screenshot({ path: path.join(outputDir, "architecture.png"), fullPage: true });
  await browser.close();
  console.log(`Wrote ${path.relative(process.cwd(), outputDir)}/architecture.{svg,html,png}`);
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
