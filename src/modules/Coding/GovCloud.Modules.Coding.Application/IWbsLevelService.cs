using GovCloud.Modules.Coding.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public interface IWbsLevelService
{
    Task<Result<IReadOnlyList<WbsLevelView>>> ListAsync(
        CodingActorContext actor,
        bool includeInactive = false,
        CancellationToken cancellationToken = default);

    Task<Result<WbsLevelView>> GetByIdAsync(
        CodingActorContext actor,
        Guid levelId,
        CancellationToken cancellationToken = default);

    Task<Result<WbsLevelView>> CreateAsync(
        CodingActorContext actor,
        CreateWbsLevelCommand command,
        CancellationToken cancellationToken = default);

    Task<Result<WbsLevelView>> UpdateAsync(
        CodingActorContext actor,
        UpdateWbsLevelCommand command,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        CodingActorContext actor,
        Guid levelId,
        CancellationToken cancellationToken = default);
}
