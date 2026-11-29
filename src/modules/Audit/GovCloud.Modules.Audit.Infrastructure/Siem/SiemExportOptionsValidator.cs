using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

internal sealed class SiemExportOptionsValidator : IValidateOptions<SiemExportOptions>
{
    public ValidateOptionsResult Validate(string? name, SiemExportOptions options) => Check(options);

    internal static ValidateOptionsResult Check(SiemExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Siem)
        {
            return ValidateOptionsResult.Success;
        }

        return IsAbsoluteDirectory(options.SiemFile?.Directory)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                "Integrations:SiemFile:Directory must be an absolute path without '..' when Integrations:Siem is true.");
    }

    private static bool IsAbsoluteDirectory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 512 || !Path.IsPathRooted(trimmed))
        {
            return false;
        }

        if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return false;
        }

        var segments = trimmed.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.None);
        foreach (var segment in segments)
        {
            if (segment == "..")
            {
                return false;
            }
        }

        return true;
    }
}
