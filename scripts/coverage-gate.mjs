import { collectCoverage } from "./lib/coverage.mjs";

const args = process.argv.slice(2);
const minArg = args.find((arg) => arg.startsWith("--min="));
const min = minArg ? Number(minArg.slice("--min=".length)) : 70;
const roots = args.filter((arg) => !arg.startsWith("--"));

if (!Number.isFinite(min) || min < 0 || min > 100) {
  console.error("Invalid --min value; expected a percentage between 0 and 100.");
  process.exit(1);
}

let result;
try {
  result = collectCoverage(roots);
} catch (error) {
  console.error(error.message);
  process.exit(1);
}

const domain = result.domain;
console.log(`Domain layer coverage: ${domain.assemblies} module assemblies, ${domain.covered}/${domain.total} lines = ${domain.percent.toFixed(1)}% (gate ${min}%)`);
if (domain.percent < min) {
  console.error(`Coverage gate failed: domain coverage ${domain.percent.toFixed(1)}% is below the ${min}% threshold.`);
  process.exit(1);
}

console.log("Coverage gate passed.");
