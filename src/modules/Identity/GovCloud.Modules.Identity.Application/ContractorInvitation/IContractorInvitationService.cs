using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IContractorInvitationService
{
    Task<Result<IssuedContractorInvitation>> IssueAsync(
        IssueContractorInvitation command,
        CancellationToken cancellationToken);

    Task<Result<AcceptedContractorInvitation>> AcceptAsync(
        AcceptContractorInvitation command,
        CancellationToken cancellationToken);

    Task<Result> RevokeAsync(
        RevokeContractorInvitation command,
        CancellationToken cancellationToken);
}
