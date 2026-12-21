using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Iam.Seeding;

public sealed class IamSeedContributor(SantechtureDbContext db, IPasswordHasher hasher) : ISeedContributor
{
    public const string DefaultAdminEmail = "admin@santechture.local";
    public const string DefaultAdminPassword = "Santechture#Admin2026";

    public static readonly Guid AdminUserId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid AdminRoleId = Guid.Parse("20000000-0000-0000-0000-000000000001");

    public static readonly (Guid Id, string Key, string Description)[] Permissions =
    [
        (Guid.Parse("10000000-0000-0000-0000-000000000001"), "iam.user.manage", "Create, update and disable users; assign roles"),
        (Guid.Parse("10000000-0000-0000-0000-000000000002"), "iam.role.manage", "Create roles and manage their permissions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000003"), "iam.session.read", "View active sessions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000004"), "iam.session.revoke", "Force logout a user session"),
        (Guid.Parse("10000000-0000-0000-0000-000000000005"), "iam.apikey.manage", "Create, rotate and revoke device API keys"),
        (Guid.Parse("10000000-0000-0000-0000-000000000006"), "audit.read", "Search the audit trail"),
        (Guid.Parse("10000000-0000-0000-0000-000000000007"), "audit.verify", "Verify the audit hash chain"),
        (Guid.Parse("10000000-0000-0000-0000-000000000008"), "workflow.definition.manage", "Manage workflow definitions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000009"), "workflow.task.read", "View own approval tasks"),
        (Guid.Parse("10000000-0000-0000-0000-000000000010"), "workflow.task.act", "Approve, reject, return or delegate tasks"),
        (Guid.Parse("10000000-0000-0000-0000-000000000011"), "procurement.vendor.manage", "Create and manage vendors"),
        (Guid.Parse("10000000-0000-0000-0000-000000000012"), "procurement.po.create", "Create purchase orders"),
        (Guid.Parse("10000000-0000-0000-0000-000000000013"), "procurement.grn.post", "Post goods receipts"),
        (Guid.Parse("10000000-0000-0000-0000-000000000014"), "finance.payment.propose", "Propose payments")
    ];

    public static readonly (string PermissionA, string PermissionB, string Description)[] SodRules =
    [
        ("procurement.vendor.manage", "finance.payment.propose", "A user cannot manage vendors and propose payments to them"),
        ("procurement.po.create", "procurement.grn.post", "A user cannot create purchase orders and post goods receipts"),
        ("procurement.po.create", "finance.payment.propose", "A user cannot create purchase orders and propose their payment")
    ];

    public int Order => 10;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingKeys = (await db.Set<Permission>().Select(p => p.Key).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var permission in Permissions)
        {
            if (!existingKeys.Contains(permission.Key))
            {
                db.Set<Permission>().Add(new Permission
                {
                    Id = permission.Id,
                    Key = permission.Key,
                    Description = permission.Description
                });
            }
        }

        var roleExists = await db.Set<Role>().AnyAsync(r => r.Id == AdminRoleId, cancellationToken);
        if (!roleExists)
        {
            db.Set<Role>().Add(new Role
            {
                Id = AdminRoleId,
                Name = "Administrator",
                Description = "Full platform access"
            });
        }

        var grantedPermissionIds = (await db.Set<RolePermission>()
            .Where(rp => rp.RoleId == AdminRoleId)
            .Select(rp => rp.PermissionId)
            .ToListAsync(cancellationToken)).ToHashSet();
        foreach (var permission in Permissions)
        {
            if (!grantedPermissionIds.Contains(permission.Id))
            {
                db.Set<RolePermission>().Add(new RolePermission { RoleId = AdminRoleId, PermissionId = permission.Id });
            }
        }

        var adminEmail = User.NormalizeEmail(DefaultAdminEmail);
        var adminExists = await db.Set<User>().AnyAsync(u => u.Id == AdminUserId, cancellationToken);
        if (!adminExists)
        {
            var now = DateTimeOffset.UtcNow;
            db.Set<User>().Add(new User
            {
                Id = AdminUserId,
                Email = adminEmail,
                FullName = "System Administrator",
                PasswordHash = hasher.Hash(DefaultAdminPassword),
                PasswordChangedAt = now,
                MustChangePassword = false,
                IsActive = true
            });
        }

        var hasAdminRole = await db.Set<UserRole>()
            .AnyAsync(ur => ur.UserId == AdminUserId && ur.RoleId == AdminRoleId, cancellationToken);
        if (!hasAdminRole)
        {
            db.Set<UserRole>().Add(new UserRole { UserId = AdminUserId, RoleId = AdminRoleId });
        }

        var existingSodPairs = (await db.Set<SodRule>()
            .Select(r => new { r.PermissionA, r.PermissionB })
            .ToListAsync(cancellationToken))
            .Select(r => $"{r.PermissionA}|{r.PermissionB}")
            .ToHashSet();
        foreach (var rule in SodRules)
        {
            if (!existingSodPairs.Contains($"{rule.PermissionA}|{rule.PermissionB}"))
            {
                db.Set<SodRule>().Add(new SodRule
                {
                    PermissionA = rule.PermissionA,
                    PermissionB = rule.PermissionB,
                    Description = rule.Description
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
