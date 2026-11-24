using GovCloud.Modules.Identity.Contracts;

namespace GovCloud.Modules.Identity.Application;

public sealed class LocalAccountLookup
{
    private LocalAccountLookup(LocalAccountLookupStatus status, AuthenticatedAccount? account)
    {
        Status = status;
        Account = account;
    }

    public LocalAccountLookupStatus Status { get; }

    public AuthenticatedAccount? Account { get; }

    public static LocalAccountLookup Missing() => new(LocalAccountLookupStatus.Missing, null);

    public static LocalAccountLookup Disabled() => new(LocalAccountLookupStatus.Disabled, null);

    public static LocalAccountLookup Unavailable() => new(LocalAccountLookupStatus.Unavailable, null);

    public static LocalAccountLookup Active(AuthenticatedAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new LocalAccountLookup(LocalAccountLookupStatus.Active, account);
    }
}
