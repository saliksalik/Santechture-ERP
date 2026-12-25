export function isValidMfaCodeInput(code: string) {
  const trimmed = code.trim();
  return trimmed.length >= 6;
}
