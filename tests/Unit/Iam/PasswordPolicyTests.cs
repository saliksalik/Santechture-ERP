using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Security;
using Xunit;

namespace Santechture.Tests.Unit.Iam;

public sealed class PasswordPolicyTests
{
    private static readonly PasswordPolicy Policy = new(Options.Create(new PasswordPolicyOptions()));

    [Fact]
    public void Strong_password_passes()
    {
        Policy.Validate("Santechture#Admin2026").Should().BeEmpty();
    }

    [Fact]
    public void Short_password_reports_min_length()
    {
        Policy.Validate("Ab#1234").Should().Contain("min_length");
    }

    [Fact]
    public void Oversized_password_reports_max_length()
    {
        var password = "Aa#1" + new string('x', 125);

        Policy.Validate(password).Should().Contain("max_length");
    }

    [Theory]
    [InlineData("santechture#2026", "require_uppercase")]
    [InlineData("SANTECHTURE#2026", "require_lowercase")]
    [InlineData("Santechture#Admin", "require_digit")]
    [InlineData("SantechtureAdmin2026", "require_symbol")]
    public void Missing_character_class_is_reported(string password, string expectedViolation)
    {
        Policy.Validate(password).Should().Contain(expectedViolation);
    }

    [Fact]
    public void Password_expires_after_configured_days()
    {
        var changedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Policy.IsExpired(changedAt, changedAt.AddDays(89)).Should().BeFalse();
        Policy.IsExpired(changedAt, changedAt.AddDays(90)).Should().BeTrue();
    }

    [Fact]
    public void Custom_policy_options_are_respected()
    {
        var custom = new PasswordPolicy(Options.Create(new PasswordPolicyOptions { MinLength = 20, RequireSymbol = false }));

        custom.Validate("Short#Password1").Should().Contain("min_length");
    }
}
