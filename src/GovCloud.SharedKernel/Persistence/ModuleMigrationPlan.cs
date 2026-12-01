namespace GovCloud.SharedKernel.Persistence;

public static class ModuleMigrationPlan
{
    public static IReadOnlyList<IModuleMigrations> Order(IReadOnlyList<IModuleMigrations> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        if (modules.Count == 0)
        {
            return [];
        }

        var bySchema = modules.ToDictionary(m => m.Schema, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var orderedSchemas = new List<string>();

        void Visit(string schema)
        {
            if (visited.Contains(schema))
            {
                return;
            }

            if (visiting.Contains(schema))
            {
                throw new InvalidOperationException($"وابستگی مهاجرت حلقه‌ای برای schema «{schema}» یافت شد.");
            }

            visiting.Add(schema);
            if (bySchema.TryGetValue(schema, out var module))
            {
                foreach (var dependency in module.DependsOn)
                {
                    if (!bySchema.ContainsKey(dependency))
                    {
                        throw new InvalidOperationException(
                            $"وابستگی مهاجرت «{dependency}» برای schema «{schema}» در رجیستر نیست.");
                    }

                    Visit(dependency);
                }
            }

            visiting.Remove(schema);
            visited.Add(schema);
            orderedSchemas.Add(schema);
        }

        foreach (var module in modules.OrderBy(m => SchemaOrder.IndexOf(m.Schema)).ThenBy(m => m.Schema, StringComparer.Ordinal))
        {
            Visit(module.Schema);
        }

        return orderedSchemas
            .Distinct(StringComparer.Ordinal)
            .Select(schema => bySchema[schema])
            .ToList();
    }
}
