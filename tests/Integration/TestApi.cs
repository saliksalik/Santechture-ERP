using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;

namespace Santechture.Tests.Integration;

internal sealed record TestUser(Guid Id, string Email, Guid? CreatedRoleId = null);

internal sealed record ElevatedSession(
    TestUser User,
    string AccessToken,
    string StepUpToken,
    string Secret,
    IReadOnlyList<string> RecoveryCodes);

internal static class TestApi
{
    public const string Password = "Phase1#Password2026";
    public const string RefreshCookieName = "santechture.refresh";

    public static string Totp(string base32Secret) =>
        new Totp(Base32Encoding.ToBytes(base32Secret)).ComputeTotp();

    public static async Task<TestUser> CreateUserAsync(
        ApiFixture fixture,
        string[]? permissionKeys = null,
        bool administrator = false,
        string fullName = "Phase 1 Test User")
    {
        return await fixture.WithDbAsync(async (db, services) =>
        {
            var hasher = services.GetRequiredService<IPasswordHasher>();
            var id = Guid.CreateVersion7();
            var email = $"p1-{id:N}@santechture.local";
            Guid? roleId = null;
            if (administrator)
            {
                roleId = IamSeedContributor.AdminRoleId;
            }
            else if (permissionKeys is { Length: > 0 })
            {
                roleId = Guid.CreateVersion7();
                db.Set<Role>().Add(new Role { Id = roleId.Value, Name = $"Test Role {roleId:N}", Description = "Test role" });
                var permissions = await db.Set<Permission>().Where(p => permissionKeys.Contains(p.Key)).ToListAsync();
                permissions.Should().HaveCount(permissionKeys.Length);
                foreach (var permission in permissions)
                {
                    db.Set<RolePermission>().Add(new RolePermission { RoleId = roleId.Value, PermissionId = permission.Id });
                }
            }

            db.Set<User>().Add(new User
            {
                Id = id,
                Email = email,
                FullName = fullName,
                PasswordHash = hasher.Hash(Password),
                PasswordChangedAt = DateTimeOffset.UtcNow,
                IsActive = true
            });
            if (roleId is { } assignedRoleId)
            {
                db.Set<UserRole>().Add(new UserRole { UserId = id, RoleId = assignedRoleId });
            }

            await db.SaveChangesAsync();
            return new TestUser(id, email, roleId == IamSeedContributor.AdminRoleId ? null : roleId);
        });
    }

    public static Task CleanupUserAsync(ApiFixture fixture, TestUser user) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var tracked = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == user.Id);
            if (tracked is not null)
            {
                db.Set<User>().Remove(tracked);
            }

            if (user.CreatedRoleId is { } roleId)
            {
                var role = await db.Set<Role>().SingleOrDefaultAsync(r => r.Id == roleId);
                if (role is not null)
                {
                    db.Set<Role>().Remove(role);
                }
            }

            await db.SaveChangesAsync();
            return 0;
        });

    public static async Task<HttpResponseMessage> SendAsync(
        ApiFixture fixture,
        HttpMethod method,
        string url,
        string? accessToken = null,
        object? body = null,
        string? mfaToken = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (mfaToken is not null)
        {
            request.Headers.Add("X-MFA-Token", mfaToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await fixture.Client.SendAsync(request);
    }

    public static async Task<TokenResponse> LoginAsync(ApiFixture fixture, string email, string password = Password)
    {
        var response = await SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, password));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    public static async Task<ElevatedSession> CreateElevatedAdminAsync(ApiFixture fixture)
    {
        var user = await CreateUserAsync(fixture, administrator: true, fullName: "Test Administrator");
        var login = await SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, Password));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        token.MfaEnrollmentRequired.Should().BeTrue();

        var enroll = await SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/enroll", token.AccessToken);
        enroll.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrollment = (await enroll.Content.ReadFromJsonAsync<MfaEnrollResponse>())!;

        var confirm = await SendAsync(
            fixture,
            HttpMethod.Post,
            "/api/v1/auth/mfa/confirm",
            token.AccessToken,
            new MfaConfirmRequest(Totp(enrollment.Secret)));
        confirm.StatusCode.Should().Be(HttpStatusCode.OK);
        var confirmed = (await confirm.Content.ReadFromJsonAsync<MfaConfirmResponse>())!;

        var stepUp = await SendAsync(
            fixture,
            HttpMethod.Post,
            "/api/v1/auth/mfa/step-up",
            token.AccessToken,
            new MfaStepUpRequest(Totp(enrollment.Secret)));
        stepUp.StatusCode.Should().Be(HttpStatusCode.OK);
        var mfa = (await stepUp.Content.ReadFromJsonAsync<MfaStepUpResponse>())!;

        return new ElevatedSession(user, token.AccessToken, mfa.MfaToken, enrollment.Secret, confirmed.RecoveryCodes);
    }

    public static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public static string? GetSetCookieHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(v => v.StartsWith(RefreshCookieName + "=", StringComparison.Ordinal))
            : null;

    public static string CookieValue(HttpResponseMessage response)
    {
        var header = GetSetCookieHeader(response);
        header.Should().NotBeNull();
        return header![(RefreshCookieName.Length + 1)..].Split(';')[0];
    }

    public static JsonElement DecodeJwtPayload(string jwt)
    {
        var parts = jwt.Split('.');
        parts.Should().HaveCount(3);
        var base64 = parts[1].Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64))).RootElement.Clone();
    }

    public static void ShouldBeProblem(JsonElement problem, string code, int status)
    {
        problem.GetProperty("status").GetInt32().Should().Be(status);
        problem.GetProperty("code").GetString().Should().Be(code);
    }
}
