using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Services;

/// <summary>Device API keys for machine-to-machine endpoints (MES postback, CBM sensor gateway).</summary>
public sealed class ApiKeyService(SantechtureDbContext db)
{
    /// <summary>Closed catalogue of device API-key scopes. Unknown or wildcard scopes are rejected so a key can never outgrow its purpose.</summary>
    public static readonly string[] AllowedScopes =
    [
        "mes.postback",
        "maintenance.sensor",
        "trace.scan.write"
    ];

    public static string HashKey(string rawKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey.Trim()))).ToLowerInvariant();

    public async Task<List<ApiKeyResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var keys = await db.Set<ApiKey>().AsNoTracking().OrderByDescending(key => key.CreatedAt).Take(500).ToListAsync(cancellationToken);
        return keys.Select(Map).ToList();
    }

    public async Task<CreateApiKeyResponse> CreateAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
        {
            throw AppException.Validation("API key name is required and must be 120 characters or fewer.");
        }

        var scopes = (request.Scopes ?? [])
            .Select(scope => scope.Trim().ToLowerInvariant())
            .Where(scope => scope.Length > 0)
            .Distinct()
            .ToList();
        if (scopes.Count == 0)
        {
            throw AppException.Validation("At least one scope is required (for example mes.postback or maintenance.sensor).");
        }

        var unknown = scopes.Where(scope => !AllowedScopes.Contains(scope, StringComparer.Ordinal)).ToList();
        if (unknown.Count > 0)
        {
            throw AppException.Validation($"Unknown API key scope(s): {string.Join(", ", unknown)}. Allowed scopes: {string.Join(", ", AllowedScopes)}.");
        }

        var rawKey = $"serp_{Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}";
        var entity = new ApiKey
        {
            Name = name,
            KeyHash = HashKey(rawKey),
            Scopes = JsonSerializer.Serialize(scopes),
            ExpiresAt = request.ExpiresAt
        };
        db.Set<ApiKey>().Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return new CreateApiKeyResponse(Map(entity), rawKey);
    }

    public async Task<ApiKeyResponse> RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await db.Set<ApiKey>().SingleOrDefaultAsync(key => key.Id == id, cancellationToken)
            ?? throw AppException.NotFound("API key not found.");
        if (entity.RevokedAt is null)
        {
            entity.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Map(entity);
    }

    public async Task<ApiKey> RequireScopeAsync(string? rawKey, string requiredScope, CancellationToken cancellationToken = default)
    {
        var key = rawKey?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            throw InvalidKey();
        }

        var hash = HashKey(key);
        var now = DateTimeOffset.UtcNow;
        var entity = await db.Set<ApiKey>().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.KeyHash == hash && item.RevokedAt == null && (item.ExpiresAt == null || item.ExpiresAt > now),
                cancellationToken);
        if (entity is null)
        {
            throw InvalidKey();
        }

        var scopes = ParseScopes(entity.Scopes);
        if (!scopes.Contains(requiredScope, StringComparer.OrdinalIgnoreCase))
        {
            throw InvalidKey();
        }

        return entity;
    }

    private static List<string> ParseScopes(string scopes)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(scopes) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ApiKeyResponse Map(ApiKey key) =>
        new(
            key.Id,
            key.Name,
            ParseScopes(key.Scopes),
            key.ExpiresAt,
            key.RevokedAt,
            key.CreatedAt,
            key.RevokedAt is null && (key.ExpiresAt is null || key.ExpiresAt > DateTimeOffset.UtcNow));

    private static AppException InvalidKey() =>
        new(ErrorCodes.ApiKeyInvalid, 401, "Unauthorized", "A valid X-Api-Key device key with the required scope is required.");
}
