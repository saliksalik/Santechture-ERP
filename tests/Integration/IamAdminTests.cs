using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Seeding;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class IamAdminTests(ApiFixture fixture)
{
    [Fact]
    public async Task Permission_catalogue_and_role_admin_require_permissions_and_step_up()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        Guid? createdRoleId = null;
        try
        {
            var permissionsResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/permissions", admin.AccessToken);
            permissionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var permissions = (await permissionsResponse.Content.ReadFromJsonAsync<List<PermissionResponse>>())!;
            permissions.Should().HaveCount(IamSeedContributor.Permissions.Length);
            permissions.Select(p => p.Key).Should().Contain(["iam.role.manage", "workflow.task.act", "finance.payment.propose"]);

            var roleName = $"Finance Approver {Guid.NewGuid():N}";
            var withoutStepUp = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/roles",
                admin.AccessToken,
                new CreateRoleRequest(roleName, "Approves finance", ["audit.read"]));
            withoutStepUp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var stepUpProblem = await TestApi.ReadProblemAsync(withoutStepUp);
            TestApi.ShouldBeProblem(stepUpProblem, ErrorCodes.MfaRequired, 403);
            stepUpProblem.GetProperty("stepUpRequired").GetBoolean().Should().BeTrue();

            var createResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/roles",
                admin.AccessToken,
                new CreateRoleRequest(roleName, "Approves finance", ["audit.read", "workflow.task.read"]),
                admin.StepUpToken);
            createResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var role = (await createResponse.Content.ReadFromJsonAsync<RoleResponse>())!;
            createdRoleId = role.Id;
            role.Name.Should().Be(roleName);
            role.Permissions.Should().Equal("audit.read", "workflow.task.read");

            var duplicate = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/roles",
                admin.AccessToken,
                new CreateRoleRequest(roleName.ToUpperInvariant(), null, ["audit.read"]),
                admin.StepUpToken);
            duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(duplicate), ErrorCodes.ValidationFailed, 400);

            var unknown = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/roles",
                admin.AccessToken,
                new CreateRoleRequest($"{roleName}-x", null, ["does.not.exist"]),
                admin.StepUpToken);
            unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(unknown)).GetProperty("detail").GetString().Should().Contain("does.not.exist");

            var updateResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Put,
                $"/api/v1/roles/{role.Id}/permissions",
                admin.AccessToken,
                new UpdateRolePermissionsRequest(["audit.read", "workflow.task.read", "workflow.task.act"]),
                admin.StepUpToken);
            updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var updated = (await updateResponse.Content.ReadFromJsonAsync<RoleResponse>())!;
            updated.Permissions.Should().Equal("audit.read", "workflow.task.act", "workflow.task.read");

            var listResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/roles", admin.AccessToken);
            listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var roles = (await listResponse.Content.ReadFromJsonAsync<List<RoleResponse>>())!;
            roles.Should().Contain(r => r.Id == role.Id && r.Permissions.Count == 3);
            roles.Single(r => r.Id == IamSeedContributor.AdminRoleId).Permissions.Should().HaveCount(IamSeedContributor.Permissions.Length);
        }
        finally
        {
            if (createdRoleId is { } roleId)
            {
                await DeleteRoleAsync(roleId);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Sod_rules_block_conflicting_roles_and_role_assignments()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        var createdRoles = new List<Guid>();
        TestUser? createdUser = null;
        try
        {
            var conflictRole = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/roles",
                admin.AccessToken,
                new CreateRoleRequest($"Bad Combo {Guid.NewGuid():N}", null, ["procurement.po.create", "procurement.grn.post"]),
                admin.StepUpToken);
            conflictRole.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var conflictProblem = await TestApi.ReadProblemAsync(conflictRole);
            TestApi.ShouldBeProblem(conflictProblem, ErrorCodes.DutyConflict, 403);
            conflictProblem.GetProperty("permissionA").GetString().Should().Be("procurement.po.create");
            conflictProblem.GetProperty("permissionB").GetString().Should().Be("procurement.grn.post");

            var poRole = await CreateRoleAsync(admin, $"PO Creator {Guid.NewGuid():N}", ["procurement.po.create", "workflow.task.read"]);
            createdRoles.Add(poRole.Id);
            var payRole = await CreateRoleAsync(admin, $"Payment Proposer {Guid.NewGuid():N}", ["finance.payment.propose"]);
            createdRoles.Add(payRole.Id);

            var createUser = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/users",
                admin.AccessToken,
                new CreateUserRequest($"sod-{Guid.NewGuid():N}@santechture.local", "SoD User", TestApi.Password, [poRole.Name]));
            createUser.StatusCode.Should().Be(HttpStatusCode.OK);
            var user = (await createUser.Content.ReadFromJsonAsync<UserResponse>())!;
            createdUser = new TestUser(user.Id, user.Email);
            user.Roles.Should().Equal(poRole.Name);
            user.MustChangePassword.Should().BeTrue();

            var assignConflict = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/users/{user.Id}/roles",
                admin.AccessToken,
                new AssignRolesRequest([poRole.Name, payRole.Name]),
                admin.StepUpToken);
            assignConflict.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(assignConflict), ErrorCodes.DutyConflict, 403);

            var assignOk = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/users/{user.Id}/roles",
                admin.AccessToken,
                new AssignRolesRequest([poRole.Name]),
                admin.StepUpToken);
            assignOk.StatusCode.Should().Be(HttpStatusCode.OK);

            var baseRole = await CreateRoleAsync(admin, $"Base {Guid.NewGuid():N}", ["workflow.task.read"]);
            createdRoles.Add(baseRole.Id);
            var vendorRole = await CreateRoleAsync(admin, $"Vendor Manager {Guid.NewGuid():N}", ["procurement.vendor.manage"]);
            createdRoles.Add(vendorRole.Id);
            var both = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                $"/api/v1/users/{user.Id}/roles",
                admin.AccessToken,
                new AssignRolesRequest([baseRole.Name, vendorRole.Name]),
                admin.StepUpToken);
            both.StatusCode.Should().Be(HttpStatusCode.OK);

            var updateConflict = await TestApi.SendAsync(
                fixture,
                HttpMethod.Put,
                $"/api/v1/roles/{baseRole.Id}/permissions",
                admin.AccessToken,
                new UpdateRolePermissionsRequest(["workflow.task.read", "finance.payment.propose"]),
                admin.StepUpToken);
            updateConflict.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(updateConflict), ErrorCodes.DutyConflict, 403);
        }
        finally
        {
            if (createdUser is not null)
            {
                await TestApi.CleanupUserAsync(fixture, createdUser);
            }

            foreach (var roleId in createdRoles)
            {
                await DeleteRoleAsync(roleId);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task User_lifecycle_password_policy_change_password_and_disable_revokes_sessions()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        Guid? userId = null;
        try
        {
            var email = $"lifecycle-{Guid.NewGuid():N}@santechture.local";
            var weak = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/users",
                admin.AccessToken,
                new CreateUserRequest(email, "Lifecycle User", "weak", []));
            weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var weakProblem = await TestApi.ReadProblemAsync(weak);
            TestApi.ShouldBeProblem(weakProblem, ErrorCodes.ValidationFailed, 400);
            weakProblem.GetProperty("violations").EnumerateArray().Select(e => e.GetString()).Should().Contain("min_length");

            var created = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/users",
                admin.AccessToken,
                new CreateUserRequest(email, "Lifecycle User", TestApi.Password, []));
            created.StatusCode.Should().Be(HttpStatusCode.OK);
            var user = (await created.Content.ReadFromJsonAsync<UserResponse>())!;
            userId = user.Id;
            user.IsActive.Should().BeTrue();
            user.MustChangePassword.Should().BeTrue();
            user.Roles.Should().BeEmpty();

            var duplicate = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/users",
                admin.AccessToken,
                new CreateUserRequest(email.ToUpperInvariant(), "Duplicate", TestApi.Password, []));
            duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var loginResponse = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, TestApi.Password));
            loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var login = (await loginResponse.Content.ReadFromJsonAsync<TokenResponse>())!;
            login.MustChangePassword.Should().BeTrue();
            var accessToken = login.AccessToken;

            var wrongCurrent = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/change-password",
                accessToken,
                new ChangePasswordRequest("Wrong#Password2026", "Updated#Password2026"));
            wrongCurrent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(wrongCurrent), ErrorCodes.InvalidCredentials, 400);

            var weakNew = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/change-password",
                accessToken,
                new ChangePasswordRequest(TestApi.Password, "short"));
            weakNew.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var changed = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/change-password",
                accessToken,
                new ChangePasswordRequest(TestApi.Password, "Updated#Password2026"));
            changed.StatusCode.Should().Be(HttpStatusCode.OK);

            var reuse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/change-password",
                accessToken,
                new ChangePasswordRequest("Updated#Password2026", TestApi.Password));
            reuse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(reuse)).GetProperty("detail").GetString().Should().Contain("recently");

            var oldLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, TestApi.Password));
            oldLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            var newLoginResponse = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, "Updated#Password2026"));
            newLoginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var newLogin = (await newLoginResponse.Content.ReadFromJsonAsync<TokenResponse>())!;
            newLogin.MustChangePassword.Should().BeFalse();

            var disableNoStepUp = await TestApi.SendAsync(
                fixture,
                HttpMethod.Patch,
                $"/api/v1/users/{user.Id}",
                admin.AccessToken,
                new UpdateUserRequest(null, false));
            disableNoStepUp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var disable = await TestApi.SendAsync(
                fixture,
                HttpMethod.Patch,
                $"/api/v1/users/{user.Id}",
                admin.AccessToken,
                new UpdateUserRequest(null, false),
                admin.StepUpToken);
            disable.StatusCode.Should().Be(HttpStatusCode.OK);
            (await disable.Content.ReadFromJsonAsync<UserResponse>())!.IsActive.Should().BeFalse();

            var afterDisable = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/approvals", newLogin.AccessToken);
            afterDisable.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(afterDisable), ErrorCodes.SessionRevoked, 401);

            var disabledLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, "Updated#Password2026"));
            disabledLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var enable = await TestApi.SendAsync(
                fixture,
                HttpMethod.Patch,
                $"/api/v1/users/{user.Id}",
                admin.AccessToken,
                new UpdateUserRequest("Lifecycle User Renamed", true),
                admin.StepUpToken);
            enable.StatusCode.Should().Be(HttpStatusCode.OK);
            var enabledUser = (await enable.Content.ReadFromJsonAsync<UserResponse>())!;
            enabledUser.IsActive.Should().BeTrue();
            enabledUser.FullName.Should().Be("Lifecycle User Renamed");

            var relogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, "Updated#Password2026"));
            relogin.StatusCode.Should().Be(HttpStatusCode.OK);

            var list = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/users", admin.AccessToken);
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var users = (await list.Content.ReadFromJsonAsync<List<UserResponse>>())!;
            users.Should().Contain(u => u.Id == user.Id && u.FullName == "Lifecycle User Renamed" && u.IsActive);
        }
        finally
        {
            if (userId is { } id)
            {
                await DeleteUserAsync(id);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Time_bound_access_grants_are_unioned_until_expiry()
    {
        await fixture.EnsureSeededAsync();
        var user = await TestApi.CreateUserAsync(fixture, ["workflow.task.read"]);
        try
        {
            var baseline = await TestApi.LoginAsync(fixture, user.Email);
            TestApi.DecodeJwtPayload(baseline.AccessToken).GetProperty("perm").EnumerateArray()
                .Select(e => e.GetString()).Should().BeEquivalentTo(["workflow.task.read"]);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events", baseline.AccessToken)).StatusCode
                .Should().Be(HttpStatusCode.Forbidden);

            var grantId = await fixture.WithDbAsync(async (db, _) =>
            {
                var permission = await db.Set<Permission>().SingleAsync(p => p.Key == "audit.read");
                var grant = new AccessGrant
                {
                    UserId = user.Id,
                    PermissionId = permission.Id,
                    ValidFrom = DateTimeOffset.UtcNow.AddHours(-1),
                    ValidTo = DateTimeOffset.UtcNow.AddHours(1)
                };
                db.Set<AccessGrant>().Add(grant);
                await db.SaveChangesAsync();
                return grant.Id;
            });

            var granted = await TestApi.LoginAsync(fixture, user.Email);
            TestApi.DecodeJwtPayload(granted.AccessToken).GetProperty("perm").EnumerateArray()
                .Select(e => e.GetString()).Should().BeEquivalentTo(["workflow.task.read", "audit.read"]);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events", granted.AccessToken)).StatusCode
                .Should().Be(HttpStatusCode.OK);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var grant = await db.Set<AccessGrant>().SingleAsync(g => g.Id == grantId);
                grant.ValidTo = DateTimeOffset.UtcNow.AddHours(-1);
                await db.SaveChangesAsync();
                return 0;
            });

            var expired = await TestApi.LoginAsync(fixture, user.Email);
            TestApi.DecodeJwtPayload(expired.AccessToken).GetProperty("perm").EnumerateArray()
                .Select(e => e.GetString()).Should().BeEquivalentTo(["workflow.task.read"]);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events", expired.AccessToken)).StatusCode
                .Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, user);
        }
    }

    private async Task<RoleResponse> CreateRoleAsync(ElevatedSession admin, string name, string[] permissions)
    {
        var response = await TestApi.SendAsync(
            fixture,
            HttpMethod.Post,
            "/api/v1/roles",
            admin.AccessToken,
            new CreateRoleRequest(name, "test role", permissions),
            admin.StepUpToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<RoleResponse>())!;
    }

    private Task DeleteRoleAsync(Guid roleId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var role = await db.Set<Role>().SingleOrDefaultAsync(r => r.Id == roleId);
            if (role is not null)
            {
                db.Set<Role>().Remove(role);
                await db.SaveChangesAsync();
            }

            return 0;
        });

    private Task DeleteUserAsync(Guid userId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId);
            if (user is not null)
            {
                db.Set<User>().Remove(user);
                await db.SaveChangesAsync();
            }

            return 0;
        });
}
