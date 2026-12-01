using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GovCloud.SharedKernel.Persistence.EntityFramework;

public static class DataDictionaryWriter
{
    public static string WriteMarkdown(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var designTimeModel = context.GetService<IDesignTimeModel>();
        return WriteMarkdown(designTimeModel.Model);
    }

    public static string WriteMarkdown(IModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var builder = new StringBuilder();
        builder.AppendLine("# فرهنگ داده");
        builder.AppendLine();

        foreach (var entityType in model.GetEntityTypes().OrderBy(e => e.GetTableName(), StringComparer.Ordinal))
        {
            var schema = entityType.GetTableMappings().FirstOrDefault()?.Table.Schema ?? "public";
            var table = entityType.GetTableName() ?? entityType.ClrType.Name;
            var tableComment = entityType.GetComment();

            builder.AppendLine($"## {schema}.{table}");
            if (!string.IsNullOrWhiteSpace(tableComment))
            {
                builder.AppendLine();
                builder.AppendLine(tableComment);
            }

            builder.AppendLine();
            builder.AppendLine("| ستون | نوع | توضیح |");
            builder.AppendLine("| --- | --- | --- |");

            foreach (var property in entityType.GetProperties().OrderBy(p => p.GetColumnName()))
            {
                var columnName = property.GetColumnName() ?? property.Name;
                var storeType = property.GetColumnType() ?? property.ClrType.Name;
                var comment = property.GetComment() ?? string.Empty;
                builder.AppendLine($"| `{columnName}` | {storeType} | {comment} |");
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }
}
