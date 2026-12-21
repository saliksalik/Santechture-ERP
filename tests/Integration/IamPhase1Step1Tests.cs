using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Seeding;
using Santechture.Shared.Seeding;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class IamPhase1Step1Tests(ApiFixture fixture)
{
    [Fact]
    public async Task Iam_seed_creates_permission_catalogue_admin_role_and_admin_user()
    {
        await fixture.WithDbAsync(async (db, services) =>
        {
            await services.GetRequiredService<Seeder>().SeedAsync();

            (await db.Set<Permission>().CountAsync()).Should().Be(IamSeedContributor.Permissions.Length);
            (await db.Set<Permission>().Select(p => p.Key).ToListAsync())
                .Should().Contain(["iam.user.manage", "iam.role.manage", "audit.read", "audit.verify", "workflow.task.act"]);
            (await db.Set<Role>().AnyAsync(r => r.Id == IamSeedContributor.AdminRoleId && r.Name == "Administrator")).Should().BeTrue();
            (await db.Set<RolePermission>().CountAsync(rp => rp.RoleId == IamSeedContributor.AdminRoleId))
                .Should().Be(IamSeedContributor.Permissions.Length);

            var admin = await db.Set<User>().SingleAsync(u => u.Id == IamSeedContributor.AdminUserId);
            admin.Email.Should().Be(User.NormalizeEmail(IamSeedContributor.DefaultAdminEmail));
            admin.IsActive.Should().BeTrue();
            services.GetRequiredService<IPasswordHasher>().Verify(admin.PasswordHash, IamSeedContributor.DefaultAdminPassword).Should().BeTrue();
            (await db.Set<UserRole>().CountAsync(ur => ur.UserId == admin.Id && ur.RoleId == IamSeedContributor.AdminRoleId)).Should().Be(1);

            return 0;
        });
    }

    [Fact]
    public async Task Iam_seed_is_idempotent()
    {
        await fixture.WithDbAsync(async (db, services) =>
        {
            var seeder = services.GetRequiredService<Seeder>();
            await seeder.SeedAsync();
            await seeder.SeedAsync();

            (await db.Set<Permission>().CountAsync()).Should().Be(IamSeedContributor.Permissions.Length);
            (await db.Set<Role>().CountAsync(r => r.Id == IamSeedContributor.AdminRoleId)).Should().Be(1);
            (await db.Set<RolePermission>().CountAsync(rp => rp.RoleId == IamSeedContributor.AdminRoleId))
                .Should().Be(IamSeedContributor.Permissions.Length);
            (await db.Set<User>().CountAsync(u => u.Id == IamSeedContributor.AdminUserId)).Should().Be(1);
            (await db.Set<UserRole>().CountAsync(ur => ur.UserId == IamSeedContributor.AdminUserId)).Should().Be(1);

            return 0;
        });
    }

    [Fact]
    public async Task Password_reuse_checker_detects_a_previous_password()
    {
        await fixture.WithDbAsync(async (db, services) =>
        {
            var hasher = services.GetRequiredService<IPasswordHasher>();
            var userId = Guid.CreateVersion7();
            db.Set<User>().Add(new User
            {
                Id = userId,
                Email = $"reuse-{userId:N}@santechture.local",
                FullName = "Reuse Test",
                PasswordHash = hasher.Hash("Current#Password2026"),
                PasswordChangedAt = DateTimeOffset.UtcNow
            });
            db.Set<PasswordHistory>().Add(new PasswordHistory
            {
                UserId = userId,
                PasswordHash = hasher.Hash("Previous#Password2025"),
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-10)
            });
            await db.SaveChangesAsync();

            try
            {
                var checker = services.GetRequiredService<PasswordReuseChecker>();

                (await checker.WasUsedBeforeAsync(userId, "Previous#Password2025")).Should().BeTrue();
                (await checker.WasUsedBeforeAsync(userId, "BrandNew#Password2027")).Should().BeFalse();
            }
            finally
            {
                var tracked = await db.Set<User>().SingleAsync(u => u.Id == userId);
                db.Set<User>().Remove(tracked);
                await db.SaveChangesAsync();
            }

            return 0;
        });
    }

    [Fact]
    public async Task Login_lockout_locks_after_max_failures_and_resets()
    {
        await fixture.WithDbAsync(async (_, services) =>
        {
            var lockout = services.GetRequiredService<LoginLockout>();
            var email = $"lockout-{Guid.NewGuid():N}@santechture.local";
            var maxFailures = services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value.MaxFailedAttempts;

            (await lockout.IsLockedAsync(email)).Should().BeFalse();
            for (var attempt = 1; attempt <= maxFailures; attempt++)
            {
                var count = await lockout.RegisterFailureAsync(email);
                count.Should().Be(attempt);
                (await lockout.IsLockedAsync(email)).Should().Be(attempt >= maxFailures);
            }

            await lockout.ResetAsync(email);
            (await lockout.IsLockedAsync(email)).Should().BeFalse();

            return 0;
        });
    }
}
