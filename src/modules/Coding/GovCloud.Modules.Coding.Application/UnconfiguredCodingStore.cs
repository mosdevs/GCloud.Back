using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public sealed class UnconfiguredCodingStore : ICodingStore
{
    public Task<IReadOnlyList<WbsLevelDefinition>> ListLevelsAsync(
        bool includeInactive,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<WbsLevelDefinition>>([]);

    public Task<WbsLevelDefinition?> FindLevelByIdAsync(
        Guid levelId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<WbsLevelDefinition?>(null);

    public Task<Result<WbsLevelDefinition>> CommitCreateLevelAsync(
        WbsLevelDefinition level,
        Func<IReadOnlySet<Guid>, Result> validateParentLevels,
        AuditEventDraft auditDraft,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<WbsLevelDefinition>(CodingErrors.StoreUnavailable()));

    public Task<Result<WbsLevelDefinition>> CommitUpdateLevelAsync(
        Guid levelId,
        Func<WbsLevelDefinition, IReadOnlySet<Guid>, Result> update,
        Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<WbsLevelDefinition>(CodingErrors.StoreUnavailable()));

    public Task<Result> CommitDeleteLevelAsync(
        Guid levelId,
        Func<WbsLevelDefinition, bool, Result> delete,
        Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure(CodingErrors.StoreUnavailable()));

    public Task<IReadOnlyList<WbsNode>> ListNodesAsync(
        RlsSessionContext rlsSession,
        Guid? subprojectId,
        Guid? parentId,
        bool includeInactive,
        CancellationToken cancellationToken = default,
        WbsNodeQuery? queryOptions = null) =>
        Task.FromResult<IReadOnlyList<WbsNode>>([]);

    public Task<Result<WbsNode?>> FindNodeByIdAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, AuditEventDraft?> buildConfidentialViewAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<WbsNode?>(CodingErrors.StoreUnavailable()));

    public Task<Result<WbsNode>> CommitCreateNodeAsync(
        RlsSessionContext rlsSession,
        Guid levelId,
        Guid? parentId,
        Func<WbsLevelDefinition, WbsNode?, WbsLevelDefinition?, int, int, Result<WbsNode>> buildNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<WbsNode>(CodingErrors.StoreUnavailable()));

    public Task<Result<WbsNode>> CommitUpdateNodeAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, Result> updateNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<WbsNode>(CodingErrors.StoreUnavailable()));

    public Task<Result> CommitDeleteNodeAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, bool, Result> deleteNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure(CodingErrors.StoreUnavailable()));
}
