namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Fixed actor used for automated ContractEnded side effects. Not a login account.
/// </summary>
public static class ContractEndedActors
{
    public static readonly Guid System = Guid.Parse("019a0000-0000-7000-8000-000000000056");
}
