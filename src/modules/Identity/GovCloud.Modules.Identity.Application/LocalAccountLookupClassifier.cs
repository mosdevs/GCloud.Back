using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application;

public static class LocalAccountLookupClassifier
{
    public static LocalAccountLookup Classify(UserAccount? account)
    {
        if (account is null)
        {
            return LocalAccountLookup.Missing();
        }

        if (account.IsDeleted || account.Status != AccountStatus.Active)
        {
            return LocalAccountLookup.Disabled();
        }

        if (!Enum.IsDefined(account.Kind))
        {
            return LocalAccountLookup.Disabled();
        }

        return LocalAccountLookup.Active(UserAccountMapper.ToAuthenticatedAccount(account));
    }
}
