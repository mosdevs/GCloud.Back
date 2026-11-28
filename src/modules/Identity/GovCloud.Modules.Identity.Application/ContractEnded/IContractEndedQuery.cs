namespace GovCloud.Modules.Identity.Application;

public interface IContractEndedQuery
{
    Task<IReadOnlyList<Guid>> ListPendingInvitationIdsAsync(Guid contractId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListContractorAccountIdsAsync(Guid contractId, CancellationToken cancellationToken);
}
