namespace Santechture.Modules.Iam.Contracts;

public sealed record ApiKeyResponse(
    Guid Id,
    string Name,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset CreatedAt,
    bool IsActive);

public sealed record CreateApiKeyRequest(string Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt);

public sealed record CreateApiKeyResponse(ApiKeyResponse ApiKey, string RawKey);
