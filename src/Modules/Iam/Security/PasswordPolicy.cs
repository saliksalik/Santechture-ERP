using Microsoft.Extensions.Options;
using Santechture.Shared.Errors;

namespace Santechture.Modules.Iam.Security;

public sealed class PasswordPolicy(IOptions<PasswordPolicyOptions> options)
{
    private readonly PasswordPolicyOptions _options = options.Value;

    public void EnsureValid(string password)
    {
        var violations = Validate(password);
        if (violations.Count > 0)
        {
            throw AppException.Validation(
                $"Password does not meet policy: {string.Join(", ", violations)}.",
                new Dictionary<string, object?> { ["violations"] = violations });
        }
    }

    public IReadOnlyList<string> Validate(string password)
    {
        var violations = new List<string>();

        if (password.Length < _options.MinLength)
        {
            violations.Add("min_length");
        }

        if (password.Length > _options.MaxLength)
        {
            violations.Add("max_length");
        }

        if (_options.RequireUppercase && !password.Any(char.IsUpper))
        {
            violations.Add("require_uppercase");
        }

        if (_options.RequireLowercase && !password.Any(char.IsLower))
        {
            violations.Add("require_lowercase");
        }

        if (_options.RequireDigit && !password.Any(char.IsDigit))
        {
            violations.Add("require_digit");
        }

        if (_options.RequireSymbol && password.All(char.IsLetterOrDigit))
        {
            violations.Add("require_symbol");
        }

        return violations;
    }

    public bool IsExpired(DateTimeOffset passwordChangedAt, DateTimeOffset now) =>
        now >= passwordChangedAt.AddDays(_options.ExpiryDays);
}
