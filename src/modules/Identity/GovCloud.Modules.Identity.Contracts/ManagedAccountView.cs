namespace GovCloud.Modules.Identity.Contracts;

/// <summary>Administrative projection. Credentials and provider subject IDs are never included.</summary>
public sealed record ManagedAccountView(Guid Id, string BusinessCode, string DisplayName, string Status, string Revision);

public sealed record AccountSessionView(string Handle, long StartedMilliseconds, long LastAccessMilliseconds);

public sealed record CreateManagedAccount(string BusinessCode, string Username, string Email, string DisplayName);
public sealed record UpdateManagedAccount(string DisplayName, string Revision);
public sealed record ChangeManagedAccountStatus(string Status, string Revision);
