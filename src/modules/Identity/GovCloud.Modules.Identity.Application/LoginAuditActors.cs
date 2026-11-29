namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Actor id used when a login failure has no matching local account row.
/// Not a <c>user_account</c> foreign key; audit.actor_id has none.
/// </summary>
public static class LoginAuditActors
{
    public static readonly Guid Unknown = Guid.Parse("019a0000-0000-7000-8000-000000000071");
}
