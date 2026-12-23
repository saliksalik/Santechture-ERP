namespace Santechture.Shared.Errors;

public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string MfaRequired = "AUTH_MFA_REQUIRED";
    public const string MfaInvalid = "AUTH_MFA_INVALID";
    public const string SessionRevoked = "AUTH_SESSION_REVOKED";
    public const string ApiKeyInvalid = "AUTH_API_KEY_INVALID";
    public const string Forbidden = "FORBIDDEN";
    public const string DutyConflict = "DUTY_CONFLICT";
    public const string RateLimited = "RATE_LIMITED";
    public const string NotFound = "NOT_FOUND";
}
