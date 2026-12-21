using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Services;

public sealed class SodService(SantechtureDbContext db)
{
    public async Task<SodRule?> FindConflictAsync(IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default)
    {
        var keys = permissionKeys.ToHashSet(StringComparer.Ordinal);
        if (keys.Count < 2)
        {
            return null;
        }

        var rules = await db.Set<SodRule>().AsNoTracking().ToListAsync(cancellationToken);
        return rules.FirstOrDefault(rule =>
            (keys.Contains(rule.PermissionA) && keys.Contains(rule.PermissionB))
            || (keys.Contains(rule.PermissionB) && keys.Contains(rule.PermissionA)));
    }

    public async Task EnsureNoConflictAsync(IEnumerable<string> permissionKeys, CancellationToken cancellationToken = default)
    {
        var conflict = await FindConflictAsync(permissionKeys, cancellationToken);
        if (conflict is not null)
        {
            throw Conflict(conflict);
        }
    }

    public static AppException Conflict(SodRule rule) =>
        new(
            ErrorCodes.DutyConflict,
            StatusCodes.Status403Forbidden,
            "Separation of duties conflict",
            $"Combining '{rule.PermissionA}' with '{rule.PermissionB}' is not allowed: {rule.Description}.",
            extensions: new Dictionary<string, object?>
            {
                ["permissionA"] = rule.PermissionA,
                ["permissionB"] = rule.PermissionB
            });
}
