using System.Reflection;
using System.Text.RegularExpressions;

namespace GovCloud.SharedKernel.Persistence;

public static partial class EntityDescriptionRules
{
    private static readonly Regex PersianScript = PersianRegex();

    public static IReadOnlyList<string> MissingPersianDescriptions(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var violations = new List<string>();

        foreach (var type in assembly.GetExportedTypes())
        {
            if (type.IsAbstract || !typeof(Entity).IsAssignableFrom(type))
            {
                continue;
            }

            var entityDescription = type.GetCustomAttribute<EntityDescriptionAttribute>();
            if (entityDescription is null || !ContainsPersian(entityDescription.PersianText))
            {
                violations.Add($"نوع «{type.Name}» باید EntityDescriptionAttribute با متن فارسی داشته باشد.");
            }

            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.Name is nameof(Entity.IsDeleted) or nameof(PublishedFact.IsPublished))
                {
                    continue;
                }

                if (property.GetSetMethod(nonPublic: true) is null)
                {
                    continue;
                }

                var columnDescription = property.GetCustomAttribute<ColumnDescriptionAttribute>();
                if (columnDescription is null || !ContainsPersian(columnDescription.PersianText))
                {
                    violations.Add(
                        $"ویژگی «{type.Name}.{property.Name}» باید ColumnDescriptionAttribute با متن فارسی داشته باشد.");
                }
            }
        }

        return violations;
    }

    private static bool ContainsPersian(string? text) =>
        !string.IsNullOrWhiteSpace(text) && PersianScript.IsMatch(text);

    [GeneratedRegex(@"[\u0600-\u06FF]")]
    private static partial Regex PersianRegex();
}
