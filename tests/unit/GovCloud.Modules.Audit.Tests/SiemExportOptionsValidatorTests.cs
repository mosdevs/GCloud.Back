using GovCloud.Modules.Audit.Infrastructure.Siem;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Audit.Tests;

public sealed class SiemExportOptionsValidatorTests
{
    [Fact]
    public void Disabled_siem_does_not_require_a_directory()
    {
        var result = SiemExportOptionsValidator.Check(new SiemExportOptions());

        Assert.Equal(ValidateOptionsResult.Success, result);
    }

    [Fact]
    public void Enabled_siem_requires_an_absolute_directory()
    {
        var missing = SiemExportOptionsValidator.Check(new SiemExportOptions { Siem = true });
        var relative = SiemExportOptionsValidator.Check(new SiemExportOptions
        {
            Siem = true,
            SiemFile = new SiemFileOptions { Directory = "siem" },
        });
        var parent = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "siem";
        var traversal = SiemExportOptionsValidator.Check(new SiemExportOptions
        {
            Siem = true,
            SiemFile = new SiemFileOptions { Directory = parent },
        });
        var absolute = SiemExportOptionsValidator.Check(new SiemExportOptions
        {
            Siem = true,
            SiemFile = new SiemFileOptions { Directory = Path.GetTempPath() },
        });

        Assert.True(missing.Failed);
        Assert.True(relative.Failed);
        Assert.True(traversal.Failed);
        Assert.Equal(ValidateOptionsResult.Success, absolute);
    }
}
