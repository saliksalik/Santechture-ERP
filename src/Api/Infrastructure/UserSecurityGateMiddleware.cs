using System.Data;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Security;

namespace Santechture.Api.Infrastructure;

/// <summary>
/// Enforces mandatory password change and MFA enrolment for privileged users before any other API access.
/// State is read from the database per request so completing setup takes effect immediately.
/// </summary>
public sealed class UserSecurityGateMiddleware(RequestDelegate next)
{
    private static readonly PathString[] SetupPaths =
    [
        new("/api/v1/auth/change-password"),
        new("/api/v1/auth/mfa/enroll"),
        new("/api/v1/auth/mfa/confirm"),
        new("/api/v1/auth/logout"),
        new("/api/v1/auth/refresh")
    ];

    public async Task InvokeAsync(HttpContext context, SantechtureDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated != true || IsSetupPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(context.User.FindFirst(AppClaimTypes.Subject)?.Value, out var userId))
        {
            throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "Authentication is required or the session is no longer valid.");
        }

        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(context.RequestAborted);
        }

        bool isActive;
        bool mustChangePassword;
        bool mfaEnrolled;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT u.is_active, u.must_change_password,
                       EXISTS (SELECT 1 FROM iam.mfa_secrets m WHERE m.user_id = u.id AND m.confirmed_at IS NOT NULL)
                FROM iam.users u
                WHERE u.id = @id
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@id";
            parameter.Value = userId;
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync(context.RequestAborted);
            if (!await reader.ReadAsync(context.RequestAborted))
            {
                throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "Authentication is required or the session is no longer valid.");
            }

            isActive = reader.GetBoolean(0);
            mustChangePassword = reader.GetBoolean(1);
            mfaEnrolled = reader.GetBoolean(2);
        }

        if (!isActive)
        {
            throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "The account is inactive.");
        }

        if (mustChangePassword)
        {
            throw new AppException(
                ErrorCodes.PasswordChangeRequired,
                StatusCodes.Status403Forbidden,
                "Password change required",
                "Change your password before continuing.",
                extensions: new Dictionary<string, object?> { ["mustChangePassword"] = true });
        }

        var requiresMfa = MfaPolicy.RequiresMfa(
            context.User.FindAll(AppClaimTypes.Role).Select(claim => claim.Value),
            context.User.FindAll(AppClaimTypes.Permission).Select(claim => claim.Value));
        if (requiresMfa && !mfaEnrolled)
        {
            throw new AppException(
                ErrorCodes.MfaRequired,
                StatusCodes.Status403Forbidden,
                "MFA required",
                "Set up multi-factor authentication before continuing.",
                extensions: new Dictionary<string, object?> { ["enrollmentRequired"] = true });
        }

        await next(context);
    }

    private static bool IsSetupPath(PathString path) =>
        SetupPaths.Any(allowed => path.StartsWithSegments(allowed, StringComparison.OrdinalIgnoreCase));
}
