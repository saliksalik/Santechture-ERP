namespace Santechture.Modules.Iam.Security;

/// <summary>Pre-computed hash verified on unknown-email logins so response timing does not reveal whether an account exists.</summary>
public sealed class DummyPasswordHash(IPasswordHasher hasher)
{
    public string Value { get; } = hasher.Hash("santechture-timing-equalizer");
}
