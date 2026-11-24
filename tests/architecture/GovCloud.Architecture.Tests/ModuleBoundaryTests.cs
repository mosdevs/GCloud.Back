using GovCloud.Architecture.Tests.Domain;

namespace GovCloud.Architecture.Tests;

/// <summary>
/// Plan section 3 module boundaries.
/// A layer that has no projects yet contributes no violations. Soft-delete and bi-temporal columns are stage 4.
/// </summary>
public class ModuleBoundaryTests
{
    [Fact]
    public void Solution_catalog_reads_the_stage_one_projects()
    {
        var catalog = ProductionProjectCatalog.Load();

        var host = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.Host);
        var worker = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.Worker);
        var kernel = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.SharedKernel);

        Assert.Null(host.ModuleName);
        Assert.Null(worker.ModuleName);
        Assert.Null(kernel.ModuleName);
        Assert.Equal("Microsoft.NET.Sdk.Web", host.Sdk);
        Assert.Equal("Microsoft.NET.Sdk.Worker", worker.Sdk);
        Assert.Equal("Microsoft.NET.Sdk", kernel.Sdk);
    }

    [Fact]
    public void SharedKernel_does_not_reference_any_module()
    {
        var catalog = ProductionProjectCatalog.Load();
        NoViolations(ModuleBoundaryRules.SharedKernelViolations(catalog));
    }

    [Fact]
    public void Host_does_not_contain_business_domain_types()
    {
        var catalog = ProductionProjectCatalog.Load();
        NoViolations(ModuleBoundaryRules.HostViolations(catalog));
    }

    [Fact]
    public void Domain_projects_do_not_reference_aspnet_efcore_or_other_module_internals()
    {
        var catalog = ProductionProjectCatalog.Load();
        NoViolations(ModuleBoundaryRules.DomainViolations(catalog));
    }

    [Fact]
    public void Infrastructure_projects_do_not_reference_other_infrastructure()
    {
        var catalog = ProductionProjectCatalog.Load();
        NoViolations(ModuleBoundaryRules.InfrastructureViolations(catalog));
    }

    [Fact]
    public void Cross_module_references_target_only_contracts()
    {
        var catalog = ProductionProjectCatalog.Load();
        NoViolations(ModuleBoundaryRules.CrossModuleViolations(catalog));
    }

    [Fact]
    public void Domain_namespace_pattern_matches_the_probe_and_not_the_host()
    {
        var probeHits = ModuleBoundaryRules.TypeNamesInNamespace(
            typeof(BoundaryProbe).Assembly,
            ModuleBoundaryRules.DomainNamespacePattern);

        Assert.Contains(probeHits, name => name.Contains(nameof(BoundaryProbe), StringComparison.Ordinal));
        Assert.DoesNotContain(probeHits, name => name.Contains(nameof(ModuleBoundaryTests), StringComparison.Ordinal));

        var catalog = ProductionProjectCatalog.Load();
        var host = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.Host);
        Assert.True(BuiltAssemblyLoader.TryLoad(host, out var hostAssembly));
        Assert.NotNull(hostAssembly);
        Assert.Empty(ModuleBoundaryRules.TypeNamesInNamespace(hostAssembly, ModuleBoundaryRules.DomainNamespacePattern));
    }

    [Fact]
    public void Dependency_query_is_empty_when_the_assembly_does_not_use_that_namespace()
    {
        var catalog = ProductionProjectCatalog.Load();
        var kernel = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.SharedKernel);
        Assert.True(BuiltAssemblyLoader.TryLoad(kernel, out var assembly));
        Assert.NotNull(assembly);

        var matches = ModuleBoundaryRules.TypeNamesDependingOn(assembly, "GovCloud.Architecture.Tests.AbsentModule");

        Assert.Empty(matches);
    }

    [Fact]
    public void Contracts_business_module_is_distinct_from_the_integration_contracts_project()
    {
        var role = ProjectClassifier.Classify("GovCloud.Modules.Contracts.Domain", "Contracts");

        Assert.Equal(ProjectRole.Domain, role);
        Assert.Equal(
            ProjectRole.Contracts,
            ProjectClassifier.Classify("GovCloud.Modules.Contracts.Contracts", "Contracts"));
    }

    [Fact]
    public void Domain_may_reference_shared_kernel_same_module_projects_and_other_contracts_only()
    {
        var domain = Sample("GovCloud.Modules.Identity.Domain", ProjectRole.Domain, "Identity");
        var sameInfrastructure = Sample("GovCloud.Modules.Identity.Infrastructure", ProjectRole.Infrastructure, "Identity");
        var otherContracts = Sample("GovCloud.Modules.Access.Contracts", ProjectRole.Contracts, "Access");
        var otherDomain = Sample("GovCloud.Modules.Access.Domain", ProjectRole.Domain, "Access");
        var kernel = Sample("GovCloud.SharedKernel", ProjectRole.SharedKernel, moduleName: null);
        var host = Sample("GovCloud.Host", ProjectRole.Host, moduleName: null, sdk: "Microsoft.NET.Sdk.Web");

        Assert.False(ModuleBoundaryRules.IsForbiddenDomainProjectReference(domain, kernel));
        Assert.False(ModuleBoundaryRules.IsForbiddenDomainProjectReference(domain, sameInfrastructure));
        Assert.False(ModuleBoundaryRules.IsForbiddenDomainProjectReference(domain, otherContracts));
        Assert.True(ModuleBoundaryRules.IsForbiddenDomainProjectReference(domain, otherDomain));
        Assert.True(ModuleBoundaryRules.IsForbiddenDomainProjectReference(domain, host));
    }

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Npgsql.EntityFrameworkCore.PostgreSQL")]
    [InlineData("Microsoft.AspNetCore.Mvc")]
    public void Domain_packages_reject_aspnet_and_efcore(string packageId)
    {
        Assert.True(ModuleBoundaryRules.IsAspNetCoreOrEntityFrameworkPackage(packageId));
    }

    [Fact]
    public void Domain_packages_allow_packages_outside_aspnet_and_efcore()
    {
        Assert.False(ModuleBoundaryRules.IsAspNetCoreOrEntityFrameworkPackage("Microsoft.Extensions.Logging.Abstractions"));
        Assert.False(ModuleBoundaryRules.IsAspNetCoreFramework("Microsoft.NETCore.App"));
        Assert.False(ModuleBoundaryRules.UsesAspNetCoreSdk("Microsoft.NET.Sdk"));
        Assert.False(ModuleBoundaryRules.UsesAspNetCoreSdk("Microsoft.NET.Sdk.Worker"));
        Assert.True(ModuleBoundaryRules.IsAspNetCoreFramework("Microsoft.AspNetCore.App"));
        Assert.True(ModuleBoundaryRules.UsesAspNetCoreSdk("Microsoft.NET.Sdk.Web"));
    }

    [Fact]
    public void Infrastructure_may_not_reference_another_modules_infrastructure()
    {
        var identity = Sample("GovCloud.Modules.Identity.Infrastructure", ProjectRole.Infrastructure, "Identity");
        var access = Sample("GovCloud.Modules.Access.Infrastructure", ProjectRole.Infrastructure, "Access");
        var sameModuleSibling = Sample("GovCloud.Modules.Identity.Infrastructure.Extra", ProjectRole.Infrastructure, "Identity");

        Assert.True(ModuleBoundaryRules.IsForbiddenInfrastructureReference(identity, access));
        Assert.False(ModuleBoundaryRules.IsForbiddenInfrastructureReference(identity, sameModuleSibling));
        Assert.False(ModuleBoundaryRules.IsForbiddenInfrastructureReference(identity, identity));
    }

    [Fact]
    public void Other_modules_are_visible_only_through_contracts()
    {
        var application = Sample("GovCloud.Modules.Identity.Application", ProjectRole.Application, "Identity");
        var contracts = Sample("GovCloud.Modules.Access.Contracts", ProjectRole.Contracts, "Access");
        var applicationOther = Sample("GovCloud.Modules.Access.Application", ProjectRole.Application, "Access");
        var ownDomain = Sample("GovCloud.Modules.Identity.Domain", ProjectRole.Domain, "Identity");
        var kernel = Sample("GovCloud.SharedKernel", ProjectRole.SharedKernel, moduleName: null);

        Assert.False(ModuleBoundaryRules.IsForbiddenCrossModuleReference(application, contracts));
        Assert.False(ModuleBoundaryRules.IsForbiddenCrossModuleReference(application, ownDomain));
        Assert.False(ModuleBoundaryRules.IsForbiddenCrossModuleReference(application, kernel));
        Assert.True(ModuleBoundaryRules.IsForbiddenCrossModuleReference(application, applicationOther));
    }

    [Fact]
    public void SharedKernel_may_not_reference_a_module_project()
    {
        var kernel = Sample("GovCloud.SharedKernel", ProjectRole.SharedKernel, moduleName: null);
        var moduleContracts = Sample("GovCloud.Modules.Identity.Contracts", ProjectRole.Contracts, "Identity");
        var host = Sample("GovCloud.Host", ProjectRole.Host, moduleName: null, sdk: "Microsoft.NET.Sdk.Web");

        Assert.True(ModuleBoundaryRules.IsForbiddenSharedKernelReference(kernel, moduleContracts));
        Assert.False(ModuleBoundaryRules.IsForbiddenSharedKernelReference(kernel, host));
    }

    [Fact]
    public void Module_name_comes_from_the_folder_under_src_modules()
    {
        var catalog = ProductionProjectCatalog.Load();
        var host = Assert.Single(catalog.Projects, project => project.Role == ProjectRole.Host);
        var projectPath = Path.Combine(
            catalog.RepositoryRoot,
            "src",
            "modules",
            "Contracts",
            "GovCloud.Modules.Contracts.Domain",
            "GovCloud.Modules.Contracts.Domain.csproj");

        Assert.Equal("Contracts", ProjectClassifier.ModuleName(catalog.RepositoryRoot, projectPath));
        Assert.Null(ProjectClassifier.ModuleName(catalog.RepositoryRoot, host.ProjectPath));
    }

    private static void NoViolations(IReadOnlyList<string> violations) =>
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));

    private static ProductionProject Sample(
        string name,
        ProjectRole role,
        string? moduleName,
        string sdk = "Microsoft.NET.Sdk") =>
        new(
            name,
            name,
            name,
            Path.Combine("src", "modules", moduleName ?? "shared", name + ".csproj"),
            moduleName,
            role,
            sdk,
            [],
            [],
            []);
}
