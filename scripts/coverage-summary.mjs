import { collectCoverage } from "./lib/coverage.mjs";

let result;
try {
  result = collectCoverage(process.argv.slice(2));
} catch (error) {
  console.error(error.message);
  process.exit(1);
}

console.log(`Merged ${result.files.length} coverage file(s)`);
console.log("");
console.log("| Assembly | Lines covered | Lines valid | Line coverage |");
console.log("|---|---:|---:|---:|");
for (const row of result.rows) {
  console.log(`| ${row.name} | ${row.covered} | ${row.total} | ${row.percent.toFixed(1)}% |`);
}
console.log("");
console.log(`Overall merged line coverage: ${result.overall.covered}/${result.overall.total} = ${result.overall.percent.toFixed(1)}%`);
