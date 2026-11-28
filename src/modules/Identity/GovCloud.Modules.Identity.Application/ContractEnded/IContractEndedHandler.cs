using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IContractEndedHandler
{
    Task<Result<ContractEndedEffect>> HandleAsync(
        ContractEnded message,
        string? traceId,
        CancellationToken cancellationToken);
}
