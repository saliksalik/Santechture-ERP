using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Services;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class Phase6HardeningTests(ApiFixture fixture)
{
    [Fact]
    public async Task Security_headers_cookies_cors_and_error_contracts()
    {
        await fixture.EnsureSeededAsync();
        var health = await fixture.Client.GetAsync("/health/live");
        health.StatusCode.Should().Be(HttpStatusCode.OK);
        Header(health, "X-Content-Type-Options").Should().Be("nosniff");
        Header(health, "X-Frame-Options").Should().Be("DENY");
        Header(health, "Referrer-Policy").Should().Be("no-referrer");
        Header(health, "Permissions-Policy").Should().Contain("camera=()");
        Header(health, "Cross-Origin-Opener-Policy").Should().Be("same-origin");

        using var correlated = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        correlated.Headers.Add("X-Correlation-ID", "phase6-corr-001");
        var correlatedResponse = await fixture.Client.SendAsync(correlated);
        correlatedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        Header(correlatedResponse, "X-Correlation-ID").Should().Be("phase6-corr-001");

        var unauthenticated = await fixture.Client.GetAsync("/api/v1/sales/customers");
        unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        Header(unauthenticated, "Cache-Control").Should().Contain("no-store");
        var body = await unauthenticated.Content.ReadAsStringAsync();
        body.Should().NotContain("Exception");
        body.Should().NotContain("   at ");
        var problem = JsonDocument.Parse(body).RootElement.Clone();
        TestApi.ShouldBeProblem(problem, "AUTH_SESSION_REVOKED", 401);

        using var crossOrigin = new HttpRequestMessage(HttpMethod.Get, "/api/v1/sales/customers");
        crossOrigin.Headers.Add("Origin", "https://evil.example");
        var crossOriginResponse = await fixture.Client.SendAsync(crossOrigin);
        crossOriginResponse.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();

        var user = await TestApi.CreateUserAsync(fixture, ["sales.customer.manage"], fullName: "Phase6 Cookie Tester");
        try
        {
            var login = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            login.StatusCode.Should().Be(HttpStatusCode.OK);
            var cookie = TestApi.GetSetCookieHeader(login);
            cookie.Should().NotBeNull();
            cookie!.Should().Contain("httponly");
            cookie.Should().Contain("samesite=strict");
            cookie.Should().Contain("path=/api/v1/auth");
            login.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, user);
        }
    }

    [Fact]
    public async Task Forced_password_mfa_enrollment_and_inactive_users_are_gated()
    {
        await fixture.EnsureSeededAsync();
        var hasher = fixture.Services.GetRequiredService<IPasswordHasher>();
        var userId = Guid.CreateVersion7();
        var email = $"gate-{userId:N}@santechture.local";
        const string initialPassword = "Gate#Initial2026";
        const string updatedPassword = "Gate#Updated2026";
        await fixture.WithDbAsync(async (db, _) =>
        {
            db.Set<User>().Add(new User
            {
                Id = userId,
                Email = email,
                FullName = "Gate Test User",
                PasswordHash = hasher.Hash(initialPassword),
                PasswordChangedAt = DateTimeOffset.UtcNow,
                MustChangePassword = true,
                IsActive = true
            });
            await db.SaveChangesAsync();
            return 0;
        });
        TestUser? adminUser = null;
        try
        {
            var firstLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, initialPassword));
            firstLogin.StatusCode.Should().Be(HttpStatusCode.OK);
            var session1 = (await firstLogin.Content.ReadFromJsonAsync<TokenResponse>())!;
            session1.MustChangePassword.Should().BeTrue();

            var secondLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(email, initialPassword));
            secondLogin.StatusCode.Should().Be(HttpStatusCode.OK);
            var session2 = (await secondLogin.Content.ReadFromJsonAsync<TokenResponse>())!;

            var blocked = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/sales/customers", session1.AccessToken);
            blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var blockedProblem = await TestApi.ReadProblemAsync(blocked);
            TestApi.ShouldBeProblem(blockedProblem, ErrorCodes.PasswordChangeRequired, 403);
            blockedProblem.GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();

            var changed = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/change-password",
                session1.AccessToken,
                new ChangePasswordRequest(initialPassword, updatedPassword));
            changed.StatusCode.Should().Be(HttpStatusCode.OK);

            var revokedSession = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/sales/customers", session2.AccessToken);
            revokedSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(revokedSession), ErrorCodes.SessionRevoked, 401);

            var currentSession = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/sales/customers", session1.AccessToken);
            currentSession.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.ReadProblemAsync(currentSession)).GetProperty("code").GetString().Should().Be(ErrorCodes.Forbidden);

            // Privileged users without MFA are blocked until enrolment completes, then unblocked on the same token.
            adminUser = await TestApi.CreateUserAsync(fixture, administrator: true, fullName: "Gate Admin");
            var adminLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(adminUser.Email, TestApi.Password));
            adminLogin.StatusCode.Should().Be(HttpStatusCode.OK);
            var adminSession = (await adminLogin.Content.ReadFromJsonAsync<TokenResponse>())!;
            adminSession.MfaEnrollmentRequired.Should().BeTrue();

            var mfaBlocked = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/users", adminSession.AccessToken);
            mfaBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var mfaProblem = await TestApi.ReadProblemAsync(mfaBlocked);
            TestApi.ShouldBeProblem(mfaProblem, ErrorCodes.MfaRequired, 403);
            mfaProblem.GetProperty("enrollmentRequired").GetBoolean().Should().BeTrue();

            var enroll = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/enroll", adminSession.AccessToken);
            enroll.StatusCode.Should().Be(HttpStatusCode.OK);
            var enrollment = (await enroll.Content.ReadFromJsonAsync<MfaEnrollResponse>())!;
            var confirm = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/confirm",
                adminSession.AccessToken,
                new MfaConfirmRequest(TestApi.Totp(enrollment.Secret)));
            confirm.StatusCode.Should().Be(HttpStatusCode.OK);

            var afterEnrollment = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/users", adminSession.AccessToken);
            afterEnrollment.StatusCode.Should().Be(HttpStatusCode.OK);

            // Inactivating a user invalidates already-issued access tokens on the next request.
            await fixture.WithDbAsync(async (db, _) =>
            {
                var user = await db.Set<User>().SingleAsync(u => u.Id == userId);
                user.IsActive = false;
                await db.SaveChangesAsync();
                return 0;
            });
            var inactiveCall = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/sales/customers", session1.AccessToken);
            inactiveCall.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(inactiveCall), ErrorCodes.SessionRevoked, 401);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, new TestUser(userId, email));
            if (adminUser is not null)
            {
                await TestApi.CleanupUserAsync(fixture, adminUser);
            }
        }
    }

    [Fact]
    public async Task Mfa_dev_bypass_codes_are_rejected()
    {
        await fixture.EnsureSeededAsync();
        TestUser? adminUser = null;
        try
        {
            adminUser = await TestApi.CreateUserAsync(fixture, administrator: true, fullName: "Bypass Test Admin");
            var login = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(adminUser.Email, TestApi.Password));
            login.StatusCode.Should().Be(HttpStatusCode.OK);
            var session = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;

            var enroll = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/enroll", session.AccessToken);
            enroll.StatusCode.Should().Be(HttpStatusCode.OK);
            var enrollment = (await enroll.Content.ReadFromJsonAsync<MfaEnrollResponse>())!;

            // The pre-deployment bypass codes must no longer be accepted anywhere.
            foreach (var bypass in new[] { "000", "000000" })
            {
                var bypassConfirm = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/confirm", session.AccessToken, new MfaConfirmRequest(bypass));
                bypassConfirm.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(bypassConfirm), ErrorCodes.MfaInvalid, 400);
            }

            var confirm = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/confirm", session.AccessToken, new MfaConfirmRequest(TestApi.Totp(enrollment.Secret)));
            confirm.StatusCode.Should().Be(HttpStatusCode.OK);

            var bypassStepUp = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/step-up", session.AccessToken, new MfaStepUpRequest("000"));
            bypassStepUp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(bypassStepUp), ErrorCodes.MfaInvalid, 400);
        }
        finally
        {
            if (adminUser is not null)
            {
                await TestApi.CleanupUserAsync(fixture, adminUser);
            }
        }
    }

    [Fact]
    public async Task Api_key_creation_validates_scopes_and_rejects_wildcards()
    {
        await fixture.EnsureSeededAsync();
        TestUser? keyAdmin = null;
        try
        {
            keyAdmin = await TestApi.CreateUserAsync(fixture, ["iam.apikey.manage"], fullName: "ApiKey Scope Tester");
            var login = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(keyAdmin.Email, TestApi.Password));
            login.StatusCode.Should().Be(HttpStatusCode.OK);
            var session = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;

            var wildcard = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/api-keys", session.AccessToken, new CreateApiKeyRequest("Wildcard Key", ["*"], null));
            wildcard.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(wildcard), ErrorCodes.ValidationFailed, 400);

            var unknown = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/api-keys", session.AccessToken, new CreateApiKeyRequest("Unknown Scope Key", ["made.up.scope"], null));
            unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(unknown), ErrorCodes.ValidationFailed, 400);

            var valid = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/api-keys", session.AccessToken, new CreateApiKeyRequest("Valid Scope Key", ["trace.scan.write", "mes.postback"], null));
            valid.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            if (keyAdmin is not null)
            {
                await TestApi.CleanupUserAsync(fixture, keyAdmin);
            }
        }
    }

    [Fact]
    public async Task Legacy_wildcard_api_keys_are_denied()
    {
        await fixture.EnsureSeededAsync();
        const string rawKey = "legacy-wildcard-key-0001";
        await fixture.WithDbAsync(async (db, _) =>
        {
            db.Set<ApiKey>().Add(new ApiKey
            {
                Name = "Legacy wildcard key",
                KeyHash = ApiKeyService.HashKey(rawKey),
                Scopes = "[\"*\"]"
            });
            await db.SaveChangesAsync();
            return 0;
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/maintenance/sensor-readings");
        request.Headers.Add("X-Api-Key", rawKey);
        request.Content = JsonContent.Create(new SensorReadingRequest(null, null, "temperature", 21.5m, "C", DateTimeOffset.UtcNow));
        var response = await fixture.Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(response), ErrorCodes.ApiKeyInvalid, 401);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : string.Empty;
}
