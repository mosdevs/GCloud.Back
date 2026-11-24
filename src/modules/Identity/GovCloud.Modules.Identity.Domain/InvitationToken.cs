using System.Buffers.Text;
using System.Security.Cryptography;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// One-time invitation token helpers. Plaintext is Base64Url of 32 CSPRNG bytes; only SHA-256 of the raw bytes is stored.
/// </summary>
public static class InvitationToken
{
    public const int EntropyBytes = 32;
    public const int HashBytes = 32;
    public const int PlaintextLength = 43;

    public static bool TryHash(string? plaintext, out byte[] hash)
    {
        hash = [];
        if (plaintext is null || plaintext.Length != PlaintextLength)
        {
            return false;
        }

        for (var i = 0; i < plaintext.Length; i++)
        {
            var ch = plaintext[i];
            if (ch is '+' or '/' or '=' || char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        Span<byte> raw = stackalloc byte[EntropyBytes];
        if (!Base64Url.TryDecodeFromChars(plaintext.AsSpan(), raw, out var bytesWritten)
            || bytesWritten != EntropyBytes)
        {
            return false;
        }

        hash = SHA256.HashData(raw);
        return true;
    }

    public static bool FixedTimeEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) =>
        CryptographicOperations.FixedTimeEquals(left, right);

    internal static string GeneratePlaintext(out byte[] hash)
    {
        Span<byte> raw = stackalloc byte[EntropyBytes];
        RandomNumberGenerator.Fill(raw);
        hash = SHA256.HashData(raw);
        return Base64Url.EncodeToString(raw);
    }
}
