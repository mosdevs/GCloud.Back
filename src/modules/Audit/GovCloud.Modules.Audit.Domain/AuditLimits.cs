namespace GovCloud.Modules.Audit.Domain;

public static class AuditLimits
{
    public const int MinYear = 2020;

    public const int MaxYear = 2099;

    public const int MaxFields = 32;

    public const int MaxChangeValueLength = 4000;

    public const int MaxIpLength = 64;

    public const int HashLength = 32;
}
