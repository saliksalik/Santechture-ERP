using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Santechture.Modules.Iam.Security;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string storedHash, string password);

    bool NeedsRehash(string storedHash);
}

/// <summary>Argon2id with the OWASP-recommended minimum profile: 19 MiB memory, 2 iterations, 1 lane.</summary>
public sealed class Argon2idPasswordHasher : IPasswordHasher
{
    private const string Algorithm = "argon2id";
    private const int MemoryKiB = 19456;
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Derive(password, salt, MemoryKiB, Iterations, Parallelism, HashSize);
        return $"{Algorithm}${MemoryKiB}${Iterations}${Parallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string storedHash, string password)
    {
        if (!TryParse(storedHash, out var memory, out var iterations, out var parallelism, out var salt, out var expected))
        {
            return false;
        }

        var actual = Derive(password, salt, memory, iterations, parallelism, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public bool NeedsRehash(string storedHash) =>
        !TryParse(storedHash, out var memory, out var iterations, out var parallelism, out _, out _)
        || memory != MemoryKiB
        || iterations != Iterations
        || parallelism != Parallelism;

    private static byte[] Derive(string password, byte[] salt, int memoryKiB, int iterations, int parallelism, int hashSize)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKiB,
            Iterations = iterations,
            DegreeOfParallelism = parallelism
        };
        return argon2.GetBytes(hashSize);
    }

    private static bool TryParse(
        string stored,
        out int memoryKiB,
        out int iterations,
        out int parallelism,
        out byte[] salt,
        out byte[] hash)
    {
        memoryKiB = 0;
        iterations = 0;
        parallelism = 0;
        salt = [];
        hash = [];

        var parts = stored.Split('$');
        if (parts.Length != 6 || parts[0] != Algorithm)
        {
            return false;
        }

        if (!int.TryParse(parts[1], out memoryKiB)
            || !int.TryParse(parts[2], out iterations)
            || !int.TryParse(parts[3], out parallelism))
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(parts[4]);
            hash = Convert.FromBase64String(parts[5]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && hash.Length > 0;
    }
}
