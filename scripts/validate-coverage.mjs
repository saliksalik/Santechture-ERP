import fs from "node:fs";

const EXPECTED_BASELINE_ROWS = 361;
const VALID_STATUSES = new Set(["Built", "Partial", "Out"]);
const REQUIRED_COLUMNS = ["req_id", "family", "area", "sub_category", "priority", "status", "module", "screen_or_endpoint", "evidence", "notes"];

const args = process.argv.slice(2);
const minRowsArg = args.find((arg) => arg.startsWith("--min-rows="));
const minRows = minRowsArg ? Number(minRowsArg.slice("--min-rows=".length)) : 0;
if (!Number.isInteger(minRows) || minRows < 0) {
  console.error("Invalid --min-rows value; expected a non-negative integer.");
  process.exit(1);
}
const file = args.find((arg) => !arg.startsWith("--")) ?? "docs/coverage-matrix.csv";

function parseCsv(text) {
  const rows = [];
  let row = [];
  let field = "";
  let inQuotes = false;
  for (let index = 0; index < text.length; index += 1) {
    const char = text[index];
    if (inQuotes) {
      if (char === '"' && text[index + 1] === '"') {
        field += '"';
        index += 1;
      } else if (char === '"') {
        inQuotes = false;
      } else {
        field += char;
      }
    } else if (char === '"') {
      inQuotes = true;
    } else if (char === ",") {
      row.push(field);
      field = "";
    } else if (char === "\n" || char === "\r") {
      if (char === "\r" && text[index + 1] === "\n") {
        index += 1;
      }
      row.push(field);
      field = "";
      if (row.some((value) => value.length > 0)) {
        rows.push(row);
      }
      row = [];
    } else {
      field += char;
    }
  }
  row.push(field);
  if (row.some((value) => value.length > 0)) {
    rows.push(row);
  }
  return rows;
}

if (!fs.existsSync(file)) {
  console.error(`Coverage matrix not found: ${file}`);
  process.exit(1);
}

const parsed = parseCsv(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
const [header, ...records] = parsed;
if (!header) {
  console.error("Coverage matrix is empty.");
  process.exit(1);
}
const missingColumns = REQUIRED_COLUMNS.filter((column) => !header.includes(column));
if (missingColumns.length > 0) {
  console.error(`Coverage matrix is missing columns: ${missingColumns.join(", ")}`);
  process.exit(1);
}

const columnIndex = Object.fromEntries(header.map((name, index) => [name, index]));
const errors = [];
const seenIds = new Set();
const counts = { Built: 0, Partial: 0, Out: 0 };
const missing = (value) => !value || value.trim() === "" || value.trim() === "—" || value.trim() === "-";

for (const [index, record] of records.entries()) {
  const get = (name) => (record[columnIndex[name]] ?? "").trim();
  const reqId = get("req_id");
  const status = get("status");
  if (!reqId) {
    errors.push(`Row ${index + 2}: missing req_id`);
    continue;
  }
  if (seenIds.has(reqId)) {
    errors.push(`Duplicate requirement id: ${reqId}`);
  }
  seenIds.add(reqId);
  if (!VALID_STATUSES.has(status)) {
    errors.push(`${reqId}: invalid status "${status}"`);
    continue;
  }
  counts[status] += 1;
  if (status === "Built" && (missing(get("module")) || missing(get("screen_or_endpoint")) || missing(get("evidence")))) {
    errors.push(`${reqId}: Built rows require module, screen_or_endpoint and evidence`);
  }
  if (status === "Partial" && missing(get("notes"))) {
    errors.push(`${reqId}: Partial rows require notes describing what is missing`);
  }
  if (status === "Out" && missing(get("notes"))) {
    errors.push(`${reqId}: Out rows require a written rationale in notes`);
  }
}

if (records.length < minRows) {
  errors.push(`Expected at least ${minRows} rows, found ${records.length}`);
}

if (errors.length > 0) {
  console.error("Coverage matrix validation failed:");
  for (const error of errors) {
    console.error(` - ${error}`);
  }
  process.exit(1);
}

console.log(`Coverage matrix valid: ${records.length} rows (Built ${counts.Built}, Partial ${counts.Partial}, Out ${counts.Out}).`);
if (records.length < EXPECTED_BASELINE_ROWS) {
  console.warn(`Note: ${records.length} curated rows present; the full ${EXPECTED_BASELINE_ROWS}-row baseline requires importing the external requirements spreadsheet.`);
}
