using System.Text;
using System.Text.Json;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Audit.Domain;

public static class AuditChangeSummaryJson
{
    public static string Write(IReadOnlyList<AuditChangeField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var builder = new StringBuilder(fields.Count * 48);
        builder.Append("{\"v\":1,\"fields\":[");
        for (var index = 0; index < fields.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            WriteField(builder, fields[index]);
        }

        builder.Append("]}");
        return builder.ToString();
    }

    public static Result<IReadOnlyList<AuditChangeField>> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("change_summary"));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || CountProperties(root) != 2)
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("change_summary"));
            }

            if (!root.TryGetProperty("v", out var version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1)
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("change_summary"));
            }

            if (!root.TryGetProperty("fields", out var fieldsElement) || fieldsElement.ValueKind != JsonValueKind.Array)
            {
                return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("change_summary"));
            }

            var fields = new List<AuditChangeField>();
            foreach (var element in fieldsElement.EnumerateArray())
            {
                var parsed = ParseField(element);
                if (parsed.IsFailure)
                {
                    return Result.Failure<IReadOnlyList<AuditChangeField>>(parsed.Error);
                }

                fields.Add(parsed.Value);
            }

            return Result.Success<IReadOnlyList<AuditChangeField>>(fields);
        }
        catch (JsonException)
        {
            return Result.Failure<IReadOnlyList<AuditChangeField>>(AuditErrors.InvalidField("change_summary"));
        }
    }

    private static Result<AuditChangeField> ParseField(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("kind", out var kindElement)
            || kindElement.ValueKind != JsonValueKind.String)
        {
            return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
        }

        var kind = kindElement.GetString();
        var expectedCount = kind switch
        {
            "value" => 4,
            "financial" => 4,
            "confidential" => 3,
            _ => 0,
        };
        if (expectedCount == 0 || CountProperties(element) != expectedCount)
        {
            return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
        }

        if (!TryGetString(element, "name", out var name) || name is null)
        {
            return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
        }

        switch (kind)
        {
            case "value":
                if (!TryGetNullableString(element, "before", out var before)
                    || !TryGetNullableString(element, "after", out var after))
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
                }

                return Result.Success(AuditChangeField.Value(name, before, after));
            case "financial":
                if (!TryGetBool(element, "changed", out var changed)
                    || !changed
                    || !TryGetBool(element, "permission", out var permission))
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
                }

                return Result.Success(AuditChangeField.Financial(name, permission));
            case "confidential":
                if (!TryGetBool(element, "changed", out var confidentialChanged) || !confidentialChanged)
                {
                    return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
                }

                return Result.Success(AuditChangeField.Confidential(name));
            default:
                return Result.Failure<AuditChangeField>(AuditErrors.InvalidField("change_summary"));
        }
    }

    private static void WriteField(StringBuilder builder, AuditChangeField field)
    {
        builder.Append("{\"name\":");
        AppendJsonString(builder, field.Name);
        builder.Append(",\"kind\":");
        switch (field.Kind)
        {
            case AuditChangeKind.Value:
                builder.Append("\"value\",\"before\":");
                AppendJsonValue(builder, field.Before);
                builder.Append(",\"after\":");
                AppendJsonValue(builder, field.After);
                break;
            case AuditChangeKind.Financial:
                builder.Append("\"financial\",\"changed\":true,\"permission\":");
                builder.Append(field.FinancialPermissionGranted == true ? "true" : "false");
                break;
            case AuditChangeKind.Confidential:
                builder.Append("\"confidential\",\"changed\":true");
                break;
            default:
                throw new InvalidOperationException("Unknown audit change kind.");
        }

        builder.Append('}');
    }

    private static void AppendJsonValue(StringBuilder builder, string? value)
    {
        if (value is null)
        {
            builder.Append("null");
            return;
        }

        AppendJsonString(builder, value);
    }

    private static void AppendJsonString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (character < 0x20)
                    {
                        builder.Append("\\u");
                        builder.Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    private static int CountProperties(JsonElement element)
    {
        var count = 0;
        var properties = element.EnumerateObject();
        while (properties.MoveNext())
        {
            count++;
        }

        return count;
    }

    private static bool TryGetString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return value is not null;
    }

    private static bool TryGetNullableString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property))
        {
            return false;
        }

        if (property.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return true;
    }

    private static bool TryGetBool(JsonElement element, string name, out bool value)
    {
        value = false;
        if (!element.TryGetProperty(name, out var property)
            || (property.ValueKind != JsonValueKind.True && property.ValueKind != JsonValueKind.False))
        {
            return false;
        }

        value = property.GetBoolean();
        return true;
    }
}
