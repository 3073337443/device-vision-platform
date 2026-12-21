using System.Security.Cryptography;
using System.Text;

namespace DeviceVision.Api.Auth;

public static class PasswordHasher
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;
    private const string Prefix = "v1";

    // Used to equalize timing when a username does not exist.
    private static readonly string DummyHash = Hash("dummy-password-for-timing");

    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"{Prefix}.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public static bool Verify(string password, string hashed)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hashed)) return false;

        var parts = hashed.Split('.');
        if (parts.Length != 4 || parts[0] != Prefix || !int.TryParse(parts[1], out var iterations)) return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static void PerformDummyVerify(string password)
    {
        _ = Verify(password, DummyHash);
    }
}

public static class PasswordPolicy
{
    public const int MinLength = 8;

    public static bool IsSatisfiedBy(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength) return false;
        var hasLetter = password.Any(char.IsLetter);
        var hasDigit = password.Any(char.IsDigit);
        return hasLetter && hasDigit;
    }
}
