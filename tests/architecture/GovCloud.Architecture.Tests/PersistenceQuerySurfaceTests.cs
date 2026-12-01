using System.Reflection;
using GovCloud.SharedKernel.Persistence;

namespace GovCloud.Architecture.Tests;

public sealed class PersistenceQuerySurfaceTests
{
    [Fact]
    public void AsOf_query_entry_points_live_in_PublishedFactQuery_types_only()
    {
        var kernelAssembly = typeof(PublishedFactQuery).Assembly;
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(PublishedFactQuery),
            nameof(PublishedFactQueryExtensions),
        };

        var offenders = kernelAssembly
            .GetExportedTypes()
            .Where(t => t.IsClass && allowed.Contains(t.Name) == false)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => string.Equals(m.Name, "AsOf", StringComparison.Ordinal))
            .Select(m => $"{m.DeclaringType!.FullName}.{m.Name}")
            .ToList();

        Assert.Empty(offenders);
    }
}
