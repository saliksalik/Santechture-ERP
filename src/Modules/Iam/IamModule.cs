using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Iam.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;
using StackExchange.Redis;

namespace Santechture.Modules.Iam;

public sealed class IamModule : IModule
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PasswordPolicyOptions>(configuration.GetSection(PasswordPolicyOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<IamSessionOptions>(configuration.GetSection(IamSessionOptions.SectionName));

        var encryptionKey = configuration["Security:EncryptionKey"];
        if (string.IsNullOrWhiteSpace(encryptionKey) && configuration["Security:EncryptionKeyPath"] is { Length: > 0 } encryptionKeyPath)
        {
            if (!File.Exists(encryptionKeyPath))
            {
                throw new InvalidOperationException($"Security:EncryptionKeyPath '{encryptionKeyPath}' was not found.");
            }

            encryptionKey = File.ReadAllText(encryptionKeyPath).Trim();
        }

        if (string.IsNullOrWhiteSpace(encryptionKey))
        {
            encryptionKey = "dev-only-not-a-secret";
        }

        services.AddSingleton(new FieldCipher(encryptionKey));
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<PasswordPolicy>();
        services.AddSingleton<LoginLockout>();
        services.AddSingleton<DummyPasswordHash>();
        services.AddSingleton<JwtKeyProvider>();
        services.AddSingleton<AccessTokenIssuer>();
        services.AddSingleton<MfaChallengeStore>();
        services.AddScoped<PasswordReuseChecker>();
        services.AddScoped<SessionService>();
        services.AddScoped<MfaService>();
        services.AddScoped<SodService>();
        services.AddScoped<AuthService>();
        services.AddScoped<IamAdminService>();
        services.AddScoped<ApiKeyService>();
        services.AddScoped<ISeedContributor, IamSeedContributor>();

        services.AddAuthorization();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, JwtKeyProvider, IConnectionMultiplexer>((bearer, jwtOptions, keys, redis) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = keys.SigningKey,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = TimeSpan.Zero
                };
                bearer.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var sessionIdClaim = context.Principal?.FindFirst(IamClaims.SessionId)?.Value;
                        var sessionExpiresClaim = context.Principal?.FindFirst(IamClaims.SessionExpiresAt)?.Value;
                        if (!Guid.TryParse(sessionIdClaim, out var sessionId)
                            || !long.TryParse(sessionExpiresClaim, out var sessionExpiresUnix))
                        {
                            context.Fail("Session claims are missing.");
                            return;
                        }

                        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= sessionExpiresUnix)
                        {
                            context.Fail("Session expired.");
                            return;
                        }

                        try
                        {
                            if (await redis.GetDatabase().KeyExistsAsync(SessionService.RevokedKey(sessionId)))
                            {
                                context.Fail("Session revoked.");
                            }
                        }
                        catch
                        {
                            context.Fail("Session validation is unavailable.");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.Headers.WWWAuthenticate = "Bearer";
                        var problemDetails = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                        await problemDetails.TryWriteAsync(new ProblemDetailsContext
                        {
                            HttpContext = context.HttpContext,
                            ProblemDetails = new ProblemDetails
                            {
                                Status = StatusCodes.Status401Unauthorized,
                                Title = "Unauthorized",
                                Detail = "Authentication is required or the session is no longer valid.",
                                Extensions = { ["code"] = ErrorCodes.SessionRevoked }
                            }
                        });
                    }
                };
            });
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/v1/auth").WithTags("Identity & access");
        auth.MapPost("/login", LoginAsync).RequireRateLimiting("auth");
        auth.MapPost("/refresh", RefreshAsync).RequireRateLimiting("auth");
        auth.MapPost("/logout", LogoutAsync).RequireAuthorization();
        auth.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization();
        auth.MapPost("/mfa/enroll", EnrollMfaAsync).RequireAuthorization();
        auth.MapPost("/mfa/confirm", ConfirmMfaAsync).RequireAuthorization();
        auth.MapPost("/mfa/verify", VerifyMfaAsync).RequireRateLimiting("auth");
        auth.MapPost("/mfa/step-up", StepUpMfaAsync).RequireAuthorization().RequireRateLimiting("auth");

        var sessions = endpoints.MapGroup("/api/v1/sessions").WithTags("Identity & access").RequireAuthorization();
        sessions.MapGet("", ListSessionsAsync).RequirePermission("iam.session.read");
        sessions.MapDelete("/{id:guid}", RevokeSessionAsync).RequirePermission("iam.session.revoke");

        var permissions = endpoints.MapGroup("/api/v1/permissions").WithTags("Identity & access").RequireAuthorization();
        permissions.MapGet("", ListPermissionsAsync).RequirePermission("iam.role.manage");

        var roles = endpoints.MapGroup("/api/v1/roles").WithTags("Identity & access").RequireAuthorization();
        roles.MapGet("", ListRolesAsync).RequirePermission("iam.role.manage");
        roles.MapPost("", CreateRoleAsync).RequirePermission("iam.role.manage").RequireStepUp();
        roles.MapPut("/{id:guid}/permissions", UpdateRolePermissionsAsync).RequirePermission("iam.role.manage").RequireStepUp();

        var users = endpoints.MapGroup("/api/v1/users").WithTags("Identity & access").RequireAuthorization();
        users.MapGet("", ListUsersAsync).RequirePermission("iam.user.manage");
        users.MapPost("", CreateUserAsync).RequirePermission("iam.user.manage");
        users.MapPatch("/{id:guid}", UpdateUserAsync).RequirePermission("iam.user.manage").RequireStepUp();
        users.MapPost("/{id:guid}/roles", AssignRolesAsync).RequirePermission("iam.user.manage").RequireStepUp();

        var apiKeys = endpoints.MapGroup("/api/v1/api-keys").WithTags("Identity & access").RequireAuthorization();
        apiKeys.MapGet("", ListApiKeysAsync).RequirePermission("iam.apikey.manage");
        apiKeys.MapPost("", CreateApiKeyAsync).RequirePermission("iam.apikey.manage");
        apiKeys.MapPost("/{id:guid}/revoke", RevokeApiKeyAsync).RequirePermission("iam.apikey.manage");
    }

    private static async Task<TokenResponse> LoginAsync(
        LoginRequest request,
        HttpContext httpContext,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        var result = await auth.LoginAsync(
            request.Email,
            request.Password,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            httpContext.Request.Headers.UserAgent.ToString(),
            cancellationToken);
        RefreshCookie.Write(httpContext, result.RefreshToken, result.RefreshExpiresAt);
        return ToResponse(result);
    }

    private static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> RefreshAsync(
        HttpContext httpContext,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        var rawRefreshToken = httpContext.Request.Cookies[RefreshCookie.Name];
        try
        {
            var result = await auth.RefreshAsync(rawRefreshToken, cancellationToken);
            RefreshCookie.Write(httpContext, result.RefreshToken, result.RefreshExpiresAt);
            return TypedResults.Ok(ToResponse(result));
        }
        catch (AppException exception)
        {
            RefreshCookie.Delete(httpContext);
            return TypedResults.Problem(
                title: exception.Title,
                detail: exception.Message,
                statusCode: exception.StatusCode,
                extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
        }
    }

    private static async Task<NoContent> LogoutAsync(
        HttpContext httpContext,
        SessionService sessions,
        CancellationToken cancellationToken)
    {
        if (Guid.TryParse(httpContext.User.FindFirst(IamClaims.SessionId)?.Value, out var sessionId))
        {
            await sessions.RevokeByIdAsync(sessionId, "logout", cancellationToken);
        }

        RefreshCookie.Delete(httpContext);
        return TypedResults.NoContent();
    }

    private static Task ChangePasswordAsync(
        ChangePasswordRequest request,
        HttpContext httpContext,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        Guid? currentSessionId = Guid.TryParse(httpContext.User.FindFirst(IamClaims.SessionId)?.Value, out var sessionId)
            ? sessionId
            : null;
        return auth.ChangePasswordAsync(ActorUserId(httpContext), request.CurrentPassword, request.NewPassword, currentSessionId, cancellationToken);
    }

    private static Task<MfaEnrollResponse> EnrollMfaAsync(
        HttpContext httpContext,
        MfaService mfa,
        CancellationToken cancellationToken) =>
        mfa.EnrollAsync(ActorUserId(httpContext), cancellationToken);

    private static Task<MfaConfirmResponse> ConfirmMfaAsync(
        MfaConfirmRequest request,
        HttpContext httpContext,
        MfaService mfa,
        CancellationToken cancellationToken) =>
        mfa.ConfirmAsync(ActorUserId(httpContext), request.Code, cancellationToken);

    private static async Task<TokenResponse> VerifyMfaAsync(
        MfaVerifyRequest request,
        HttpContext httpContext,
        AuthService auth,
        CancellationToken cancellationToken)
    {
        var result = await auth.VerifyMfaAsync(
            request.ChallengeToken,
            request.Code,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            httpContext.Request.Headers.UserAgent.ToString(),
            cancellationToken);
        RefreshCookie.Write(httpContext, result.RefreshToken, result.RefreshExpiresAt);
        return ToResponse(result);
    }

    private static Task<MfaStepUpResponse> StepUpMfaAsync(
        MfaStepUpRequest request,
        HttpContext httpContext,
        MfaService mfa,
        CancellationToken cancellationToken) =>
        mfa.StepUpAsync(ActorUserId(httpContext), request.Code, cancellationToken);

    private static Task<List<SessionResponse>> ListSessionsAsync(
        HttpContext httpContext,
        SessionService sessions,
        CancellationToken cancellationToken)
    {
        Guid? currentSessionId = Guid.TryParse(httpContext.User.FindFirst(IamClaims.SessionId)?.Value, out var sessionId)
            ? sessionId
            : null;
        return sessions.ListActiveAsync(currentSessionId, cancellationToken);
    }

    private static async Task<NoContent> RevokeSessionAsync(
        Guid id,
        SessionService sessions,
        CancellationToken cancellationToken)
    {
        if (!await sessions.RevokeByIdAsync(id, "admin_revoke", cancellationToken))
        {
            throw AppException.NotFound("Session not found.");
        }

        return TypedResults.NoContent();
    }

    private static Task<List<PermissionResponse>> ListPermissionsAsync(IamAdminService admin, CancellationToken cancellationToken) =>
        admin.ListPermissionsAsync(cancellationToken);

    private static Task<List<RoleResponse>> ListRolesAsync(IamAdminService admin, CancellationToken cancellationToken) =>
        admin.ListRolesAsync(cancellationToken);

    private static Task<RoleResponse> CreateRoleAsync(
        CreateRoleRequest request,
        IamAdminService admin,
        CancellationToken cancellationToken) =>
        admin.CreateRoleAsync(request, cancellationToken);

    private static Task<RoleResponse> UpdateRolePermissionsAsync(
        Guid id,
        UpdateRolePermissionsRequest request,
        IamAdminService admin,
        CancellationToken cancellationToken) =>
        admin.UpdateRolePermissionsAsync(id, request, cancellationToken);

    private static Task<List<UserResponse>> ListUsersAsync(IamAdminService admin, CancellationToken cancellationToken) =>
        admin.ListUsersAsync(cancellationToken);

    private static Task<UserResponse> CreateUserAsync(
        CreateUserRequest request,
        IamAdminService admin,
        CancellationToken cancellationToken) =>
        admin.CreateUserAsync(request, cancellationToken);

    private static Task<UserResponse> UpdateUserAsync(
        Guid id,
        UpdateUserRequest request,
        IamAdminService admin,
        CancellationToken cancellationToken) =>
        admin.UpdateUserAsync(id, request, cancellationToken);

    private static Task<UserResponse> AssignRolesAsync(
        Guid id,
        AssignRolesRequest request,
        IamAdminService admin,
        CancellationToken cancellationToken) =>
        admin.AssignRolesAsync(id, request, cancellationToken);

    private static Task<List<ApiKeyResponse>> ListApiKeysAsync(ApiKeyService keys, CancellationToken cancellationToken) =>
        keys.ListAsync(cancellationToken);

    private static Task<CreateApiKeyResponse> CreateApiKeyAsync(
        CreateApiKeyRequest request,
        ApiKeyService keys,
        CancellationToken cancellationToken) =>
        keys.CreateAsync(request, cancellationToken);

    private static Task<ApiKeyResponse> RevokeApiKeyAsync(Guid id, ApiKeyService keys, CancellationToken cancellationToken) =>
        keys.RevokeAsync(id, cancellationToken);

    private static Guid ActorUserId(HttpContext context) => context.User.GetUserId();

    private static TokenResponse ToResponse(AuthResult result) =>
        new(result.AccessToken, result.ExpiresAt, result.MustChangePassword, result.MfaEnrollmentRequired);
}
