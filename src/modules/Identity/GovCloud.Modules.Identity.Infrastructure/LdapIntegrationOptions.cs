namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class LdapIntegrationOptions
{
    public const string SectionName = "Integrations";

    /// <summary>
    /// When false (default), <see cref="DirectorySync.NoOpDirectorySync"/> is registered (USR-05 deferred).
    /// </summary>
    public bool Ldap { get; set; }
}
