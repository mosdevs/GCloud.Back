using System.Net;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Ids;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Domain;

/// <summary>
/// Validated audit event before the chain position and hashes are assigned.
/// </summary>
public sealed class AuditEventBody
{
    private AuditEventBody(
        Guid id,
        Instant occurredAt,
        Guid actorId,
        string activeRole,
        string action,
        string entityType,
        Guid? entityId,
        Guid? subprojectId,
        string classificationCode,
        string? clientIp,
        string? traceId,
        IReadOnlyList<AuditChangeField> changes,
        string changeSummaryJson)
    {
        Id = id;
        OccurredAt = occurredAt;
        ActorId = actorId;
        ActiveRole = activeRole;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        SubprojectId = subprojectId;
        ClassificationCode = classificationCode;
        ClientIp = clientIp;
        TraceId = traceId;
        Changes = changes;
        ChangeSummaryJson = changeSummaryJson;
    }

    public Guid Id { get; }

    public Instant OccurredAt { get; }

    public Guid ActorId { get; }

    public string ActiveRole { get; }

    public string Action { get; }

    public string EntityType { get; }

    public Guid? EntityId { get; }

    public Guid? SubprojectId { get; }

    public string ClassificationCode { get; }

    public string? ClientIp { get; }

    public string? TraceId { get; }

    public IReadOnlyList<AuditChangeField> Changes { get; }

    public string ChangeSummaryJson { get; }

    public static Result<AuditEventBody> Create(AuditEventDraft draft, Instant utcNow, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.ActorId == Guid.Empty)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.RequiredField("actor_id"));
        }

        if (draft.Changes is null)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.RequiredField("changes"));
        }

        if (!TryToken(draft.ActiveRole, out var activeRole))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("active_role"));
        }

        if (!TryToken(draft.Action, out var action))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("action"));
        }

        if (!TryToken(draft.EntityType, out var entityType))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("entity_type"));
        }

        if (draft.EntityId == Guid.Empty)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("entity_id"));
        }

        if (draft.SubprojectId == Guid.Empty)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("subproject_id"));
        }

        if (!DataClassification.TryParse(draft.ClassificationCode, out var classification))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("classification_code"));
        }

        if (!TryIp(draft.ClientIp, out var clientIp))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("client_ip"));
        }

        if (!TryTrace(draft.TraceId, out var traceId))
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("trace_id"));
        }

        var changes = NormalizeChanges(draft.Changes);
        if (changes.IsFailure)
        {
            return Result.Failure<AuditEventBody>(changes.Error);
        }

        var occurredAt = AuditEventTime.TruncateToMicroseconds(draft.OccurredAt ?? utcNow);
        var year = occurredAt.UtcDateTime.Year;
        if (year < AuditLimits.MinYear || year > AuditLimits.MaxYear)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.OccurredAtOutOfRange());
        }

        var eventId = id ?? global::GovCloud.SharedKernel.Ids.EntityId.New(occurredAt);
        if (eventId == Guid.Empty)
        {
            return Result.Failure<AuditEventBody>(AuditErrors.InvalidField("id"));
        }

        var json = AuditChangeSummaryJson.Write(changes.Value);
        return Result.Success(new AuditEventBody(
            eventId,
            occurredAt,
            draft.ActorId,
            activeRole,
            action,
            entityType,
            draft.EntityId,
            draft.SubprojectId,
            classification.Code,
            clientIp,
            traceId,
            changes.Value,
            json));
    }

    private static Result<IReadOnlyList<AuditChangeField>> NormalizeChanges(IReadOnlyList<AuditChangeField> changes)
    {
        if (changes.Count > AuditLimits.MaxFields)
        {
            return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("changes"));
        }

        var normalized = new List<AuditChangeField>(changes.Count);
        for (var index = 0; index < changes.Count; index++)
        {
            var field = changes[index];
            if (field is null)
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("changes"));
            }

            var shaped = NormalizeField(field);
            if (shaped.IsFailure)
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(shaped.Error);
            }

            normalized.Add(shaped.Value);
        }

        normalized.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        for (var index = 1; index < normalized.Count; index++)
        {
            if (string.Equals(normalized[index].Name, normalized[index - 1].Name, StringComparison.Ordinal))
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("changes"));
            }
        }

        return Result.Success<IReadOnlyList<AuditChangeField>>(normalized);
    }

    private static Result<AuditChangeField> NormalizeField(AuditChangeField field)
    {
        if (string.IsNullOrWhiteSpace(field.Name))
        {
            return Result.Failure<AuditChangeField>(AuditErrors.RequiredField("change_name"));
        }

        var name = field.Name.Trim().ToLowerInvariant();
        if (!AuditTextRules.IsFieldName(name))
        {
            return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_name"));
        }

        if (AuditSummaryRules.IsSecretField(name))
        {
            return Result.Failure<AuditChangeField>(AuditErrors.SensitiveSummary());
        }

        var financialName = SensitiveFinancialFieldRedactor.IsSensitiveKey(name);
        switch (field.Kind)
        {
            case AuditChangeKind.Value:
                if (field.FinancialPermissionGranted is not null)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_name"));
                }

                if (financialName)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.FinancialSummary());
                }

                if (!IsWithinValueLimits(field.Before) || !IsWithinValueLimits(field.After))
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_value"));
                }

                if (AuditSummaryRules.LooksLikeSecretValue(field.Before)
                    || AuditSummaryRules.LooksLikeSecretValue(field.After))
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.SensitiveSummary());
                }

                return Result.Success(AuditChangeField.Value(name, field.Before, field.After));
            case AuditChangeKind.Financial:
                if (field.Before is not null || field.After is not null || field.FinancialPermissionGranted is not bool permission)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.FinancialSummary());
                }

                return Result.Success(AuditChangeField.Financial(name, permission));
            case AuditChangeKind.Confidential:
                if (field.Before is not null || field.After is not null || field.FinancialPermissionGranted is not null)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_name"));
                }

                if (financialName)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.FinancialSummary());
                }

                return Result.Success(AuditChangeField.Confidential(name));
            default:
                return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_name"));
        }
    }

    private static bool IsWithinValueLimits(string? value) =>
        value is null || (value.Length <= AuditLimits.MaxChangeValueLength && !value.Contains('\0'));

    private static bool TryToken(string? value, out string token)
    {
        token = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        token = value.Trim();
        return AuditTextRules.IsToken(token);
    }

    private static bool TryIp(string? value, out string? ip)
    {
        ip = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > AuditLimits.MaxIpLength || !IPAddress.TryParse(trimmed, out var address))
        {
            return false;
        }

        ip = address.ToString();
        return ip.Length <= AuditLimits.MaxIpLength;
    }

    private static bool TryTrace(string? value, out string? traceId)
    {
        traceId = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        traceId = value.Trim();
        return AuditTextRules.IsTrace(traceId);
    }
}
