using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace GovCloud.Architecture.Tests;

internal enum ProjectRole
{
    Host,
    Worker,
    SharedKernel,
    Domain,
    Application,
    Infrastructure,
    Contracts,
    Other,
}

internal sealed record ProjectReferenceLink(string Include, string? ResolvedPath);

internal sealed record ProductionProject(
    string Name,
    string AssemblyName,
    string RootNamespace,
    string ProjectPath,
    string? ModuleName,
    ProjectRole Role,
    string Sdk,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> FrameworkReferences,
    IReadOnlyList<ProjectReferenceLink> ProjectReferences);

internal static class ProjectClassifier
{
    public static ProjectRole Classify(string projectName, string? moduleName)
    {
        if (moduleName is null)
        {
            if (projectName.Equals("GovCloud.SharedKernel", StringComparison.OrdinalIgnoreCase))
            {
                return ProjectRole.SharedKernel;
            }

            if (projectName.Equals("GovCloud.Host", StringComparison.OrdinalIgnoreCase))
            {
                return ProjectRole.Host;
            }

            if (projectName.Equals("GovCloud.Ingestion.Worker", StringComparison.OrdinalIgnoreCase))
            {
                return ProjectRole.Worker;
            }
        }

        if (projectName.EndsWith(".Infrastructure", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectRole.Infrastructure;
        }

        if (projectName.EndsWith(".Application", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectRole.Application;
        }

        if (projectName.EndsWith(".Contracts", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectRole.Contracts;
        }

        if (projectName.EndsWith(".Domain", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectRole.Domain;
        }

        return ProjectRole.Other;
    }

    public static string? ModuleName(string repositoryRoot, string projectPath)
    {
        var modulesRoot = Path.GetFullPath(Path.Combine(repositoryRoot, "src", "modules"));
        var fullPath = Path.GetFullPath(projectPath);
        var relative = Path.GetRelativePath(modulesRoot, fullPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return null;
        }

        var separator = relative.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        if (separator <= 0)
        {
            return null;
        }

        return relative[..separator];
    }
}

internal sealed class ProductionProjectCatalog
{
    private readonly Dictionary<string, ProductionProject> _byPath;

    private ProductionProjectCatalog(string repositoryRoot, IReadOnlyList<ProductionProject> projects)
    {
        RepositoryRoot = repositoryRoot;
        Projects = projects;
        _byPath = projects.ToDictionary(project => Normalize(project.ProjectPath), StringComparer.OrdinalIgnoreCase);
    }

    public string RepositoryRoot { get; }

    public IReadOnlyList<ProductionProject> Projects { get; }

    public static ProductionProjectCatalog Load()
    {
        var repositoryRoot = FindRepositoryRoot();
        var sourceRoot = Path.Combine(repositoryRoot, "src");
        var projects = Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .Select(path => ReadProject(repositoryRoot, path))
            .OrderBy(project => project.ProjectPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ProductionProjectCatalog(repositoryRoot, projects);
    }

    public bool TryGet(string path, [NotNullWhen(true)] out ProductionProject? project) =>
        _byPath.TryGetValue(Normalize(path), out project);

    private static ProductionProject ReadProject(string repositoryRoot, string projectPath)
    {
        var document = XDocument.Load(projectPath);
        var root = document.Root ?? throw new InvalidOperationException($"Project '{projectPath}' has no root element.");
        var name = Path.GetFileNameWithoutExtension(projectPath);
        var moduleName = ProjectClassifier.ModuleName(repositoryRoot, projectPath);
        var packages = new List<string>();
        var frameworks = new List<string>();
        packages.AddRange(ReadIncludes(root, "PackageReference"));
        frameworks.AddRange(ReadIncludes(root, "FrameworkReference"));
        AddInheritedPackages(repositoryRoot, projectPath, packages, frameworks);

        var projectReferences = ReadIncludes(root, "ProjectReference")
            .Select(include => new ProjectReferenceLink(include, ResolveProjectReference(projectPath, include)))
            .ToArray();

        return new ProductionProject(
            name,
            ReadProperty(root, "AssemblyName") ?? name,
            ReadProperty(root, "RootNamespace") ?? name,
            Path.GetFullPath(projectPath),
            moduleName,
            ProjectClassifier.Classify(name, moduleName),
            ReadSdk(root),
            packages.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            frameworks.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            projectReferences);
    }

    private static void AddInheritedPackages(
        string repositoryRoot,
        string projectPath,
        List<string> packages,
        List<string> frameworks)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(projectPath)!);
        var root = new DirectoryInfo(repositoryRoot);
        while (directory is not null)
        {
            ReadUnconditionalIncludes(Path.Combine(directory.FullName, "Directory.Build.props"), packages, frameworks);
            ReadUnconditionalIncludes(Path.Combine(directory.FullName, "Directory.Build.targets"), packages, frameworks);
            if (string.Equals(directory.FullName, root.FullName, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            directory = directory.Parent;
        }
    }

    private static void ReadUnconditionalIncludes(string propsPath, List<string> packages, List<string> frameworks)
    {
        if (!File.Exists(propsPath))
        {
            return;
        }

        var root = XDocument.Load(propsPath).Root;
        if (root is null)
        {
            return;
        }

        foreach (var group in root.Elements().Where(element => element.Name.LocalName == "ItemGroup" && element.Attribute("Condition") is null))
        {
            packages.AddRange(ReadIncludes(group, "PackageReference", skipConditionedItems: true));
            frameworks.AddRange(ReadIncludes(group, "FrameworkReference", skipConditionedItems: true));
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GovCloud.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate GovCloud.slnx from the test output directory.");
    }

    private static bool IsBuildOutput(string path)
    {
        var segments = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return segments.Any(segment =>
            segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || segment.Equals("obj", StringComparison.OrdinalIgnoreCase));
    }

    private static string ReadSdk(XElement root)
    {
        var attribute = root.Attributes().FirstOrDefault(candidate => candidate.Name.LocalName == "Sdk")?.Value;
        if (!string.IsNullOrWhiteSpace(attribute))
        {
            return attribute;
        }

        return string.Join(
            ';',
            root.Elements().Where(element => element.Name.LocalName == "Sdk")
                .Select(element => element.Attributes().FirstOrDefault(candidate => candidate.Name.LocalName == "Name")?.Value)
                .Where(name => !string.IsNullOrWhiteSpace(name)));
    }

    private static string? ReadProperty(XElement root, string propertyName)
    {
        return root.Descendants()
            .Where(element => element.Name.LocalName == propertyName)
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    private static IReadOnlyList<string> ReadIncludes(XElement root, string elementName, bool skipConditionedItems = false)
    {
        return root.Descendants()
            .Where(element => element.Name.LocalName == elementName)
            .Where(element => !skipConditionedItems || element.Attribute("Condition") is null)
            .Select(element => element.Attributes().FirstOrDefault(candidate => candidate.Name.LocalName == "Include")?.Value?.Trim())
            .Where(include => !string.IsNullOrWhiteSpace(include))
            .Select(include => include!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? ResolveProjectReference(string projectPath, string include)
    {
        var directory = Path.GetDirectoryName(projectPath)!;
        var expanded = include
            .Replace("$(MSBuildThisFileDirectory)", directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            .Replace("$(MSBuildProjectDirectory)\\", directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            .Replace("$(MSBuildProjectDirectory)/", directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            .Replace("$(MSBuildProjectDirectory)", directory, StringComparison.OrdinalIgnoreCase);

        if (expanded.Contains("$(", StringComparison.Ordinal))
        {
            return null;
        }

        var fullPath = Path.GetFullPath(Path.Combine(directory, expanded));
        return File.Exists(fullPath) ? fullPath : null;
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
