import http from "k6/http";
import { check, sleep } from "k6";
import { Counter } from "k6/metrics";

const BASE_URL = __ENV.BASE_URL ?? "https://localhost";
const ADMIN_EMAIL = __ENV.ADMIN_EMAIL ?? "admin@santechture.local";
const ADMIN_PASSWORD = __ENV.ADMIN_PASSWORD ?? "Santechture#Admin2026";
const MFA_CODE = __ENV.MFA_CODE;
if (!MFA_CODE) {
  throw new Error("MFA_CODE is required: provide a real TOTP code for the demo admin authenticator (dev bypass codes were removed).");
}
const API_KEY = __ENV.API_KEY ?? "serp-demo-device-key-2026";
const SCAN_VUS = Number(__ENV.SCAN_VUS ?? 25);
const MATCH_VUS = Number(__ENV.MATCH_VUS ?? 25);
const DURATION = __ENV.DURATION ?? "5m";

const unexpected = new Counter("unexpected_responses");

const stages = ["RECEIVING", "KITTING", "DISPATCH", "INSTALL", "TESTING", "ACCEPTANCE"];

// Expected business/edge statuses; recorded per-request via recordOutcome below.
http.setResponseCallback(http.expectedStatuses(200, 401, 409, 422));

export const options = {
  insecureSkipTLSVerify: true,
  scenarios: {
    scans: {
      executor: "constant-vus",
      vus: SCAN_VUS,
      duration: DURATION,
      exec: "scanTraffic",
    },
    match: {
      executor: "constant-vus",
      vus: MATCH_VUS,
      duration: DURATION,
      exec: "matchTraffic",
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    unexpected_responses: ["count==0"],
    checks: ["rate>0.99"],
    "http_req_duration{scenario:scans}": ["p(95)<300"],
    "http_req_duration{scenario:match}": ["p(95)<300"],
  },
  summaryTrendStats: ["avg", "min", "med", "max", "p(90)", "p(95)", "p(99)"],
};

function jsonHeaders(extra = {}) {
  return { "Content-Type": "application/json", ...extra };
}

function scanPayload(serial, stageCode, deviceId) {
  return {
    serial,
    stageCode,
    scanType: "out",
    year: null,
    deviceId,
    location: null,
    childSerials: null,
  };
}

function scanHeaders(idempotencyKey) {
  return jsonHeaders({
    "X-Api-Key": API_KEY,
    "Idempotency-Key": idempotencyKey,
  });
}

function recordOutcome(response, label, endpoint, acceptedStatuses) {
  const ok = acceptedStatuses.includes(response.status);
  check(response, { [label]: () => ok });
  if (!ok) {
    unexpected.add(1, { endpoint });
  }
}

export function setup() {
  const loginResponse = http.post(
    `${BASE_URL}/api/v1/auth/login`,
    JSON.stringify({ email: ADMIN_EMAIL, password: ADMIN_PASSWORD }),
    { headers: jsonHeaders() },
  );

  let accessToken = "";
  if (loginResponse.status === 200) {
    accessToken = loginResponse.json("accessToken");
  } else {
    const challengeToken = loginResponse.json("challengeToken");
    if (!challengeToken) {
      throw new Error(`Login did not return a token or MFA challenge: ${loginResponse.status} ${loginResponse.body}`);
    }
    const verifyResponse = http.post(
      `${BASE_URL}/api/v1/auth/mfa/verify`,
      JSON.stringify({ challengeToken, code: MFA_CODE }),
      { headers: jsonHeaders() },
    );
    if (verifyResponse.status !== 200) {
      throw new Error(`MFA verification failed: ${verifyResponse.status} ${verifyResponse.body}`);
    }
    accessToken = verifyResponse.json("accessToken");
  }

  const unitsResponse = http.get(`${BASE_URL}/api/v1/trace/units`, {
    headers: { Authorization: `Bearer ${accessToken}` },
  });
  if (unitsResponse.status !== 200) {
    throw new Error(`Unable to list trace units: ${unitsResponse.status} ${unitsResponse.body}`);
  }
  const units = unitsResponse.json() ?? [];
  const serials = units.slice(0, 10).map((unit) => unit.serial);
  if (serials.length === 0) {
    throw new Error("No trace units found; seed the demo profile before running the load smoke.");
  }

  // Warm up JIT/EF/connection pools before the measured window.
  http.get(`${BASE_URL}/api/v1/procurement/vendor-invoices`, { headers: { Authorization: `Bearer ${accessToken}` } });
  http.post(
    `${BASE_URL}/api/v1/trace/scans`,
    JSON.stringify(scanPayload(serials[0], stages[0], "k6-warmup")),
    { headers: scanHeaders(`k6-warmup-${Date.now()}`) },
  );

  return { accessToken, serials };
}

export function scanTraffic(data) {
  const serial = data.serials[Math.floor(Math.random() * data.serials.length)];
  const stageCode = stages[Math.floor(Math.random() * stages.length)];
  const response = http.post(
    `${BASE_URL}/api/v1/trace/scans`,
    JSON.stringify(scanPayload(serial, stageCode, "k6-load")),
    {
      headers: scanHeaders(`k6-${__VU}-${__ITER}-${Date.now()}-${Math.random().toString(36).slice(2)}`),
      tags: { endpoint: "trace-scan" },
    },
  );
  recordOutcome(response, "scan handled (200/409/422)", "trace-scan", [200, 409, 422]);
  sleep(1.0 + Math.random() * 1.0);
}

export function matchTraffic(data) {
  const response = http.get(`${BASE_URL}/api/v1/procurement/vendor-invoices`, {
    headers: { Authorization: `Bearer ${data.accessToken}` },
    tags: { endpoint: "three-way-match" },
  });
  recordOutcome(response, "three-way match list 200", "three-way-match", [200]);
  sleep(0.8 + Math.random() * 0.7);
}
