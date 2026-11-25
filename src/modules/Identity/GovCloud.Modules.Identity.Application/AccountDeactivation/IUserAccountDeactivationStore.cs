using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IUserAccountDeactivationStore
{
    Task<UserAccount?> FindTrackedAsync(Guid userAccountId, CancellationToken cancellationToken);

    Task<Result> CommitDisableAsync(
        UserAccount account,
        OutboxMessage message,
        CancellationToken cancellationToken);
}
