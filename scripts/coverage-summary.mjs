import fs from "node:fs";
import path from "node:path";

const roots = process.argv.slice(2);
const rootsToScan = roots.length > 0 ? roots : ["artifacts/coverage"];

function walk(directory, files = []) {
  if (!fs.existsSync(directory)) {
    return files;
  }
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const fullPath = path.join(directory, entry.name);
    if (entry.isDirectory()) {
      walk(fullPath, files);
    } else if (entry.name === "coverage.cobertura.xml") {
      files.push(fullPath);
    }
  }
  return files;
}

const files = rootsToScan.flatMap((root) => walk(root));
if (files.length === 0) {
  console.error("No coverage.cobertura.xml files found.");
  process.exit(1);
}

const lines = new Map();
const packagePattern = /<package\s+name="([^"]+)"[^>]*>([\s\S]*?)<\/package>/g;
const classPattern = /<class\s+[^>]*filename="([^"]+)"[^>]*>([\s\S]*?)<\/class>/g;
const linePattern = /<line\s+number="(\d+)"\s+hits="(\d+)"/g;

for (const file of files) {
  const xml = fs.readFileSync(file, "utf8");
  for (const packageMatch of xml.matchAll(packagePattern)) {
    const packageName = packageMatch[1];
    for (const classMatch of packageMatch[2].matchAll(classPattern)) {
      const filename = classMatch[1];
      for (const lineMatch of classMatch[2].matchAll(linePattern)) {
        const key = `${packageName}|${filename}|${lineMatch[1]}`;
        lines.set(key, (lines.get(key) ?? false) || Number(lineMatch[2]) > 0);
      }
    }
  }
}

const byPackage = new Map();
for (const [key, covered] of lines) {
  const packageName = key.split("|")[0];
  const stats = byPackage.get(packageName) ?? { total: 0, covered: 0 };
  stats.total += 1;
  if (covered) {
    stats.covered += 1;
  }
  byPackage.set(packageName, stats);
}

let totalLines = 0;
let coveredLines = 0;
const rows = [...byPackage.entries()]
  .map(([name, stats]) => {
    totalLines += stats.total;
    coveredLines += stats.covered;
    return { name, ...stats, percent: (stats.covered / stats.total) * 100 };
  })
  .sort((left, right) => left.name.localeCompare(right.name));

console.log(`Merged ${files.length} coverage file(s)`);
console.log("");
console.log("| Assembly | Lines covered | Lines valid | Line coverage |");
console.log("|---|---:|---:|---:|");
for (const row of rows) {
  console.log(`| ${row.name} | ${row.covered} | ${row.total} | ${row.percent.toFixed(1)}% |`);
}
const overall = (coveredLines / totalLines) * 100;
console.log("");
console.log(`Overall merged line coverage: ${coveredLines}/${totalLines} = ${overall.toFixed(1)}%`);
