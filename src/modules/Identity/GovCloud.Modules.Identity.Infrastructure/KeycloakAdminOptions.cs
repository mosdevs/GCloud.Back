namespace GovCloud.Modules.Identity.Infrastructure;

internal sealed class KeycloakAdminOptions
{
    public const string SectionName = "Identity:KeycloakAdmin";

    public string BaseUrl { get; set; } = string.Empty;

    public string Realm { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public bool Enabled { get; set; }
}
