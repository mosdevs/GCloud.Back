using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GovCloud.Architecture.Tests;

/// <summary>
/// P016 / SEC-11: committed appsettings and project files must not contain credential-like patterns.
/// </summary>
public sealed class CommittedConfigurationSecretsTests
{
    private static readonly Regex[] CredentialPatterns =
    [
        new(@"Password\s*=\s*[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"Pwd\s*=\s*[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"AccountKey\s*=\s*[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"ClientSecret\s*[:=]\s*""[^""]+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"""ApiKey""\s*:\s*""[^""]{8,}""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"-----BEGIN (?:RSA |OPENSSH )?PRIVATE KEY-----", RegexOptions.CultureInvariant | RegexOptions.Compiled),
        new(@"(?:postgres|postgresql|mysql|sqlserver|mongodb)(?:\+srv)?://[^:]+:[^@\s""']+@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
    ];

    [Fact]
    public void Runnable_projects_define_UserSecretsId()
    {
        var catalog = ProductionProjectCatalog.Load();
        var runnable = catalog.Projects.Where(project =>
            project.Role is ProjectRole.Host or ProjectRole.Worker).ToArray();

        Assert.Equal(2, runnable.Length);

        foreach (var project in runnable)
        {
            var document = XDocument.Load(project.ProjectPath);
            var userSecretsId = document
                .Descendants()
                .FirstOrDefault(element => element.Name.LocalName == "UserSecretsId")
                ?.Value;

            Assert.False(
                string.IsNullOrWhiteSpace(userSecretsId),
                $"Project '{project.Name}' must define <UserSecretsId> for local secret storage.");
        }
    }

    [Fact]
    public void Committed_appsettings_and_csproj_files_contain_no_credential_patterns()
    {
        var catalog = ProductionProjectCatalog.Load();
        var violations = new List<string>();

        foreach (var appsettingsPath in Directory.EnumerateFiles(catalog.RepositoryRoot, "appsettings*.json", SearchOption.AllDirectories))
        {
            if (IsBuildOutput(appsettingsPath))
            {
                continue;
            }

            ScanFile(appsettingsPath, violations);
        }

        var sourceRoot = Path.Combine(catalog.RepositoryRoot, "src");
        foreach (var csprojPath in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            if (IsBuildOutput(csprojPath))
            {
                continue;
            }

            ScanFile(csprojPath, violations);
        }

        Assert.True(
            violations.Count == 0,
            "Committed configuration must not contain secrets. Violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static void ScanFile(string path, List<string> violations)
    {
        var text = File.ReadAllText(path);
        foreach (var pattern in CredentialPatterns)
        {
            foreach (Match match in pattern.Matches(text))
            {
                violations.Add($"{path}: matched `{pattern}` → `{match.Value}`");
            }
        }
    }

    private static bool IsBuildOutput(string path)
    {
        var segments = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return segments.Any(segment =>
            segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("obj", StringComparison.OrdinalIgnoreCase));
    }
}
