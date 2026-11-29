using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Domain;

/// <summary>
/// Checks one stored chain ordered by <see cref="AuditChainLink.ChainSequence"/>.
/// Sequence gaps are allowed. The first link must use the genesis previous hash.
/// Each later link must repeat the previous record hash. UTC dates must not move backwards,
/// so the first event of a later day is tied to the chain tip of the previous populated day.
/// </summary>
public static class AuditChainVerifier
{
    public static Result Verify(IReadOnlyList<AuditChainLink> links)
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
            var expectedPrevious = index == 0
                ? AuditHash.CopyGenesis()
                : ordered[index - 1].RecordHash;
            if (!link.PreviousHash.AsSpan().SequenceEqual(expectedPrevious))
            {
                return Result.Failure(index == 0 ? AuditErrors.GenesisMissing() : AuditErrors.ChainBroken());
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
