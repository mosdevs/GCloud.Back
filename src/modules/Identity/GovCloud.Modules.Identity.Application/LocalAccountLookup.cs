using GovCloud.Modules.Identity.Contracts;

namespace GovCloud.Modules.Identity.Application;

public sealed class LocalAccountLookup
{
    private LocalAccountLookup(LocalAccountLookupStatus status, AuthenticatedAccount? account, Guid? userAccountId)
    {
        Status = status;
        Account = account;
        UserAccountId = userAccountId;
    }

    public LocalAccountLookupStatus Status { get; }

    public AuthenticatedAccount? Account { get; }

    /// <summary>
    /// Local account id when the subject mapped to a row that is not active (disabled/deleted).
    /// Null for missing subjects and for the parameterless <see cref="Disabled()"/> test helper.
    /// </summary>
    public Guid? UserAccountId { get; }

    public static LocalAccountLookup Missing() => new(LocalAccountLookupStatus.Missing, null, null);

    public static LocalAccountLookup Disabled() => new(LocalAccountLookupStatus.Disabled, null, null);

    public static LocalAccountLookup Disabled(Guid userAccountId)
    {
        if (userAccountId == Guid.Empty)
        {
            throw new ArgumentException("User account id is required.", nameof(userAccountId));
        }

        return new LocalAccountLookup(LocalAccountLookupStatus.Disabled, null, userAccountId);
    }

    public static LocalAccountLookup Unavailable() => new(LocalAccountLookupStatus.Unavailable, null, null);

    public static LocalAccountLookup Active(AuthenticatedAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new LocalAccountLookup(LocalAccountLookupStatus.Active, account, account.UserAccountId);
    }
}
