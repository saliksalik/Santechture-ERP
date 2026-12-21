import fs from "node:fs";
import path from "node:path";

export type E2eState = {
  adminEmail: string;
  adminPassword: string;
  adminSecret: string;
  roleName: string;
  approverEmail: string;
  approverInitialPassword: string;
  approverPassword: string;
};

const stateFile = path.resolve("e2e", ".state", "state.json");

export function saveState(state: E2eState) {
  fs.mkdirSync(path.dirname(stateFile), { recursive: true });
  fs.writeFileSync(stateFile, JSON.stringify(state, null, 2));
}

export function loadState(): E2eState {
  if (!fs.existsSync(stateFile)) {
    throw new Error("E2E state missing. Run `pnpm e2e` from web/ on a freshly reset stack (scripts/reset.sh).");
  }
  return JSON.parse(fs.readFileSync(stateFile, "utf8")) as E2eState;
}
