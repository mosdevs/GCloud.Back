using System.Reflection;

namespace GovCloud.Architecture.Tests;

/// <summary>
/// FR-CST-06 / ADR 0004: binary floating point is forbidden on money paths.
/// SharedKernel Money types are always checked; Cost module projects are checked when present.
/// </summary>
internal static class MoneyPathRules
{
    private static readonly HashSet<Type> Forbidden = [typeof(float), typeof(double), typeof(float?), typeof(double?)];

    public static IReadOnlyList<string> Violations(ProductionProjectCatalog catalog)
    {
        var violations = new List<string>();

        var kernel = catalog.Projects.SingleOrDefault(project => project.Role == ProjectRole.SharedKernel);
        if (kernel is null)
        {
            return ["GovCloud.SharedKernel was not found under src."];
        }

        if (!BuiltAssemblyLoader.TryLoad(kernel, out var kernelAssembly))
        {
            return ["SharedKernel assembly could not be loaded, so money path types were not checked."];
        }

        AppendBinaryFloatingPointViolations(
            violations,
            kernelAssembly,
            type => type.Namespace is not null
                && type.Namespace.StartsWith("GovCloud.SharedKernel.Money", StringComparison.Ordinal),
            describe: typeName => $"SharedKernel money type '{typeName}' exposes float/double.");

        foreach (var project in catalog.Projects.Where(project =>
                     string.Equals(project.ModuleName, "Cost", StringComparison.OrdinalIgnoreCase)))
        {
            if (!BuiltAssemblyLoader.TryLoad(project, out var assembly))
            {
                violations.Add($"Cost project '{project.Name}' could not be loaded for money path checks.");
                continue;
            }

            AppendBinaryFloatingPointViolations(
                violations,
                assembly,
                type => true,
                describe: typeName => $"Cost type '{typeName}' in '{project.Name}' exposes float/double on a money path assembly.");
        }

        return violations;
    }

    private static void AppendBinaryFloatingPointViolations(
        List<string> violations,
        Assembly assembly,
        Func<Type, bool> includeType,
        Func<string, string> describe)
    {
        foreach (var type in assembly.GetTypes().Where(includeType))
        {
            if (type.IsEnum)
            {
                continue;
            }

            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (Forbidden.Contains(property.PropertyType))
                {
                    violations.Add(describe($"{type.FullName}.{property.Name}"));
                }
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsSpecialName || field.Name.Contains('<', StringComparison.Ordinal))
                {
                    // Skip compiler-generated backing fields already covered via properties when public.
                    // Still ban explicit float/double fields (including private).
                }

                if (Forbidden.Contains(field.FieldType))
                {
                    violations.Add(describe($"{type.FullName}.{field.Name}"));
                }
            }
        }
    }
}
