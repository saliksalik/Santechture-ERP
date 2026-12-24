namespace Santechture.Shared.Errors;

public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string MfaRequired = "AUTH_MFA_REQUIRED";
    public const string MfaInvalid = "AUTH_MFA_INVALID";
    public const string SessionRevoked = "AUTH_SESSION_REVOKED";
    public const string PasswordChangeRequired = "AUTH_PASSWORD_CHANGE_REQUIRED";
    public const string ApiKeyInvalid = "AUTH_API_KEY_INVALID";
    public const string Forbidden = "FORBIDDEN";
    public const string DutyConflict = "DUTY_CONFLICT";
    public const string RateLimited = "RATE_LIMITED";
    public const string NotFound = "NOT_FOUND";
    public const string TraceDuplicateScan = "TRACE_DUPLICATE_SCAN";
    public const string TraceUnknownUnit = "TRACE_UNKNOWN_UNIT";
    public const string TraceInvalidStage = "TRACE_INVALID_STAGE";
    public const string TraceOutOfSequence = "TRACE_OUT_OF_SEQUENCE";
    public const string TraceUnitClosed = "TRACE_UNIT_CLOSED";
    public const string TraceUnitConsumed = "TRACE_UNIT_CONSUMED";
    public const string HoldActive = "HOLD_ACTIVE";
    public const string QcGateBlocked = "QC_GATE_BLOCKED";
    public const string QcConfirmationRequired = "QC_CONFIRMATION_REQUIRED";
}
