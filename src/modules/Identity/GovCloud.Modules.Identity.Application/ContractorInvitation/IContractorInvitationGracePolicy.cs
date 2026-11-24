namespace GovCloud.Modules.Identity.Application;

public interface IContractorInvitationGracePolicy
{
    int PostContractGraceDays { get; }
}
