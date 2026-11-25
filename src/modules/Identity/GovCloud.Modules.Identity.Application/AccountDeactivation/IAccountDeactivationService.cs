using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public interface IAccountDeactivationService
{
    Task<Result> DeactivateAsync(DeactivateUserAccount command, CancellationToken cancellationToken);
}
