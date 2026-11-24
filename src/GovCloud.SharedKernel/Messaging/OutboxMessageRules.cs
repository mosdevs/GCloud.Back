using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GovCloud.SharedKernel.Messaging;

public static partial class OutboxMessageRules
{
    [GeneratedRegex("^[a-z0-9]+(\\.[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TypePattern();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex SchemaPattern();

    public static void ValidateType(string type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        if (type.Length > OutboxMessage.MaxTypeLength || !TypePattern().IsMatch(type))
        {
            throw new ArgumentException(
                "Outbox type must be dotted lowercase tokens (e.g. probe.saved).",
                nameof(type));
        }
    }

    public static void ValidatePayload(string payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        if (Encoding.UTF8.GetByteCount(payloadJson) > OutboxMessage.MaxPayloadBytes)
        {
            throw new ArgumentException(
                $"Outbox payload exceeds {OutboxMessage.MaxPayloadBytes} bytes.",
                nameof(payloadJson));
        }

        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Outbox payload must be a JSON object.", nameof(payloadJson));
            }
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("Outbox payload must be valid JSON.", nameof(payloadJson), ex);
        }
    }

    public static void ValidateTraceId(string? traceId)
    {
        if (traceId is null)
        {
            return;
        }

        if (traceId.Length is 0 or > OutboxMessage.MaxTraceIdLength)
        {
            throw new ArgumentException(
                $"TraceId length must be between 1 and {OutboxMessage.MaxTraceIdLength}.",
                nameof(traceId));
        }
    }

    public static string ValidateAndQuoteSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        if (!SchemaPattern().IsMatch(schema)
            || schema.Equals("public", StringComparison.Ordinal)
            || schema.Equals("information_schema", StringComparison.Ordinal)
            || schema.StartsWith("pg_", StringComparison.Ordinal))
        {
            throw new ArgumentException("Outbox schema name is not allowed.", nameof(schema));
        }

        return "\"" + schema + "\"";
    }
}
