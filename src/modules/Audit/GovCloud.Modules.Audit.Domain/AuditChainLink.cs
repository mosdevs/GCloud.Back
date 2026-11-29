namespace GovCloud.Modules.Audit.Domain;

public sealed class AuditChainLink
{
    public AuditChainLink(AuditEventBody body, long chainSequence, byte[] previousHash, byte[] recordHash)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(previousHash);
        ArgumentNullException.ThrowIfNull(recordHash);
        if (chainSequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chainSequence));
        }

        if (previousHash.Length != AuditLimits.HashLength || recordHash.Length != AuditLimits.HashLength)
        {
            throw new ArgumentException("Audit hashes must be 32 bytes.");
        }

        Body = body;
        ChainSequence = chainSequence;
        PreviousHash = previousHash.ToArray();
        RecordHash = recordHash.ToArray();
    }

    public AuditEventBody Body { get; }

    public long ChainSequence { get; }

    public byte[] PreviousHash { get; }

    public byte[] RecordHash { get; }
}
