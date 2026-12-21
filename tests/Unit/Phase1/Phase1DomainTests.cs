using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Security;
using Xunit;

namespace Santechture.Tests.Unit.Phase1;

public sealed class Phase1DomainTests
{
    [Fact]
    public void Field_cipher_round_trips_and_uses_a_fresh_nonce()
    {
        var cipher = new FieldCipher("unit-test-key");
        var secret = "JBSWY3DPEHPK3PXP";

        var first = cipher.Encrypt(secret);
        var second = cipher.Encrypt(secret);

        first.Should().NotBe(secret);
        first.Should().NotBe(second);
        cipher.Decrypt(first).Should().Be(secret);
        cipher.Decrypt(second).Should().Be(secret);
        new FieldCipher("another-key").Invoking(other => other.Decrypt(first)).Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Field_cipher_rejects_tampered_ciphertext()
    {
        var cipher = new FieldCipher("unit-test-key");
        var payload = Convert.FromBase64String(cipher.Encrypt("JBSWY3DPEHPK3PXP"));
        payload[^1] ^= 0xFF;
        var tampered = Convert.ToBase64String(payload);

        cipher.Invoking(c => c.Decrypt(tampered)).Should().Throw<CryptographicException>();
    }

    [Theory]
    [InlineData("amount", "gte", "1500", true)]
    [InlineData("amount", "gt", "1500.5", false)]
    [InlineData("amount", "lt", "2000", true)]
    [InlineData("qty", "lte", "20", true)]
    [InlineData("qty", "ne", "20", false)]
    [InlineData("costCentre", "eq", "cc-01", true)]
    [InlineData("costCentre", "ne", "CC-02", true)]
    [InlineData("missing", "eq", "x", false)]
    public void Workflow_condition_matches_numeric_and_string_operators(string field, string op, string value, bool expected)
    {
        using var payload = JsonDocument.Parse("""{"amount":1500.5,"qty":"20","costCentre":"CC-01"}""");

        WorkflowConditions.Matches(new WorkflowCondition(field, op, value), payload.RootElement).Should().Be(expected);
        WorkflowConditions.Matches(null, payload.RootElement).Should().BeTrue();
    }

    [Fact]
    public void Workflow_next_steps_picks_first_matching_order_and_returns_parallel_steps_together()
    {
        WorkflowStepDefinition[] steps =
        [
            new("finance", "Finance review", 1, "workflow.task.act", 24, new WorkflowCondition("amount", "gte", "1000")),
            new("manager", "Manager review", 1, "workflow.task.act", 24, new WorkflowCondition("amount", "lt", "1000")),
            new("parallel-a", "Legal", 2, "workflow.task.act", 24),
            new("parallel-b", "Compliance", 2, "workflow.task.act", 24)
        ];

        using var high = JsonDocument.Parse("""{"amount":2500}""");
        using var low = JsonDocument.Parse("""{"amount":250}""");

        WorkflowConditions.NextSteps(steps, high.RootElement, 0).Select(s => s.Id).Should().Equal("finance");
        WorkflowConditions.NextSteps(steps, low.RootElement, 0).Select(s => s.Id).Should().Equal("manager");
        WorkflowConditions.NextSteps(steps, high.RootElement, 1).Select(s => s.Id).Should().Equal("parallel-a", "parallel-b");
        WorkflowConditions.NextSteps(steps, high.RootElement, 2).Should().BeEmpty();
    }

    [Theory]
    [InlineData(new[] { "Administrator" }, new string[0], true)]
    [InlineData(new[] { "Finance" }, new[] { "iam.role.manage" }, true)]
    [InlineData(new[] { "Finance" }, new[] { "audit.verify" }, true)]
    [InlineData(new[] { "Approver" }, new[] { "workflow.task.read", "workflow.task.act" }, false)]
    [InlineData(new[] { "Auditor" }, new[] { "audit.read" }, false)]
    public void Mfa_policy_requires_second_factor_for_privileged_access(string[] roles, string[] permissions, bool expected)
    {
        MfaPolicy.RequiresMfa(roles, permissions).Should().Be(expected);
    }

    [Fact]
    public void Sod_rules_reference_catalogued_permissions_and_are_unique()
    {
        var catalogued = IamSeedContributor.Permissions.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

        IamSeedContributor.SodRules.Should().OnlyContain(rule =>
            catalogued.Contains(rule.PermissionA)
            && catalogued.Contains(rule.PermissionB)
            && rule.PermissionA != rule.PermissionB
            && !string.IsNullOrWhiteSpace(rule.Description));
        IamSeedContributor.SodRules
            .Select(rule => $"{rule.PermissionA}|{rule.PermissionB}")
            .Should()
            .OnlyHaveUniqueItems();
    }
}
