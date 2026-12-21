namespace Santechture.Modules.Iam.Contracts;

public sealed record LoginRequest(string Email, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record TokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    bool MustChangePassword,
    bool MfaEnrollmentRequired);

public sealed record SessionResponse(
    Guid Id,
    string UserEmail,
    string UserFullName,
    string? IpAddress,
    string? UserAgent,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActiveAt,
    DateTimeOffset ExpiresAt,
    bool IsCurrent);

public sealed record AuthResult(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    bool MustChangePassword,
    bool MfaEnrollmentRequired,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt);
