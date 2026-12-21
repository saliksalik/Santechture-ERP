using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Audit;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Services;

public sealed class IamAdminService(
    SantechtureDbContext db,
    IPasswordHasher hasher,
    PasswordPolicy passwordPolicy,
    SessionService sessions,
    SodService sod,
    AuditService audit)
{
    public Task<List<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default) =>
        db.Set<Permission>().AsNoTracking().OrderBy(p => p.Key)
            .Select(p => new PermissionResponse(p.Id, p.Key, p.Description))
            .ToListAsync(cancellationToken);

    public async Task<List<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var roles = await db.Set<Role>().AsNoTracking().OrderBy(r => r.Name).ToListAsync(cancellationToken);
        var permissions = await PermissionKeysByRoleAsync(cancellationToken);
        return roles.Select(role => ToRoleResponse(role, permissions.GetValueOrDefault(role.Id, []))).ToList();
    }

    public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw Validation("Role name is required.");
        }

        if (name.Length > 100)
        {
            throw Validation("Role name must be 100 characters or fewer.");
        }

        var lower = name.ToLower();
        if (await db.Set<Role>().AnyAsync(r => r.Name.ToLower() == lower, cancellationToken))
        {
            throw Validation($"A role named '{name}' already exists.");
        }

        var permissions = await ResolvePermissionsAsync(request.Permissions, cancellationToken);
        await sod.EnsureNoConflictAsync(permissions.Select(p => p.Key), cancellationToken);

        var role = new Role { Name = name, Description = Truncate(request.Description, 300) };
        db.Set<Role>().Add(role);
        foreach (var permission in permissions)
        {
            db.Set<RolePermission>().Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToRoleResponse(role, permissions.Select(p => p.Key).Order(StringComparer.Ordinal).ToList());
    }

    public async Task<RoleResponse> UpdateRolePermissionsAsync(
        Guid roleId,
        UpdateRolePermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var role = await db.Set<Role>().SingleOrDefaultAsync(r => r.Id == roleId, cancellationToken)
            ?? throw NotFound("Role");
        var permissions = await ResolvePermissionsAsync(request.Permissions, cancellationToken);
        var keys = permissions.Select(p => p.Key).ToList();
        await sod.EnsureNoConflictAsync(keys, cancellationToken);

        var assignedUserIds = await db.Set<UserRole>()
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .ToListAsync(cancellationToken);
        foreach (var userId in assignedUserIds)
        {
            var otherKeys = await UserPermissionKeysExcludingRoleAsync(userId, roleId, cancellationToken);
            await sod.EnsureNoConflictAsync(otherKeys.Concat(keys), cancellationToken);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var existing = await db.Set<RolePermission>().Where(rp => rp.RoleId == roleId).ToListAsync(cancellationToken);
        var existingIds = existing.Select(rp => rp.PermissionId).ToHashSet();
        var targetIds = permissions.Select(p => p.Id).ToHashSet();
        db.Set<RolePermission>().RemoveRange(existing.Where(rp => !targetIds.Contains(rp.PermissionId)));
        foreach (var permission in permissions.Where(p => !existingIds.Contains(p.Id)))
        {
            db.Set<RolePermission>().Add(new RolePermission { RoleId = roleId, PermissionId = permission.Id });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToRoleResponse(role, keys.Order(StringComparer.Ordinal).ToList());
    }

    public async Task<List<UserResponse>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await db.Set<User>().AsNoTracking().OrderBy(u => u.Email).ToListAsync(cancellationToken);
        var roles = await RoleNamesByUserAsync(cancellationToken);
        var mfaEnabled = (await db.Set<MfaSecret>().AsNoTracking()
            .Where(m => m.ConfirmedAt != null)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken)).ToHashSet();
        return users
            .Select(user => ToUserResponse(user, roles.GetValueOrDefault(user.Id, []), mfaEnabled.Contains(user.Id)))
            .ToList();
    }

    public async Task<UserResponse> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Any(char.IsWhiteSpace) || email.Length > 320)
        {
            throw Validation("A valid email address is required.");
        }

        var fullName = request.FullName?.Trim();
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 200)
        {
            throw Validation("Full name is required and must be 200 characters or fewer.");
        }

        var password = request.Password ?? string.Empty;
        var violations = passwordPolicy.Validate(password);
        if (violations.Count > 0)
        {
            throw new AppException(
                ErrorCodes.ValidationFailed,
                400,
                "Validation failed",
                $"Password does not meet policy: {string.Join(", ", violations)}.",
                extensions: new Dictionary<string, object?> { ["violations"] = violations });
        }

        var normalized = User.NormalizeEmail(email);
        if (await db.Set<User>().AnyAsync(u => u.Email == normalized, cancellationToken))
        {
            throw Validation("A user with this email already exists.");
        }

        var roles = await ResolveRolesAsync(request.Roles, cancellationToken);
        var roleKeys = await PermissionKeysForRolesAsync(roles.Select(r => r.Id), cancellationToken);
        await sod.EnsureNoConflictAsync(roleKeys, cancellationToken);

        var user = new User
        {
            Email = normalized,
            FullName = fullName,
            PasswordHash = hasher.Hash(password),
            PasswordChangedAt = DateTimeOffset.UtcNow,
            MustChangePassword = true,
            IsActive = true
        };
        db.Set<User>().Add(user);
        foreach (var role in roles)
        {
            db.Set<UserRole>().Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToUserResponse(user, roles.Select(r => r.Name).Order(StringComparer.Ordinal).ToList(), mfaEnabled: false);
    }

    public async Task<UserResponse> UpdateUserAsync(Guid userId, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw NotFound("User");
        if (request.FullName is not null)
        {
            var fullName = request.FullName.Trim();
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 200)
            {
                throw Validation("Full name is required and must be 200 characters or fewer.");
            }

            user.FullName = fullName;
        }

        var disabling = request.IsActive is false && user.IsActive;
        if (request.IsActive is { } active)
        {
            user.IsActive = active;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (disabling)
        {
            var revoked = await sessions.RevokeAllForUserAsync(userId, "user_disabled", cancellationToken);
            await audit.RecordAsync(
                "session.revoked_all",
                "user",
                userId.ToString(),
                after: new { userId, reason = "user_disabled", revoked },
                cancellationToken: cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        var roles = await RoleNamesByUserAsync(cancellationToken);
        var mfaEnabled = await db.Set<MfaSecret>().AnyAsync(m => m.UserId == userId && m.ConfirmedAt != null, cancellationToken);
        return ToUserResponse(user, roles.GetValueOrDefault(userId, []), mfaEnabled);
    }

    public async Task<UserResponse> AssignRolesAsync(Guid userId, AssignRolesRequest request, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw NotFound("User");
        var roles = await ResolveRolesAsync(request.Roles, cancellationToken);
        var roleKeys = await PermissionKeysForRolesAsync(roles.Select(r => r.Id), cancellationToken);
        var grantKeys = await ActiveGrantKeysAsync(userId, cancellationToken);
        await sod.EnsureNoConflictAsync(roleKeys.Concat(grantKeys), cancellationToken);

        var existing = await db.Set<UserRole>().Where(ur => ur.UserId == userId).ToListAsync(cancellationToken);
        var existingIds = existing.Select(ur => ur.RoleId).ToHashSet();
        var targetIds = roles.Select(r => r.Id).ToHashSet();
        db.Set<UserRole>().RemoveRange(existing.Where(ur => !targetIds.Contains(ur.RoleId)));
        foreach (var role in roles.Where(r => !existingIds.Contains(r.Id)))
        {
            db.Set<UserRole>().Add(new UserRole { UserId = userId, RoleId = role.Id });
        }

        await db.SaveChangesAsync(cancellationToken);
        var mfaEnabled = await db.Set<MfaSecret>().AnyAsync(m => m.UserId == userId && m.ConfirmedAt != null, cancellationToken);
        return ToUserResponse(user, roles.Select(r => r.Name).Order(StringComparer.Ordinal).ToList(), mfaEnabled);
    }

    private async Task<List<Permission>> ResolvePermissionsAsync(IReadOnlyList<string>? keys, CancellationToken cancellationToken)
    {
        var wanted = (keys ?? [])
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var found = await db.Set<Permission>().Where(p => wanted.Contains(p.Key)).ToListAsync(cancellationToken);
        var missing = wanted.Except(found.Select(p => p.Key), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw Validation($"Unknown permission(s): {string.Join(", ", missing)}.");
        }

        return found;
    }

    private async Task<List<Role>> ResolveRolesAsync(IReadOnlyList<string>? names, CancellationToken cancellationToken)
    {
        var wanted = (names ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var lowered = wanted.Select(name => name.ToLower()).ToList();
        var found = await db.Set<Role>().Where(r => lowered.Contains(r.Name.ToLower())).ToListAsync(cancellationToken);
        var missing = wanted
            .Where(name => !found.Any(role => string.Equals(role.Name, name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (missing.Count > 0)
        {
            throw Validation($"Unknown role(s): {string.Join(", ", missing)}.");
        }

        return found;
    }

    private Task<List<string>> PermissionKeysForRolesAsync(IEnumerable<Guid> roleIds, CancellationToken cancellationToken)
    {
        var ids = roleIds.ToList();
        return (
            from rolePermission in db.Set<RolePermission>()
            join permission in db.Set<Permission>() on rolePermission.PermissionId equals permission.Id
            where ids.Contains(rolePermission.RoleId)
            select permission.Key
        ).Distinct().ToListAsync(cancellationToken);
    }

    private Task<List<string>> ActiveGrantKeysAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return (
            from grant in db.Set<AccessGrant>()
            join permission in db.Set<Permission>() on grant.PermissionId equals permission.Id
            where grant.UserId == userId && grant.ValidFrom <= now && grant.ValidTo > now
            select permission.Key
        ).Distinct().ToListAsync(cancellationToken);
    }

    private async Task<List<string>> UserPermissionKeysExcludingRoleAsync(Guid userId, Guid excludedRoleId, CancellationToken cancellationToken)
    {
        var otherRoleKeys = await (
            from userRole in db.Set<UserRole>()
            join rolePermission in db.Set<RolePermission>() on userRole.RoleId equals rolePermission.RoleId
            join permission in db.Set<Permission>() on rolePermission.PermissionId equals permission.Id
            where userRole.UserId == userId && userRole.RoleId != excludedRoleId
            select permission.Key
        ).Distinct().ToListAsync(cancellationToken);
        var grantKeys = await ActiveGrantKeysAsync(userId, cancellationToken);
        return otherRoleKeys.Concat(grantKeys).ToList();
    }

    private async Task<Dictionary<Guid, List<string>>> RoleNamesByUserAsync(CancellationToken cancellationToken)
    {
        var pairs = await (
            from userRole in db.Set<UserRole>()
            join role in db.Set<Role>() on userRole.RoleId equals role.Id
            select new { userRole.UserId, role.Name }
        ).ToListAsync(cancellationToken);
        return pairs
            .GroupBy(pair => pair.UserId)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Name).Order(StringComparer.Ordinal).ToList());
    }

    private async Task<Dictionary<Guid, List<string>>> PermissionKeysByRoleAsync(CancellationToken cancellationToken)
    {
        var pairs = await (
            from rolePermission in db.Set<RolePermission>()
            join permission in db.Set<Permission>() on rolePermission.PermissionId equals permission.Id
            select new { rolePermission.RoleId, permission.Key }
        ).ToListAsync(cancellationToken);
        return pairs
            .GroupBy(pair => pair.RoleId)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList());
    }

    private static RoleResponse ToRoleResponse(Role role, IReadOnlyList<string> permissions) =>
        new(role.Id, role.Name, role.Description, permissions, role.CreatedAt, role.UpdatedAt);

    private static UserResponse ToUserResponse(User user, IReadOnlyList<string> roles, bool mfaEnabled) =>
        new(user.Id, user.Email, user.FullName, user.IsActive, user.MustChangePassword, mfaEnabled, roles, user.CreatedAt);

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed[..Math.Min(trimmed.Length, maxLength)];
    }

    private static AppException Validation(string detail) =>
        new(ErrorCodes.ValidationFailed, 400, "Validation failed", detail);

    private static AppException NotFound(string resource) =>
        new(ErrorCodes.NotFound, 404, "Not Found", $"{resource} not found.");
}
