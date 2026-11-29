using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Domain;

/// <summary>
/// Checks one stored chain ordered by <see cref="AuditChainLink.ChainSequence"/>.
/// Sequence gaps are allowed. <see cref="Verify"/> requires the first link to use the genesis
/// previous hash. <see cref="VerifyAnchoredWindow"/> is a later window whose first link is the
/// prior tip: that tip's previous hash is not required to be genesis, and every following link
/// must still repeat the previous record hash. UTC dates must not move backwards.
/// </summary>
public static class AuditChainVerifier
{
    public static Result Verify(IReadOnlyList<AuditChainLink> links) =>
        VerifyCore(links, requireGenesis: true);

    public static Result VerifyAnchoredWindow(IReadOnlyList<AuditChainLink> linksIncludingPriorTip) =>
        VerifyCore(linksIncludingPriorTip, requireGenesis: false);

    private static Result VerifyCore(IReadOnlyList<AuditChainLink> links, bool requireGenesis)
    {
        ArgumentNullException.ThrowIfNull(links);
        if (links.Count == 0)
        {
            return Result.Success();
        }

        var ordered = new AuditChainLink[links.Count];
        for (var index = 0; index < links.Count; index++)
        {
            var link = links[index];
            if (link is null)
            {
                return Result.Failure(AuditErrors.ChainBroken());
            }

            ordered[index] = link;
        }

        Array.Sort(ordered, static (left, right) => left.ChainSequence.CompareTo(right.ChainSequence));
        for (var index = 1; index < ordered.Length; index++)
        {
            if (ordered[index].ChainSequence == ordered[index - 1].ChainSequence)
            {
                return Result.Failure(AuditErrors.ChainBroken());
            }
        }

        for (var index = 0; index < ordered.Length; index++)
        {
            var link = ordered[index];
            if (index == 0)
            {
                if (requireGenesis && !link.PreviousHash.AsSpan().SequenceEqual(AuditHash.CopyGenesis()))
                {
                    return Result.Failure(AuditErrors.GenesisMissing());
                }
            }
            else if (!link.PreviousHash.AsSpan().SequenceEqual(ordered[index - 1].RecordHash))
            {
                return Result.Failure(AuditErrors.ChainBroken());
            }

            var computed = AuditHashChain.Compute(link.Body, link.ChainSequence, link.PreviousHash);
            if (!computed.AsSpan().SequenceEqual(link.RecordHash))
            {
                return Result.Failure(AuditErrors.HashMismatch());
            }

            if (index > 0
                && AuditEventTime.UtcDate(link.Body.OccurredAt) < AuditEventTime.UtcDate(ordered[index - 1].Body.OccurredAt))
            {
                return Result.Failure(AuditErrors.DayRegression());
            }
        }

        return Result.Success();
    }
}
