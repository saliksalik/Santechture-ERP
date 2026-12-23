// TEMPORARY (pre-deployment): static bypass codes the API also accepts for MFA prompts.
// Remove this helper and its bypass branch before production rollout.
export const devMfaBypassCodes = ["000", "000000"];

export function isValidMfaCodeInput(code: string) {
  const trimmed = code.trim();
  return trimmed.length >= 6 || devMfaBypassCodes.includes(trimmed);
}
