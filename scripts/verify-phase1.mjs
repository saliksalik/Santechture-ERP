import crypto from "node:crypto";

const BASE = process.env.BASE_URL ?? "https://localhost";

function assert(condition, message) {
  if (!condition) {
    throw new Error(`ASSERTION FAILED: ${message}`);
  }
}

function log(message) {
  console.log(`OK  ${message}`);
}

async function call(method, path, { token, mfaToken, body, cookie } = {}) {
  const headers = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  if (mfaToken) headers["X-MFA-Token"] = mfaToken;
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (cookie) headers.Cookie = cookie;
  const response = await fetch(`${BASE}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const text = await response.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  return { status: response.status, json, text, headers: response.headers };
}

function base32Decode(input) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = "";
  for (const char of input.toUpperCase().replace(/=+$/u, "")) {
    bits += alphabet.indexOf(char).toString(2).padStart(5, "0");
  }
  const bytes = [];
  for (let index = 0; index + 8 <= bits.length; index += 8) {
    bytes.push(parseInt(bits.slice(index, index + 8), 2));
  }
  return Buffer.from(bytes);
}

function totp(secret) {
  const key = base32Decode(secret);
  const counter = Math.floor(Date.now() / 1000 / 30);
  const buffer = Buffer.alloc(8);
  buffer.writeBigUInt64BE(BigInt(counter));
  const hmac = crypto.createHmac("sha1", key).update(buffer).digest();
  const offset = hmac[hmac.length - 1] & 0xf;
  const code = (((hmac[offset] & 0x7f) << 24) | (hmac[offset + 1] << 16) | (hmac[offset + 2] << 8) | hmac[offset + 3]) % 1000000;
  return String(code).padStart(6, "0");
}

function jwtPayload(token) {
  const segment = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
  return JSON.parse(Buffer.from(segment, "base64").toString("utf8"));
}

async function main() {
  const page = await call("GET", "/");
  assert(page.status === 200 && page.text.includes('id="root"'), "frontend is served by nginx");
  const asset = page.text.match(/src="(\/assets\/[^"]+\.js)"/);
  assert(asset, "frontend bundle is referenced");
  assert((await call("GET", asset[1])).status === 200, "frontend bundle loads");
  log("frontend served by nginx with built assets");

  let response = await call("POST", "/api/v1/auth/login", {
    body: { email: "admin@santechture.local", password: "Santechture#Admin2026" },
  });
  assert(response.status === 200, `admin login returns 200 (got ${response.status})`);
  assert(response.json.mfaEnrollmentRequired === true, "admin is prompted to enroll MFA");
  assert((response.headers.get("set-cookie") ?? "").toLowerCase().includes("httponly"), "refresh cookie is HttpOnly");
  const adminToken = response.json.accessToken;

  response = await call("POST", "/api/v1/auth/mfa/enroll", { token: adminToken });
  assert(response.status === 200 && response.json.secret, "MFA enrollment returns secret and provisioning URI");
  assert(response.json.provisioningUri.startsWith("otpauth://totp/"), "provisioning URI is otpauth totp");
  const secret = response.json.secret;
  response = await call("POST", "/api/v1/auth/mfa/confirm", { token: adminToken, body: { code: totp(secret) } });
  assert(response.status === 200 && response.json.recoveryCodes.length === 8, "MFA confirm returns 8 recovery codes");
  log("admin enrolled TOTP and received hashed recovery codes");

  response = await call("POST", "/api/v1/auth/mfa/step-up", { token: adminToken, body: { code: totp(secret) } });
  assert(response.status === 200 && response.json.mfaToken, "step-up token issued");
  const stepUp = response.json.mfaToken;
  log("admin obtained short-lived step-up token");

  response = await call("POST", "/api/v1/roles", {
    token: adminToken,
    body: { name: "Finance Approver", description: "Phase 1 demo role", permissions: ["workflow.task.read", "workflow.task.act"] },
  });
  assert(response.status === 403 && response.json.code === "AUTH_MFA_REQUIRED", "role creation without step-up is rejected");
  response = await call("POST", "/api/v1/roles", {
    token: adminToken,
    mfaToken: stepUp,
    body: { name: "Finance Approver", description: "Phase 1 demo role", permissions: ["workflow.task.read", "workflow.task.act"] },
  });
  assert(response.status === 200 && response.json.name === "Finance Approver" && response.json.permissions.length === 2, "admin created role with two permissions");
  const role = response.json;
  log(`admin created role ${role.name} with ${role.permissions.length} permissions`);

  response = await call("POST", "/api/v1/roles", {
    token: adminToken,
    mfaToken: stepUp,
    body: { name: "Bad Duty Combo", permissions: ["procurement.po.create", "procurement.grn.post"] },
  });
  assert(response.status === 403 && response.json.code === "DUTY_CONFLICT", "conflicting role permissions are rejected");
  log("separation-of-duties rejected conflicting pair with DUTY_CONFLICT");

  const approverEmail = "approver@santechture.local";
  const initialPassword = "Approver#Initial2026";
  response = await call("POST", "/api/v1/users", {
    token: adminToken,
    body: { email: approverEmail, fullName: "Second Approver", password: initialPassword, roles: ["Finance Approver"] },
  });
  assert(response.status === 200 && response.json.roles.includes("Finance Approver"), "admin created second user with role");
  const approverUser = response.json;
  log(`admin created user ${approverEmail} with role Finance Approver`);

  response = await call("POST", "/api/v1/workflow-instances", {
    token: adminToken,
    body: { title: "Demo purchase request", payload: { amount: 1500 } },
  });
  assert(response.status === 200 && response.json.status === "pending", "sample document submitted");
  assert(/^WF-\d{4}-\d{6}$/u.test(response.json.documentNo), "workflow document number is gap-free formatted");
  assert(response.json.tasks.length === 1 && response.json.tasks[0].status === "open", "workflow task created");
  const instance = response.json;
  log(`submitted sample document ${instance.documentNo}`);

  response = await call("POST", "/api/v1/auth/login", { body: { email: approverEmail, password: initialPassword } });
  assert(response.status === 200 && response.json.mustChangePassword === true, "second user signs in with forced password change flag");
  let approverToken = response.json.accessToken;
  const updatedPassword = "Approver#Updated2026";
  response = await call("POST", "/api/v1/auth/change-password", {
    token: approverToken,
    body: { currentPassword: initialPassword, newPassword: updatedPassword },
  });
  assert(response.status === 200, "second user changed password");
  response = await call("POST", "/api/v1/auth/login", { body: { email: approverEmail, password: updatedPassword } });
  assert(response.status === 200 && response.json.mustChangePassword === false, "second user logs in with new password");
  approverToken = response.json.accessToken;
  log("second user changed password and signed in again");

  response = await call("POST", `/api/v1/approvals/${instance.tasks[0].id}/approve`, {
    token: adminToken,
    body: { reason: "self approval" },
  });
  assert(response.status === 403 && response.json.code === "DUTY_CONFLICT", "creator cannot approve own request");
  log("maker-checker blocked creator self-approval");

  response = await call("GET", "/api/v1/approvals?assignee=me", { token: approverToken });
  assert(response.status === 200 && response.json.some((task) => task.id === instance.tasks[0].id), "task visible in approver inbox");
  response = await call("POST", `/api/v1/approvals/${instance.tasks[0].id}/approve`, {
    token: approverToken,
    body: { reason: "Approved in demo" },
  });
  assert(response.status === 200, "approver approved task");
  response = await call("GET", `/api/v1/workflow-instances/${instance.id}`, { token: approverToken });
  assert(response.status === 200 && response.json.status === "approved", "workflow instance approved");
  assert(response.json.tasks[0].actedByEmail === approverEmail, "approval history shows approver email");
  log("second user approved the request from Approvals Inbox");

  response = await call("GET", "/api/v1/audit/events?page=1&pageSize=200", { token: adminToken });
  assert(response.status === 200 && response.json.total >= 8, "audit trail has events");
  const actions = new Set(response.json.items.map((item) => item.action));
  for (const action of ["auth.login_succeeded", "mfa.confirmed", "role.created", "user.created", "workflow_instance.created", "workflow_task.created", "workflow_task.updated", "workflow_instance.updated"]) {
    assert(actions.has(action), `audit chain contains ${action}`);
  }
  response = await call("POST", "/api/v1/audit/verify", { token: adminToken });
  assert(response.status === 200 && response.json.verified === true, "audit chain verifies");
  const verified = response.json;
  log(`audit chain verified: ${verified.eventCount} events, head ${verified.headHash.slice(0, 16)}...`);

  response = await call("GET", "/api/v1/sessions", { token: adminToken });
  assert(response.status === 200, "sessions listed");
  const approverSessionId = jwtPayload(approverToken).sid;
  const targetSession = response.json.find((session) => session.id === approverSessionId);
  assert(targetSession && targetSession.userEmail === approverEmail, "approver session visible in monitor");
  response = await call("DELETE", `/api/v1/sessions/${targetSession.id}`, { token: adminToken });
  assert(response.status === 204, "admin force-logout succeeded");
  response = await call("GET", "/api/v1/approvals?assignee=me", { token: approverToken });
  assert(response.status === 401 && response.json.code === "AUTH_SESSION_REVOKED", "revoked session rejected immediately");
  log("admin revoked approver session and next request returned 401");

  response = await call("POST", "/api/v1/auth/login", {
    body: { email: "admin@santechture.local", password: "Santechture#Admin2026" },
  });
  assert(response.status === 401 && response.json.code === "AUTH_MFA_REQUIRED" && response.json.challengeToken, "admin login now requires MFA challenge");
  response = await call("POST", "/api/v1/auth/mfa/verify", {
    body: { challengeToken: response.json.challengeToken, code: totp(secret) },
  });
  assert(response.status === 200 && response.json.accessToken, "MFA challenge verified");
  log("admin login requires and passes TOTP challenge");

  console.log("\nPHASE 1 DEMO OK");
  console.log(JSON.stringify({
    roleId: role.id,
    approverUserId: approverUser.id,
    documentNo: instance.documentNo,
    auditEvents: verified.eventCount,
    headHash: verified.headHash,
  }, null, 2));
}

main().catch((error) => {
  console.error("DEMO FAILED:", error);
  process.exit(1);
});
