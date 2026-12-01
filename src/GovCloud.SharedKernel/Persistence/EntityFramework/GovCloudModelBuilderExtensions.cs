using System.Reflection;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GovCloud.SharedKernel.Persistence.EntityFramework;

public static class GovCloudModelBuilderExtensions
{
    private static readonly InstantValueConverter InstantConverter = new();

    public static void ApplyGovCloudConventions(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            if (clrType is null)
            {
                continue;
            }

            var tableName = GovCloudNaming.ToSnakeCase(clrType.Name);
            entityType.SetTableName(tableName);

            var entityDescription = clrType.GetCustomAttribute<EntityDescriptionAttribute>();
            if (entityDescription is not null)
            {
                entityType.SetComment(entityDescription.PersianText);
            }

            if (typeof(Entity).IsAssignableFrom(clrType) && !clrType.IsAbstract)
            {
                var entityBuilder = modelBuilder.Entity(clrType);
                entityBuilder.Property<Guid>(nameof(Entity.Id)).ValueGeneratedNever();

                var parameter = System.Linq.Expressions.Expression.Parameter(clrType, "entity");
                var deletedAt = System.Linq.Expressions.Expression.Property(parameter, nameof(Entity.DeletedAt));
                var nullConstant = System.Linq.Expressions.Expression.Constant(null, typeof(Instant?));
                var body = System.Linq.Expressions.Expression.Equal(deletedAt, nullConstant);
                var lambda = System.Linq.Expressions.Expression.Lambda(body, parameter);

                entityBuilder.HasQueryFilter(QueryFilterNames.SoftDelete, lambda);

                if (typeof(PublishedFact).IsAssignableFrom(clrType))
                {
                    entityBuilder.Property<Instant?>(nameof(PublishedFact.RecordedTo)).IsConcurrencyToken();
                    entityBuilder.HasIndex(nameof(PublishedFact.SupersedesId))
                        .IsUnique()
                        .HasFilter("recorded_at IS NOT NULL");
                }
            }

            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(GovCloudNaming.ToSnakeCase(property.Name));

                if (property.ClrType == typeof(Guid) || property.ClrType == typeof(Guid?))
                {
                    property.SetColumnType("uuid");
                }

                if (property.ClrType == typeof(Instant) || property.ClrType == typeof(Instant?))
                {
                    property.SetColumnType("timestamp with time zone");
                    property.SetValueConverter(InstantConverter);
                }

                var declaringType = property.PropertyInfo?.DeclaringType;
                var columnDescription = property.PropertyInfo?.GetCustomAttribute<ColumnDescriptionAttribute>()
                    ?? declaringType?.GetProperty(property.Name)?.GetCustomAttribute<ColumnDescriptionAttribute>();
                if (columnDescription is not null)
                {
                    property.SetComment(columnDescription.PersianText);
                }
            }
        }
    }
}
