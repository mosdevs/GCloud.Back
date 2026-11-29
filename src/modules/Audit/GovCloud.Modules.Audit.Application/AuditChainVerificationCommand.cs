using System.Globalization;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Application;

/// <summary>
/// Verifies an inclusive UTC date window of the audit chain.
/// The caller supplies the links inside the window and, when one exists, the single tip
/// immediately before <paramref name="from"/>. That tip lets the first day link to the
/// previous record hash. A window that starts at the chain head must use the genesis hash.
/// </summary>
public static class AuditChainVerificationCommand
{
    public const int SuccessExitCode = 0;

    public const int UsageExitCode = 1;

    public const int VerificationFailedExitCode = 2;

    public static Result VerifyRange(
        IReadOnlyList<AuditChainLink> links,
        DateOnly from,
        DateOnly toInclusive)
    {
        ArgumentNullException.ThrowIfNull(links);
        if (toInclusive < from)
        {
            return Result.Failure(AuditErrors.InvalidRange());
        }

        AuditChainLink? prior = null;
        var inRange = new List<AuditChainLink>(links.Count);
        foreach (var link in links)
        {
            if (link is null)
            {
                return Result.Failure(AuditErrors.ChainBroken());
            }

            var date = AuditEventTime.UtcDate(link.Body.OccurredAt);
            if (date < from)
            {
                if (prior is not null)
                {
                    return Result.Failure(AuditErrors.ChainBroken());
                }

                prior = link;
            }
            else if (date > toInclusive)
            {
                return Result.Failure(AuditErrors.InvalidRange());
            }
            else
            {
                inRange.Add(link);
            }
        }

        if (prior is null)
        {
            return AuditChainVerifier.Verify(inRange);
        }

        var window = new AuditChainLink[inRange.Count + 1];
        window[0] = prior;
        for (var index = 0; index < inRange.Count; index++)
        {
            window[index + 1] = inRange[index];
        }

        return AuditChainVerifier.VerifyAnchoredWindow(window);
    }

    public static bool TryParseRange(
        IReadOnlyList<string> args,
        out DateOnly from,
        out DateOnly toInclusive,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        from = default;
        toInclusive = default;
        error = null;
        string? fromText = null;
        string? toText = null;
        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            if (arg is "--from" && index + 1 < args.Count)
            {
                fromText = args[++index];
                continue;
            }

            if (arg is "--to" && index + 1 < args.Count)
            {
                toText = args[++index];
                continue;
            }

            error = "Usage: --from yyyy-MM-dd --to yyyy-MM-dd";
            return false;
        }

        if (fromText is null || toText is null)
        {
            error = "Usage: --from yyyy-MM-dd --to yyyy-MM-dd";
            return false;
        }

        if (!DateOnly.TryParseExact(fromText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from)
            || !DateOnly.TryParseExact(toText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out toInclusive))
        {
            error = "Dates must be UTC calendar days in yyyy-MM-dd form.";
            return false;
        }

        if (toInclusive < from)
        {
            error = "The --to date must be on or after --from.";
            return false;
        }

        return true;
    }
}
