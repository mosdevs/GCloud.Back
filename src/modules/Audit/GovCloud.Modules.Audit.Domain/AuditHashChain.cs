using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GovCloud.Modules.Audit.Domain;

/// <summary>
/// SHA-256 over UTF-8 canonical text, version <c>GC-AUDIT-HASH-V1</c>.
/// Lines are separated by LF and there is no trailing newline.
/// Line order: version, id (guid N), occurred_at (7 fractional digits, Z),
/// chain sequence, actor id, active role, action, entity type, entity id or '-',
/// subproject id or '-', classification code, client IP or '-', trace id or '-',
/// canonical change-summary JSON, previous hash as 64 lowercase hex characters.
/// The genesis previous hash is 32 zero bytes.
/// </summary>
public static class AuditHashChain
{
    public const string Version = "GC-AUDIT-HASH-V1";

    public static string Canonical(AuditEventBody body, long chainSequence, ReadOnlySpan<byte> previousHash)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (chainSequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chainSequence));
        }

        if (previousHash.Length != AuditLimits.HashLength)
        {
            throw new ArgumentException("Previous hash must be 32 bytes.", nameof(previousHash));
        }

        var builder = new StringBuilder(512);
        builder.Append(Version);
        Append(builder, body.Id.ToString("N"));
        Append(builder, AuditEventTime.Format(body.OccurredAt));
        Append(builder, chainSequence.ToString(CultureInfo.InvariantCulture));
        Append(builder, body.ActorId.ToString("N"));
        Append(builder, body.ActiveRole);
        Append(builder, body.Action);
        Append(builder, body.EntityType);
        Append(builder, FormatId(body.EntityId));
        Append(builder, FormatId(body.SubprojectId));
        Append(builder, body.ClassificationCode);
        Append(builder, body.ClientIp ?? "-");
        Append(builder, body.TraceId ?? "-");
        Append(builder, body.ChangeSummaryJson);
        Append(builder, AuditHash.ToHex(previousHash));
        return builder.ToString();
    }

    public static byte[] CanonicalBytes(AuditEventBody body, long chainSequence, ReadOnlySpan<byte> previousHash) =>
        Encoding.UTF8.GetBytes(Canonical(body, chainSequence, previousHash));

    public static byte[] Compute(AuditEventBody body, long chainSequence, ReadOnlySpan<byte> previousHash) =>
        SHA256.HashData(CanonicalBytes(body, chainSequence, previousHash));

    private static void Append(StringBuilder builder, string value)
    {
        builder.Append('\n');
        builder.Append(value);
    }

    private static string FormatId(Guid? id) => id is Guid value ? value.ToString("N") : "-";
}
