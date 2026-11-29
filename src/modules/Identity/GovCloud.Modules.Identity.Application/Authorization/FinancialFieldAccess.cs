using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// One classified financial row paired with the resource attributes used for the matrix check.
/// </summary>
public sealed record FinancialReadRow(AuthorizationResource Resource, FinancialRecordSource Source);

/// <summary>
/// Visible financial response. <see cref="Payload"/> is the only object a caller may serialize.
/// A hidden row has <see cref="IsVisible"/> false and a null payload. Amounts are a different DTO, never null placeholders.
/// </summary>
public readonly record struct FinancialReadResult
{
    public static FinancialReadResult Hidden { get; } = default;

    public bool IsVisible { get; private init; }

    public FinancialRecordDto? Record { get; private init; }

    public FinancialRecordWithAmountsDto? WithAmounts { get; private init; }

    public bool IncludesFinancialFields => WithAmounts is not null;

    public object? Payload => IncludesFinancialFields ? WithAmounts : Record;

    public static FinancialReadResult Redacted(FinancialRecordDto record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new FinancialReadResult { IsVisible = true, Record = record };
    }

    public static FinancialReadResult Full(FinancialRecordWithAmountsDto record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new FinancialReadResult { IsVisible = true, WithAmounts = record };
    }
}

/// <summary>
/// Applies the classification ceiling and ACC-03 before a financial DTO is returned.
/// A row above the ceiling, or a row the caller cannot view, is omitted from list and get.
/// </summary>
public static class FinancialFieldAccess
{
    public static bool CanView(
        IAuthorizationDecision decisions,
        AuthorizationSubject? subject,
        AuthorizationResource resource)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        ArgumentNullException.ThrowIfNull(resource);
        return decisions.Authorize(subject, AuthorizationAction.ViewFinancialFields, resource).IsAllowed;
    }

    public static FinancialReadResult Get(
        IAuthorizationDecision decisions,
        AuthorizationSubject? subject,
        AuthorizationResource resource,
        FinancialRecordSource source,
        DataClassification ceiling)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(source);

        if (resource.ResourceId != source.Id)
        {
            return FinancialReadResult.Hidden;
        }

        if (!ClassifiedRecordAccess.IsVisible(source.Classification, ceiling))
        {
            return FinancialReadResult.Hidden;
        }

        if (DataClassification.TryParse(resource.ClassificationCode, out var claimed)
            && claimed != source.Classification)
        {
            return FinancialReadResult.Hidden;
        }

        if (!decisions.Authorize(subject, AuthorizationAction.View, resource).IsAllowed)
        {
            return FinancialReadResult.Hidden;
        }

        return CanView(decisions, subject, resource)
            ? FinancialReadResult.Full(FinancialFieldProjection.WithAmounts(source))
            : FinancialReadResult.Redacted(FinancialFieldProjection.WithoutAmounts(source));
    }

    public static IReadOnlyList<FinancialReadResult> List(
        IAuthorizationDecision decisions,
        AuthorizationSubject? subject,
        IEnumerable<FinancialReadRow> rows,
        DataClassification ceiling)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        ArgumentNullException.ThrowIfNull(rows);

        var visible = new List<FinancialReadResult>();
        foreach (var row in rows)
        {
            if (row is null)
            {
                continue;
            }

            var read = Get(decisions, subject, row.Resource, row.Source, ceiling);
            if (read.IsVisible)
            {
                visible.Add(read);
            }
        }

        return visible;
    }
}
