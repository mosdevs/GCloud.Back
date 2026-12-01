using GovCloud.Modules.Identity.Domain;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class ContractorInvitationOptionsValidator : IValidateOptions<ContractorInvitationOptions>
{
    private const string FailMessage =
        "Identity:ContractorInvitation:PostContractGraceDays must be between 0 and 90.";

    public ValidateOptionsResult Validate(string? name, ContractorInvitationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return ContractorInvitationRules.ValidateGrace(options.PostContractGraceDays).IsSuccess
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(FailMessage);
    }
}
