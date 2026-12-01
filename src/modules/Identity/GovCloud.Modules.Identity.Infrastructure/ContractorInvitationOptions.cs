using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class ContractorInvitationOptions
{
    public const string SectionName = "Identity:ContractorInvitation";

    public int PostContractGraceDays { get; set; } = ContractorInvitationRules.DefaultPostContractGraceDays;
}
