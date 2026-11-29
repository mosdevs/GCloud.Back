namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Removes ACC-03 values from structured log state. A key is sensitive when it equals a name in
/// <see cref="SensitiveFinancialFields.Names"/>, the same name with dots removed, or the camel/Pascal
/// form (<c>contractAmount</c>, <c>ContractAmount</c>, and the payment and guarantee equivalents),
/// ignoring case. A key that ends with <c>.</c> plus one of those forms is sensitive too
/// (<c>request.contract.amount</c>). The leaf <c>amount</c> alone is not.
/// </summary>
public static class SensitiveFinancialFieldRedactor
{
    public const string RedactedValue = "[REDACTED]";

    private static readonly string[] MatchKeys = BuildMatchKeys();

    public static bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        for (var index = 0; index < MatchKeys.Length; index++)
        {
            var candidate = MatchKeys[index];
            if (key.Equals(candidate, StringComparison.OrdinalIgnoreCase)
                || key.EndsWith("." + candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<KeyValuePair<string, object?>> Redact(
        IReadOnlyList<KeyValuePair<string, object?>> state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var copy = new List<KeyValuePair<string, object?>>(state.Count);
        for (var index = 0; index < state.Count; index++)
        {
            var pair = state[index];
            copy.Add(IsSensitiveKey(pair.Key)
                ? new KeyValuePair<string, object?>(pair.Key, RedactedValue)
                : pair);
        }

        return copy;
    }

    public static IReadOnlyDictionary<string, object?> Redact(IReadOnlyDictionary<string, object?> state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var copy = new Dictionary<string, object?>(state.Count, StringComparer.Ordinal);
        foreach (var pair in state)
        {
            copy[pair.Key] = IsSensitiveKey(pair.Key) ? RedactedValue : pair.Value;
        }

        return copy;
    }

    /// <summary>
    /// Copies list or dictionary state when a sensitive key is present. Unrecognized state is left unchanged.
    /// </summary>
    public static bool TryRedact(object? state, out object? redacted)
    {
        redacted = null;
        if (state is IReadOnlyList<KeyValuePair<string, object?>> list)
        {
            if (!ContainsSensitiveKey(list))
            {
                return false;
            }

            redacted = Redact(list);
            return true;
        }

        if (state is not System.Collections.IEnumerable enumerable || state is string)
        {
            return false;
        }

        var pairs = new List<KeyValuePair<string, object?>>();
        var sensitive = false;
        foreach (var item in enumerable)
        {
            if (item is not KeyValuePair<string, object?> pair)
            {
                return false;
            }

            if (IsSensitiveKey(pair.Key))
            {
                sensitive = true;
            }

            pairs.Add(pair);
        }

        if (!sensitive)
        {
            return false;
        }

        redacted = Redact(pairs);
        return true;
    }

    internal static string Format(IReadOnlyList<KeyValuePair<string, object?>> state)
    {
        string? template = null;
        for (var index = 0; index < state.Count; index++)
        {
            if (state[index].Key == "{OriginalFormat}" && state[index].Value is string text)
            {
                template = text;
                break;
            }
        }

        if (template is null)
        {
            return string.Join(' ', state.Select(pair => pair.Key + "=" + pair.Value));
        }

        var rendered = template;
        var ordered = new List<KeyValuePair<string, object?>>(state.Count);
        for (var index = 0; index < state.Count; index++)
        {
            if (state[index].Key != "{OriginalFormat}")
            {
                ordered.Add(state[index]);
            }
        }

        ordered.Sort(static (left, right) => right.Key.Length.CompareTo(left.Key.Length));
        for (var index = 0; index < ordered.Count; index++)
        {
            var pair = ordered[index];
            rendered = rendered.Replace(
                "{" + pair.Key + "}",
                pair.Value?.ToString() ?? string.Empty,
                StringComparison.Ordinal);
        }

        return rendered;
    }

    private static bool ContainsSensitiveKey(IReadOnlyList<KeyValuePair<string, object?>> state)
    {
        for (var index = 0; index < state.Count; index++)
        {
            if (IsSensitiveKey(state[index].Key))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] BuildMatchKeys()
    {
        var keys = new List<string>();
        foreach (var name in SensitiveFinancialFields.Names)
        {
            var dot = name.LastIndexOf('.');
            var prefix = dot < 0 ? name : name[..dot];
            var leaf = dot < 0 ? name : name[(dot + 1)..];
            var compact = prefix + leaf;
            var camel = prefix + Capitalize(leaf);
            var pascal = Capitalize(prefix) + Capitalize(leaf);
            keys.Add(name);
            keys.Add(compact);
            keys.Add(camel);
            keys.Add(pascal);
        }

        return keys
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string Capitalize(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        return char.ToUpperInvariant(value[0]) + value[1..];
    }
}
