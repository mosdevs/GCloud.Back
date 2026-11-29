namespace GovCloud.Modules.Audit.Domain;

public static class AuditHash
{
    public const string GenesisHex = "0000000000000000000000000000000000000000000000000000000000000000";

    public static byte[] CopyGenesis() => new byte[AuditLimits.HashLength];

    public static bool IsGenesis(ReadOnlySpan<byte> hash) =>
        hash.Length == AuditLimits.HashLength && !hash.ContainsAnyExcept((byte)0);

    public static string ToHex(ReadOnlySpan<byte> hash)
    {
        if (hash.Length != AuditLimits.HashLength)
        {
            throw new ArgumentException("Audit hash must be 32 bytes.", nameof(hash));
        }

        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
