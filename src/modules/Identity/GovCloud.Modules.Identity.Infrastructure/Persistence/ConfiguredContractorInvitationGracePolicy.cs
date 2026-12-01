using GovCloud.Modules.Identity.Application;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class ConfiguredContractorInvitationGracePolicy(IOptions<ContractorInvitationOptions> options)
    : IContractorInvitationGracePolicy
{
    public int PostContractGraceDays => options.Value.PostContractGraceDays;
}
