using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using NetArchTest.Rules;

namespace GovCloud.Architecture.Tests;

internal static class ModuleBoundaryRules
{
    public const string DomainNamespacePattern = @"(^|\.)Domain($|\.)";

    private static readonly string[] FrameworkDependencyNamespaces =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
    ];

    public static bool IsAspNetCoreOrEntityFrameworkPackage(string packageId) =>
        packageId.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase)
        || packageId.Contains("EntityFrameworkCore", StringComparison.OrdinalIgnoreCase);

    public static bool IsAspNetCoreFramework(string frameworkName) =>
        frameworkName.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase);

    public static bool UsesAspNetCoreSdk(string sdk) =>
        sdk.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase);

    public static bool IsForbiddenSharedKernelReference(ProductionProject source, ProductionProject target) =>
        source.Role == ProjectRole.SharedKernel && target.ModuleName is not null;

    public static bool IsForbiddenInfrastructureReference(ProductionProject source, ProductionProject target)
    {
        if (source.Role != ProjectRole.Infrastructure || target.Role != ProjectRole.Infrastructure)
        {
            return false;
        }

        if (string.Equals(source.ProjectPath, target.ProjectPath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return source.ModuleName is null
            || target.ModuleName is null
            || !string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsForbiddenCrossModuleReference(ProductionProject source, ProductionProject target)
    {
        if (source.ModuleName is null || target.ModuleName is null)
        {
            return false;
        }

        if (string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return target.Role != ProjectRole.Contracts;
    }

    public static bool IsForbiddenDomainProjectReference(ProductionProject source, ProductionProject target)
    {
        if (source.Role != ProjectRole.Domain)
        {
            return false;
        }

        if (UsesAspNetCoreSdk(target.Sdk))
        {
            return true;
        }

        if (target.ModuleName is null)
        {
            return false;
        }

        if (source.ModuleName is not null
            && string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return target.Role != ProjectRole.Contracts;
    }

    public static IReadOnlyList<string> SharedKernelViolations(ProductionProjectCatalog catalog)
    {
        var kernel = catalog.Projects.SingleOrDefault(project => project.Role == ProjectRole.SharedKernel);
        if (kernel is null)
        {
            return ["GovCloud.SharedKernel was not found under src."];
        }

        var violations = new List<string>();
        foreach (var reference in kernel.ProjectReferences)
        {
            if (!TryResolve(catalog, reference, out var target))
            {
                violations.Add($"SharedKernel has an unresolved project reference '{reference.Include}'.");
                continue;
            }

            if (IsForbiddenSharedKernelReference(kernel, target))
            {
                violations.Add($"SharedKernel references module project '{target.Name}'.");
            }
        }

        if (!BuiltAssemblyLoader.TryLoad(kernel, out var assembly))
        {
            violations.Add("SharedKernel assembly could not be loaded, so its compiled references were not checked.");
            return violations;
        }

        var moduleAssemblies = ModuleAssemblyNames(catalog);
        AppendAssemblyReferenceViolations(
            violations,
            assembly,
            moduleAssemblies,
            banFrameworkAssemblies: false,
            describe: name => $"SharedKernel references module assembly '{name}'.");

        var moduleNamespaces = DependencyNamespaces(kernel, catalog.Projects.Where(project => project.ModuleName is not null));
        AppendTypeDependencyViolations(
            violations,
            assembly,
            moduleNamespaces,
            describe: typeName => $"SharedKernel type '{typeName}' depends on a module.");

        return violations;
    }

    public static IReadOnlyList<string> HostViolations(ProductionProjectCatalog catalog)
    {
        var host = catalog.Projects.SingleOrDefault(project => project.Role == ProjectRole.Host);
        if (host is null)
        {
            return ["GovCloud.Host was not found under src."];
        }

        if (!BuiltAssemblyLoader.TryLoad(host, out var assembly))
        {
            return ["Host assembly could not be loaded, so its compiled types were not checked."];
        }

        var violations = new List<string>();
        foreach (var typeName in TypeNamesInNamespace(assembly, DomainNamespacePattern))
        {
            violations.Add($"Host defines '{typeName}' in a business domain namespace. The host only composes modules.");
        }

        foreach (var moduleNamespace in catalog.Projects
            .Where(project => project.ModuleName is not null)
            .Select(project => project.RootNamespace)
            .Where(IsSafeDependencyNamespace)
            .Distinct(StringComparer.Ordinal))
        {
            var pattern = "^" + Regex.Escape(moduleNamespace) + @"($|\.)";
            foreach (var typeName in TypeNamesInNamespace(assembly, pattern))
            {
                violations.Add($"Host defines '{typeName}', which belongs to module namespace '{moduleNamespace}'.");
            }
        }

        return violations;
    }

    public static IReadOnlyList<string> DomainViolations(ProductionProjectCatalog catalog)
    {
        var violations = new List<string>();
        foreach (var project in catalog.Projects.Where(project => project.Role == ProjectRole.Domain))
        {
            if (UsesAspNetCoreSdk(project.Sdk))
            {
                violations.Add($"Domain project '{project.Name}' uses SDK '{project.Sdk}'.");
            }

            foreach (var packageId in project.PackageReferences.Where(IsAspNetCoreOrEntityFrameworkPackage))
            {
                violations.Add($"Domain project '{project.Name}' references package '{packageId}'.");
            }

            foreach (var framework in project.FrameworkReferences.Where(IsAspNetCoreFramework))
            {
                violations.Add($"Domain project '{project.Name}' references framework '{framework}'.");
            }

            foreach (var reference in project.ProjectReferences)
            {
                if (!TryResolve(catalog, reference, out var target))
                {
                    violations.Add($"Domain project '{project.Name}' has an unresolved project reference '{reference.Include}'.");
                    continue;
                }

                if (IsForbiddenDomainProjectReference(project, target))
                {
                    violations.Add($"Domain project '{project.Name}' references '{target.Name}'.");
                }
            }

            var forbiddenProjects = catalog.Projects
                .Where(target => IsForbiddenDomainProjectReference(project, target))
                .ToArray();
            AppendCompiledBoundary(
                violations,
                project,
                forbiddenProjects,
                banFrameworkAssemblies: true,
                assemblyMessage: name => $"Domain assembly '{project.Name}' references assembly '{name}'.",
                typeMessage: typeName => $"Domain type '{typeName}' has a forbidden dependency.",
                extraNamespaces: FrameworkDependencyNamespaces);
        }

        return violations;
    }

    public static IReadOnlyList<string> InfrastructureViolations(ProductionProjectCatalog catalog)
    {
        var violations = new List<string>();
        foreach (var project in catalog.Projects.Where(candidate => candidate.Role == ProjectRole.Infrastructure))
        {
            foreach (var reference in project.ProjectReferences)
            {
                if (!TryResolve(catalog, reference, out var target))
                {
                    violations.Add($"Infrastructure project '{project.Name}' has an unresolved project reference '{reference.Include}'.");
                    continue;
                }

                if (IsForbiddenInfrastructureReference(project, target))
                {
                    violations.Add($"Infrastructure project '{project.Name}' references infrastructure project '{target.Name}'.");
                }
            }

            var forbiddenProjects = catalog.Projects
                .Where(target => IsForbiddenInfrastructureReference(project, target))
                .ToArray();
            AppendCompiledBoundary(
                violations,
                project,
                forbiddenProjects,
                banFrameworkAssemblies: false,
                assemblyMessage: name => $"Infrastructure assembly '{project.Name}' references assembly '{name}'.",
                typeMessage: typeName => $"Infrastructure type '{typeName}' depends on another module's infrastructure.");
        }

        return violations;
    }

    public static IReadOnlyList<string> CrossModuleViolations(ProductionProjectCatalog catalog)
    {
        var violations = new List<string>();
        foreach (var project in catalog.Projects.Where(candidate => candidate.ModuleName is not null))
        {
            foreach (var reference in project.ProjectReferences)
            {
                if (!TryResolve(catalog, reference, out var target))
                {
                    violations.Add($"Module project '{project.Name}' has an unresolved project reference '{reference.Include}'.");
                    continue;
                }

                if (IsForbiddenCrossModuleReference(project, target))
                {
                    violations.Add(
                        $"Module project '{project.Name}' references '{target.Name}'. Cross-module references must target that module's Contracts project.");
                }
            }

            var forbiddenProjects = catalog.Projects
                .Where(target => IsForbiddenCrossModuleReference(project, target))
                .ToArray();
            AppendCompiledBoundary(
                violations,
                project,
                forbiddenProjects,
                banFrameworkAssemblies: false,
                assemblyMessage: name => $"Module assembly '{project.Name}' references assembly '{name}'.",
                typeMessage: typeName => $"Type '{typeName}' in '{project.Name}' depends on another module outside Contracts.");
        }

        return violations;
    }

    public static IReadOnlyList<string> TypeNamesInNamespace(Assembly assembly, string namespacePattern)
    {
        var names = new List<string>();
        foreach (var type in Types.InAssembly(assembly).That().ResideInNamespaceMatching(namespacePattern).GetTypes())
        {
            if (!string.IsNullOrWhiteSpace(type.FullName))
            {
                names.Add(type.FullName);
            }
        }

        return names;
    }

    public static IReadOnlyList<string> TypeNamesDependingOn(Assembly assembly, params string[] namespaces)
    {
        if (namespaces.Length == 0)
        {
            return [];
        }

        return Types.InAssembly(assembly)
            .That()
            .HaveDependencyOnAny(namespaces)
            .GetTypes()
            .Select(type => DescribeType(type))
            .ToArray();
    }

    private static void AppendCompiledBoundary(
        List<string> violations,
        ProductionProject project,
        IReadOnlyList<ProductionProject> forbiddenProjects,
        bool banFrameworkAssemblies,
        Func<string, string> assemblyMessage,
        Func<string, string> typeMessage,
        IReadOnlyList<string>? extraNamespaces = null)
    {
        if (!BuiltAssemblyLoader.TryLoad(project, out var assembly))
        {
            return;
        }

        AppendAssemblyReferenceViolations(
            violations,
            assembly,
            forbiddenProjects.Select(target => target.AssemblyName).ToHashSet(StringComparer.OrdinalIgnoreCase),
            banFrameworkAssemblies,
            assemblyMessage);

        AppendTypeDependencyViolations(
            violations,
            assembly,
            DependencyNamespaces(project, forbiddenProjects, extraNamespaces),
            typeMessage);
    }

    private static void AppendTypeDependencyViolations(
        List<string> violations,
        Assembly assembly,
        IReadOnlyList<string> namespaces,
        Func<string, string> describe)
    {
        foreach (var typeName in TypeNamesDependingOn(assembly, namespaces.ToArray()))
        {
            violations.Add(describe(typeName));
        }
    }

    private static void AppendAssemblyReferenceViolations(
        List<string> violations,
        Assembly assembly,
        IReadOnlySet<string> forbiddenAssemblyNames,
        bool banFrameworkAssemblies,
        Func<string, string> describe)
    {
        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            var name = reference.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (forbiddenAssemblyNames.Contains(name)
                || (banFrameworkAssemblies && IsAspNetCoreOrEntityFrameworkPackage(name)))
            {
                violations.Add(describe(name));
            }
        }
    }

    private static IReadOnlyList<string> DependencyNamespaces(
        ProductionProject source,
        IEnumerable<ProductionProject> forbiddenTargets,
        IReadOnlyList<string>? extra = null)
    {
        var namespaces = new List<string>();
        foreach (var target in forbiddenTargets)
        {
            if (string.Equals(target.RootNamespace, source.RootNamespace, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsSafeDependencyNamespace(target.RootNamespace))
            {
                namespaces.Add(target.RootNamespace);
            }
        }

        if (extra is not null)
        {
            namespaces.AddRange(extra);
        }

        return namespaces.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static HashSet<string> ModuleAssemblyNames(ProductionProjectCatalog catalog) =>
        catalog.Projects
            .Where(project => project.ModuleName is not null)
            .Select(project => project.AssemblyName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsSafeDependencyNamespace(string rootNamespace) =>
        rootNamespace.Contains('.', StringComparison.Ordinal)
        && !rootNamespace.StartsWith("System", StringComparison.Ordinal)
        && !rootNamespace.StartsWith("Microsoft", StringComparison.Ordinal);

    private static bool TryResolve(
        ProductionProjectCatalog catalog,
        ProjectReferenceLink reference,
        [NotNullWhen(true)] out ProductionProject? target)
    {
        if (reference.ResolvedPath is not null && catalog.TryGet(reference.ResolvedPath, out target))
        {
            return true;
        }

        target = null;
        return false;
    }

    private static string DescribeType(IType type)
    {
        var name = string.IsNullOrWhiteSpace(type.FullName) ? type.Name : type.FullName;
        return string.IsNullOrWhiteSpace(type.Explanation) ? name : $"{name} ({type.Explanation})";
    }
}

internal static class BuiltAssemblyLoader
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Assembly> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<ProjectAssemblyLoadContext> Contexts = [];

    public static bool TryLoad(ProductionProject project, [NotNullWhen(true)] out Assembly? assembly)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(project.AssemblyName, out var cached))
            {
                assembly = cached;
                return true;
            }

            var loaded = TryLoadCore(project);
            if (loaded is null)
            {
                assembly = null;
                return false;
            }

            Cache[project.AssemblyName] = loaded;
            assembly = loaded;
            return true;
        }
    }

    private static Assembly? TryLoadCore(ProductionProject project)
    {
        var alreadyLoaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.GetName().Name, project.AssemblyName, StringComparison.OrdinalIgnoreCase));
        if (alreadyLoaded is not null)
        {
            return alreadyLoaded;
        }

        var copiedToTestOutput = Path.Combine(AppContext.BaseDirectory, project.AssemblyName + ".dll");
        if (File.Exists(copiedToTestOutput))
        {
            return Assembly.Load(new AssemblyName(project.AssemblyName));
        }

        var outputPath = FindOutputPath(project);
        if (outputPath is null)
        {
            return null;
        }

        var context = new ProjectAssemblyLoadContext(outputPath);
        Contexts.Add(context);
        return context.LoadFromAssemblyPath(outputPath);
    }

    private static string? FindOutputPath(ProductionProject project)
    {
        var configuration = AppContext.BaseDirectory.Contains(
            $"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";
        var bin = Path.Combine(Path.GetDirectoryName(project.ProjectPath)!, "bin", configuration);
        if (!Directory.Exists(bin))
        {
            return null;
        }

        var preferred = Path.Combine(bin, "net10.0", project.AssemblyName + ".dll");
        if (File.Exists(preferred))
        {
            return preferred;
        }

        return Directory.EnumerateFiles(bin, project.AssemblyName + ".dll", SearchOption.AllDirectories).FirstOrDefault();
    }

    private sealed class ProjectAssemblyLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public ProjectAssemblyLoadContext(string assemblyPath)
            : base(isCollectible: false)
        {
            _resolver = new AssemblyDependencyResolver(assemblyPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }
    }
}
