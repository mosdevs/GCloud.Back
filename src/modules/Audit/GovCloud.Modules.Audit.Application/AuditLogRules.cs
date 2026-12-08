using System.Globalization;
using System.Text;
using GovCloud.Modules.Audit.Contracts;

namespace GovCloud.Modules.Audit.Application;

public static class AuditLogRules
{
    public const int MaximumPageSize = 500;
    public const int MaximumExportSize = 5000;

    public static bool IsValid(AuditLogQuery query, AuditLogAccess access, bool export = false) =>
        query.From.Offset == TimeSpan.Zero && query.To.Offset == TimeSpan.Zero
        && query.To > query.From && query.To - query.From <= TimeSpan.FromDays(31)
        && query.AfterSequence >= 0
        && query.Limit >= 1 && query.Limit <= (export ? MaximumExportSize : MaximumPageSize)
        && query.ActorId != Guid.Empty
        && (query.Action is null || (query.Action.Length is >= 1 and <= 100
            && query.Action.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')))
        && (access.Global ? access.SubprojectId is null : access.SubprojectId is Guid id && id != Guid.Empty)
        && access.Classifications.Count > 0
        && access.Classifications.All(c => c is "normal" or "internal" or "confidential");

    public static byte[] Csv(IReadOnlyList<AuditLogEntry> entries, CancellationToken cancellationToken = default)
    {
        if (entries.Count > MaximumExportSize)
        {
            throw new ArgumentOutOfRangeException(nameof(entries));
        }

        var builder = new StringBuilder("id,sequence,occurredAt,actorId,action,entityType,entityId,subprojectId,classification\r\n");
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new[] { entry.Id.ToString(), entry.Sequence.ToString(CultureInfo.InvariantCulture),
                entry.OccurredAt.ToString("O", CultureInfo.InvariantCulture), entry.ActorId.ToString(),
                entry.Action, entry.EntityType, entry.EntityId?.ToString() ?? "", entry.SubprojectId?.ToString() ?? "", entry.Classification };
            builder.AppendJoin(',', values.Select(CsvCell)).Append("\r\n");
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(builder.ToString())).ToArray();
    }

    private static string CsvCell(string value)
    {
        var first = value.AsSpan().TrimStart();
        if (!first.IsEmpty && first[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
