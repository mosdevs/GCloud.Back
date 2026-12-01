using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IUserAccountDeactivationStore
{
    Task<UserAccount?> FindTrackedAsync(Guid userAccountId, CancellationToken cancellationToken);

    Task CompleteSessionRevocationAsync(Guid userAccountId, CancellationToken cancellationToken);

    Task<Result> CommitDisableAsync(
        UserAccount account,
        OutboxMessage message,
        AuditEventDraft accessChangeAudit,
        CancellationToken cancellationToken);
}
