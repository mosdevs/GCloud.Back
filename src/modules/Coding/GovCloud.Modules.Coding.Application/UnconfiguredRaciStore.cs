using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public sealed class UnconfiguredRaciStore : IRaciStore
{
    public Task<Result<RaciMatrix?>> ExecuteAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        string decisionType,
        Func<WbsNode, WbsLevelDefinition, RaciMatrix?, Result<RaciMatrix?>> operation,
        Func<WbsNode, RaciMatrix?, AuditEventDraft?> buildAudit,
        bool write,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<RaciMatrix?>(CodingErrors.StoreUnavailable()));
}
