using AwesomeAssertions;
using Santechture.Modules.Iam.Security;
using Xunit;

namespace Santechture.Tests.Unit.Iam;

public sealed class Argon2idPasswordHasherTests
{
    private const string Password = "Santechture#Admin2026";
    private readonly Argon2idPasswordHasher _hasher = new();

    [Fact]
    public void Hash_then_verify_round_trips()
    {
        var hash = _hasher.Hash(Password);

        hash.Should().StartWith("argon2id$");
        _hasher.Verify(hash, Password).Should().BeTrue();
        _hasher.Verify(hash, "Wrong#Password123").Should().BeFalse();
    }

    [Fact]
    public void Same_password_produces_different_salted_hashes()
    {
        var first = _hasher.Hash(Password);
        var second = _hasher.Hash(Password);

        first.Should().NotBe(second);
        _hasher.Verify(first, Password).Should().BeTrue();
        _hasher.Verify(second, Password).Should().BeTrue();
    }

    [Fact]
    public void Current_hash_does_not_need_rehash()
    {
        _hasher.NeedsRehash(_hasher.Hash(Password)).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("argon2id$19456$2$1$not-base64$also-not-base64")]
    [InlineData("argon2i$19456$2$1$c2FsdA==$aGFzaA==")]
    public void Malformed_or_legacy_hashes_are_rejected(string stored)
    {
        _hasher.Verify(stored, Password).Should().BeFalse();
        _hasher.NeedsRehash(stored).Should().BeTrue();
    }
}
