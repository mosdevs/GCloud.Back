using GovCloud.Modules.Coding.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public interface IWbsNodeService
{
    Task<Result<IReadOnlyList<WbsNodeView>>> ListAsync(
        CodingActorContext actor,
        Guid? subprojectId = null,
        Guid? parentId = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default,
        WbsNodeQuery? queryOptions = null);

    Task<Result<WbsNodeView>> GetByIdAsync(
        CodingActorContext actor,
        Guid nodeId,
        CancellationToken cancellationToken = default);

    Task<Result<WbsNodeView>> CreateAsync(
        CodingActorContext actor,
        CreateWbsNodeCommand command,
        CancellationToken cancellationToken = default);

    Task<Result<WbsNodeView>> UpdateAsync(
        CodingActorContext actor,
        UpdateWbsNodeCommand command,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        CodingActorContext actor,
        Guid nodeId,
        CancellationToken cancellationToken = default);
}
