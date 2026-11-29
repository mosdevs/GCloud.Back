namespace GovCloud.Modules.Audit.Infrastructure.Siem;

internal sealed class SiemExportOptions
{
    public const string SectionName = "Integrations";

    public bool Siem { get; set; }

    public SiemFileOptions SiemFile { get; set; } = new();
}

internal sealed class SiemFileOptions
{
    public string? Directory { get; set; }
}
