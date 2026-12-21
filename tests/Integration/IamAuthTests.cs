using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Iam.Services;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class IamAuthTests(ApiFixture fixture)
{
    private const string RefreshCookieName = "santechture.refresh";
    private const string UserPassword = "Login#Password2026";

    [Fact]
    public async Task Login_issues_rs256_jwt_and_secure_rotating_cookie_and_creates_session()
    {
        var (userId, email) = await CreateUserAsync();
        try
        {
            var response = await PostLoginAsync(email, UserPassword);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
            token.Should().NotBeNull();
            token!.AccessToken.Should().NotBeNullOrWhiteSpace();
            token.ExpiresAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(15), TimeSpan.FromSeconds(30));
            token.MustChangePassword.Should().BeFalse();

            DecodeJwtHeader(token.AccessToken).GetProperty("alg").GetString().Should().Be("RS256");
            var payload = DecodeJwtPayload(token.AccessToken);
            payload.GetProperty("sub").GetGuid().Should().Be(userId);
            payload.GetProperty("jti").GetGuid().Should().NotBeEmpty();
            var sessionId = payload.GetProperty("sid").GetGuid();

            var setCookie = GetSetCookieHeader(response);
            setCookie.Should().NotBeNull();
            setCookie!.Should().Contain("httponly").And.Contain("samesite=strict").And.Contain("path=/api/v1/auth").And.Contain("secure");
            var rawRefreshToken = CookieValue(response);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var session = await db.Set<Session>().SingleAsync(s => s.Id == sessionId);
                session.UserId.Should().Be(userId);
                session.RevokedAt.Should().BeNull();
                session.ExpiresAt.Should().BeAfter(DateTimeOffset.UtcNow.AddHours(7));

                var refreshTokens = await db.Set<RefreshToken>().Where(t => t.SessionId == sessionId).ToListAsync();
                refreshTokens.Should().ContainSingle();
                refreshTokens[0].TokenHash.Should().NotBe(rawRefreshToken);
                refreshTokens[0].TokenHash.Should().HaveLength(64);
                refreshTokens[0].ConsumedAt.Should().BeNull();
                return 0;
            });
        }
        finally
        {
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Login_wrong_password_returns_generic_401_then_locks_out_with_429()
    {
        var (userId, email) = await CreateUserAsync();
        var maxFailures = fixture.Services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value.MaxFailedAttempts;
        try
        {
            for (var attempt = 0; attempt < maxFailures; attempt++)
            {
                var failed = await PostLoginAsync(email, "Wrong#Password2026");

                failed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
                GetSetCookieHeader(failed).Should().BeNull();
                var problem = await ReadProblemAsync(failed);
                problem.GetProperty("code").GetString().Should().Be(ErrorCodes.InvalidCredentials);
                problem.GetProperty("detail").GetString().Should().Be("Invalid email or password.");
            }

            var locked = await PostLoginAsync(email, UserPassword);

            locked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            locked.Headers.RetryAfter.Should().NotBeNull();
            (await ReadProblemAsync(locked)).GetProperty("code").GetString().Should().Be(ErrorCodes.RateLimited);
        }
        finally
        {
            await fixture.Services.GetRequiredService<LoginLockout>().ResetAsync(email);
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Unknown_email_and_inactive_user_get_the_same_generic_error()
    {
        var unknownEmail = $"missing-{Guid.NewGuid():N}@santechture.local";
        var unknown = await PostLoginAsync(unknownEmail, "Wrong#Password2026");
        unknown.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(unknown)).GetProperty("detail").GetString().Should().Be("Invalid email or password.");

        var (userId, email) = await CreateUserAsync(isActive: false);
        try
        {
            var inactive = await PostLoginAsync(email, UserPassword);

            inactive.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadProblemAsync(inactive)).GetProperty("detail").GetString().Should().Be("Invalid email or password.");
        }
        finally
        {
            await fixture.Services.GetRequiredService<LoginLockout>().ResetAsync(unknownEmail);
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Refresh_rotates_tokens_and_reusing_an_old_token_revokes_the_session()
    {
        var (userId, email) = await CreateUserAsync();
        try
        {
            var login = await PostLoginAsync(email, UserPassword);
            var firstToken = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var firstCookie = CookieValue(login);
            var sessionId = DecodeJwtPayload(firstToken).GetProperty("sid").GetGuid();

            var refreshed = await PostRefreshAsync(firstCookie);
            refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
            var secondToken = (await refreshed.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            secondToken.Should().NotBe(firstToken);
            var secondCookie = CookieValue(refreshed);
            secondCookie.Should().NotBe(firstCookie);

            var reuse = await PostRefreshAsync(firstCookie);
            reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadProblemAsync(reuse)).GetProperty("code").GetString().Should().Be(ErrorCodes.SessionRevoked);
            GetSetCookieHeader(reuse).Should().ContainEquivalentOf("santechture.refresh=;");
            GetSetCookieHeader(reuse).Should().ContainEquivalentOf("expires=thu, 01 jan 1970");

            var afterReuse = await PostRefreshAsync(secondCookie);
            afterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var protectedCall = await GetWithBearerAsync("/api/v1/sessions", secondToken);
            protectedCall.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadProblemAsync(protectedCall)).GetProperty("code").GetString().Should().Be(ErrorCodes.SessionRevoked);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var session = await db.Set<Session>().SingleAsync(s => s.Id == sessionId);
                session.RevokedAt.Should().NotBeNull();
                session.RevokeReason.Should().Be("refresh_token_reuse");
                return 0;
            });
        }
        finally
        {
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Logout_revokes_session_and_blocks_access_token_immediately()
    {
        var (userId, email) = await CreateUserAsync();
        try
        {
            var login = await PostLoginAsync(email, UserPassword);
            var accessToken = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var rawRefreshToken = CookieValue(login);
            var sessionId = DecodeJwtPayload(accessToken).GetProperty("sid").GetGuid();

            using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
            logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var logoutResponse = await fixture.Client.SendAsync(logout);

            logoutResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
            GetSetCookieHeader(logoutResponse).Should().ContainEquivalentOf("expires=thu, 01 jan 1970");

            var afterLogout = await GetWithBearerAsync("/api/v1/sessions", accessToken);
            afterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadProblemAsync(afterLogout)).GetProperty("code").GetString().Should().Be(ErrorCodes.SessionRevoked);

            var refreshAfterLogout = await PostRefreshAsync(rawRefreshToken);
            refreshAfterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var session = await db.Set<Session>().SingleAsync(s => s.Id == sessionId);
                session.RevokedAt.Should().NotBeNull();
                session.RevokeReason.Should().Be("logout");
                return 0;
            });
        }
        finally
        {
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Max_concurrent_sessions_revokes_the_oldest_session()
    {
        var (userId, email) = await CreateUserAsync();
        var maxConcurrent = fixture.Services.GetRequiredService<IOptions<IamSessionOptions>>().Value.MaxConcurrent;
        try
        {
            var tokens = new List<string>();
            for (var i = 0; i <= maxConcurrent; i++)
            {
                var login = await PostLoginAsync(email, UserPassword);
                tokens.Add((await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken);
            }

            var oldestCall = await GetWithBearerAsync("/api/v1/sessions", tokens[0]);
            oldestCall.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var newestCall = await GetWithBearerAsync("/api/v1/sessions", tokens[^1]);
            newestCall.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            await fixture.WithDbAsync(async (db, _) =>
            {
                var sessions = await db.Set<Session>().Where(s => s.UserId == userId).OrderBy(s => s.CreatedAt).ToListAsync();
                sessions.Should().HaveCount(maxConcurrent + 1);
                sessions[0].RevokedAt.Should().NotBeNull();
                sessions[0].RevokeReason.Should().Be("concurrent_session_limit");
                sessions.Count(s => s.RevokedAt == null).Should().Be(maxConcurrent);
                return 0;
            });
        }
        finally
        {
            await DeleteUserAsync(userId);
        }
    }

    [Fact]
    public async Task Sessions_endpoint_requires_token_and_permission_and_admin_sees_active_sessions()
    {
        await fixture.EnsureSeededAsync();
        var anonymous = await fixture.Client.GetAsync("/api/v1/sessions");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(anonymous)).GetProperty("code").GetString().Should().Be(ErrorCodes.SessionRevoked);

        var (userId, email) = await CreateUserAsync();
        try
        {
            var userLogin = await PostLoginAsync(email, UserPassword);
            var userToken = (await userLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var forbidden = await GetWithBearerAsync("/api/v1/sessions", userToken);
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ReadProblemAsync(forbidden)).GetProperty("code").GetString().Should().Be(ErrorCodes.Forbidden);

            var adminLogin = await PostLoginAsync(IamSeedContributor.DefaultAdminEmail, IamSeedContributor.DefaultAdminPassword);
            adminLogin.StatusCode.Should().Be(HttpStatusCode.OK);
            var adminToken = (await adminLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var permissions = DecodeJwtPayload(adminToken).GetProperty("perm").EnumerateArray().Select(e => e.GetString()).ToList();
            permissions.Should().Contain(["iam.session.read", "iam.session.revoke", "workflow.task.act"]);
            permissions.Should().HaveCount(IamSeedContributor.Permissions.Length);

            var list = await GetWithBearerAsync("/api/v1/sessions", adminToken);
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var sessions = await list.Content.ReadFromJsonAsync<List<SessionResponse>>();
            sessions.Should().NotBeNull();
            sessions!.Should().Contain(s => s.UserEmail == User.NormalizeEmail(email));
            sessions.Should().Contain(s => s.UserEmail == IamSeedContributor.DefaultAdminEmail && s.IsCurrent);
        }
        finally
        {
            await DeleteUserAsync(userId);
            await DeleteUserSessionsAsync(IamSeedContributor.AdminUserId);
        }
    }

    [Fact]
    public async Task Refresh_rejects_and_revokes_session_after_idle_timeout_and_absolute_expiry()
    {
        var idleMinutes = fixture.Services.GetRequiredService<IOptions<IamSessionOptions>>().Value.IdleMinutes;
        var (idleUserId, idleEmail) = await CreateUserAsync();
        var (expiredUserId, expiredEmail) = await CreateUserAsync();
        try
        {
            var idleLogin = await PostLoginAsync(idleEmail, UserPassword);
            var idleCookie = CookieValue(idleLogin);
            var idleSessionId = DecodeJwtPayload((await idleLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken).GetProperty("sid").GetGuid();
            await fixture.WithDbAsync(async (db, _) =>
            {
                var session = await db.Set<Session>().SingleAsync(s => s.Id == idleSessionId);
                session.LastActiveAt = DateTimeOffset.UtcNow.AddMinutes(-(idleMinutes + 1));
                await db.SaveChangesAsync();
                return 0;
            });

            var idleRefresh = await PostRefreshAsync(idleCookie);
            idleRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await ReadProblemAsync(idleRefresh)).GetProperty("code").GetString().Should().Be(ErrorCodes.SessionRevoked);

            var expiredLogin = await PostLoginAsync(expiredEmail, UserPassword);
            var expiredCookie = CookieValue(expiredLogin);
            var expiredSessionId = DecodeJwtPayload((await expiredLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken).GetProperty("sid").GetGuid();
            await fixture.WithDbAsync(async (db, _) =>
            {
                var session = await db.Set<Session>().SingleAsync(s => s.Id == expiredSessionId);
                session.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
                return 0;
            });

            var expiredRefresh = await PostRefreshAsync(expiredCookie);
            expiredRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            await fixture.WithDbAsync(async (db, _) =>
            {
                (await db.Set<Session>().SingleAsync(s => s.Id == idleSessionId)).RevokeReason.Should().Be("refresh_rejected");
                (await db.Set<Session>().SingleAsync(s => s.Id == expiredSessionId)).RevokeReason.Should().Be("refresh_rejected");
                return 0;
            });
        }
        finally
        {
            await DeleteUserAsync(idleUserId);
            await DeleteUserAsync(expiredUserId);
        }
    }

    [Fact]
    public async Task Admin_can_force_logout_a_session_and_disable_revokes_all_user_sessions()
    {
        await fixture.EnsureSeededAsync();
        var (userId, email) = await CreateUserAsync();
        try
        {
            var targetLogin = await PostLoginAsync(email, UserPassword);
            var targetToken = (await targetLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var targetCookie = CookieValue(targetLogin);
            var targetSessionId = DecodeJwtPayload(targetToken).GetProperty("sid").GetGuid();

            var adminLogin = await PostLoginAsync(IamSeedContributor.DefaultAdminEmail, IamSeedContributor.DefaultAdminPassword);
            var adminToken = (await adminLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;

            var revoke = await DeleteWithBearerAsync($"/api/v1/sessions/{targetSessionId}", adminToken);
            revoke.StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await GetWithBearerAsync("/api/v1/sessions", targetToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await PostRefreshAsync(targetCookie)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            await fixture.WithDbAsync(async (db, _) =>
            {
                (await db.Set<Session>().SingleAsync(s => s.Id == targetSessionId)).RevokeReason.Should().Be("admin_revoke");
                return 0;
            });

            var secondLogin = await PostLoginAsync(email, UserPassword);
            var secondToken = (await secondLogin.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
            var secondCookie = CookieValue(secondLogin);
            var revokedCount = await fixture.WithDbAsync(async (_, services) =>
                await services.GetRequiredService<SessionService>().RevokeAllForUserAsync(userId, "user_disabled"));

            revokedCount.Should().BeGreaterThanOrEqualTo(1);
            (await GetWithBearerAsync("/api/v1/sessions", secondToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await PostRefreshAsync(secondCookie)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            await DeleteUserAsync(userId);
            await DeleteUserSessionsAsync(IamSeedContributor.AdminUserId);
        }
    }

    private async Task<(Guid UserId, string Email)> CreateUserAsync(bool isActive = true)
    {
        return await fixture.WithDbAsync(async (db, services) =>
        {
            var hasher = services.GetRequiredService<IPasswordHasher>();
            var id = Guid.CreateVersion7();
            var email = $"auth-{id:N}@santechture.local";
            db.Set<User>().Add(new User
            {
                Id = id,
                Email = email,
                FullName = "Auth Test User",
                PasswordHash = hasher.Hash(UserPassword),
                PasswordChangedAt = DateTimeOffset.UtcNow,
                IsActive = isActive
            });
            await db.SaveChangesAsync();
            return (id, email);
        });
    }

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

    private Task DeleteUserSessionsAsync(Guid userId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var sessions = await db.Set<Session>().Where(s => s.UserId == userId).ToListAsync();
            db.Set<Session>().RemoveRange(sessions);
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<HttpResponseMessage> PostLoginAsync(string email, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, password))
        };
        return await fixture.Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostRefreshAsync(string? rawRefreshToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        if (rawRefreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookieName}={rawRefreshToken}");
        }

        return await fixture.Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> GetWithBearerAsync(string url, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await fixture.Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteWithBearerAsync(string url, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await fixture.Client.SendAsync(request);
    }

    private static string? GetSetCookieHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(v => v.StartsWith(RefreshCookieName + "=", StringComparison.Ordinal))
            : null;

    private static string CookieValue(HttpResponseMessage response)
    {
        var header = GetSetCookieHeader(response);
        header.Should().NotBeNull();
        return header![(RefreshCookieName.Length + 1)..].Split(';')[0];
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static JsonElement DecodeJwtHeader(string jwt) => DecodeJwtPart(jwt, 0);

    private static JsonElement DecodeJwtPayload(string jwt) => DecodeJwtPart(jwt, 1);

    private static JsonElement DecodeJwtPart(string jwt, int index)
    {
        var parts = jwt.Split('.');
        parts.Should().HaveCount(3);
        var base64 = parts[index].Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64))).RootElement.Clone();
    }
}
