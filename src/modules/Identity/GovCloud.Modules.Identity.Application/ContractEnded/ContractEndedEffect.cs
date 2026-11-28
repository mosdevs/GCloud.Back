namespace GovCloud.Modules.Identity.Application;

public sealed record ContractEndedEffect(
    int InvitationsRevoked,
    int InvitationsAlreadyClosed,
    int AccountsDeactivated,
    int AccountsAlreadyInactive);
