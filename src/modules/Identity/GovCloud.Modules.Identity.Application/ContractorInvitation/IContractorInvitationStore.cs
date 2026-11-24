using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IContractorInvitationStore
{
    Task<Result> CommitIssuedAsync(
        ContractorInvitation invitation,
        OutboxMessage letter,
        CancellationToken cancellationToken);

    Task<Result<AcceptedContractorInvitation>> CommitAcceptanceAsync(
        byte[] tokenHash,
        Func<ContractorInvitation, AcceptanceDecision> decide,
        CancellationToken cancellationToken);

    Task<Result> CommitRevocationAsync(
        Guid invitationId,
        Func<ContractorInvitation, RevocationDecision> decide,
        CancellationToken cancellationToken);
}
