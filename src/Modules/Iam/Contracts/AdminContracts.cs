namespace Santechture.Modules.Iam.Contracts;

public sealed record PermissionResponse(Guid Id, string Key, string? Description);

public sealed record RoleResponse(
    Guid Id,
    string Name,
    string? Description,
    IReadOnlyList<string> Permissions,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateRoleRequest(string Name, string? Description, IReadOnlyList<string>? Permissions);

public sealed record UpdateRolePermissionsRequest(IReadOnlyList<string> Permissions);

public sealed record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    bool IsActive,
    bool MustChangePassword,
    bool MfaEnabled,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt);

public sealed record CreateUserRequest(string Email, string FullName, string Password, IReadOnlyList<string>? Roles);

public sealed record UpdateUserRequest(string? FullName, bool? IsActive);

public sealed record AssignRolesRequest(IReadOnlyList<string> Roles);
