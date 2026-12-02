using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public sealed class UnconfiguredObsStore : IObsStore
{
    public Task<Result<IReadOnlyList<ObsUnit>>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<IReadOnlyList<ObsUnit>>(CodingErrors.StoreUnavailable()));

    public Task<Result<ObsUnit>> CommitAsync(Func<IReadOnlyList<ObsUnit>, Result<ObsUnit>> mutate,
        Func<ObsUnit, AuditEventDraft> buildAudit, bool add, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<ObsUnit>(CodingErrors.StoreUnavailable()));
}
