using System.Security.Cryptography;
using System.Text;

namespace MarketBlog;

public static class AdminPasswordVerifier
{
    public static bool Verify(string? configuredPassword, string? suppliedPassword)
    {
        if (string.IsNullOrEmpty(configuredPassword) || string.IsNullOrEmpty(suppliedPassword))
            return false;

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(configuredPassword));
        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedPassword));
        return CryptographicOperations.FixedTimeEquals(expected, supplied);
    }
}
