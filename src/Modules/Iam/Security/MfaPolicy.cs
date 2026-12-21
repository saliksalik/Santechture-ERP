namespace Santechture.Modules.Iam.Security;

public static class MfaPolicy
{
    public static readonly HashSet<string> PrivilegedPermissions = new(StringComparer.Ordinal)
    {
        "iam.user.manage",
        "iam.role.manage",
        "iam.session.revoke",
        "audit.verify",
        "workflow.definition.manage"
    };

    public static bool RequiresMfa(IEnumerable<string> roles, IEnumerable<string> permissions) =>
        roles.Any(role => string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase))
        || permissions.Any(PrivilegedPermissions.Contains);
}
