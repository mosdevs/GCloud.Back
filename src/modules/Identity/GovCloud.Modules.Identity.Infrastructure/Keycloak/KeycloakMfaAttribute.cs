using System.Text.Json;
using System.Text.Json.Nodes;

namespace GovCloud.Modules.Identity.Infrastructure;

/// <summary>
/// User attribute and required action read by the govcloud conditional-OTP authenticator.
/// </summary>
internal static class KeycloakMfaAttribute
{
    public const string Name = "govcloud.mfa";

    public const string RequiredValue = "required";

    public const string ConfigureTotpAction = "CONFIGURE_TOTP";

    public const string OtpCredentialType = "otp";

    /// <summary>
    /// True when the credentials array contains <see cref="OtpCredentialType"/>.
    /// Null when the payload is not a JSON array of credential objects, or a present type is not a string.
    /// </summary>
    public static bool? HasOtpCredential(string credentialsJson)
    {
        ArgumentNullException.ThrowIfNull(credentialsJson);

        try
        {
            using var document = JsonDocument.Parse(credentialsJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var credential in document.RootElement.EnumerateArray())
            {
                if (credential.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                if (!credential.TryGetProperty("type", out var type))
                {
                    continue;
                }

                if (type.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                if (string.Equals(type.GetString(), OtpCredentialType, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns the user representation to PUT.
    /// Sets or removes <see cref="Name"/>, adds or removes <see cref="ConfigureTotpAction"/>,
    /// and drops read-only <c>access</c> and <c>credentials</c> so they are not written back.
    /// Null means the document is not a user object and must not be written back.
    /// </summary>
    public static string? WithRequirement(string userJson, bool mfaRequired, bool hasOtpCredential)
    {
        ArgumentNullException.ThrowIfNull(userJson);

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(userJson);
        }
        catch (JsonException)
        {
            return null;
        }

        if (parsed is not JsonObject user)
        {
            return null;
        }

        if (!TrySetMfaAttribute(user, mfaRequired) || !TryApplyRequiredActions(user, mfaRequired, hasOtpCredential))
        {
            return null;
        }

        user.Remove("access");
        user.Remove("credentials");
        return user.ToJsonString();
    }

    private static bool TrySetMfaAttribute(JsonObject user, bool mfaRequired)
    {
        var current = user["attributes"];
        JsonObject attributes;
        if (current is JsonObject existing)
        {
            attributes = existing;
        }
        else if (current is null || current.GetValueKind() == JsonValueKind.Null)
        {
            attributes = new JsonObject();
            user["attributes"] = attributes;
        }
        else
        {
            return false;
        }

        if (mfaRequired)
        {
            attributes[Name] = new JsonArray(RequiredValue);
        }
        else
        {
            attributes.Remove(Name);
        }

        return true;
    }

    private static bool TryApplyRequiredActions(JsonObject user, bool mfaRequired, bool hasOtpCredential)
    {
        var keepConfigureTotp = mfaRequired && !hasOtpCredential;
        var current = user["requiredActions"];
        if (current is null || current.GetValueKind() == JsonValueKind.Null)
        {
            if (keepConfigureTotp)
            {
                user["requiredActions"] = new JsonArray(ConfigureTotpAction);
            }
            else if (current is not null)
            {
                user.Remove("requiredActions");
            }

            return true;
        }

        if (current is not JsonArray existing)
        {
            return false;
        }

        var next = new JsonArray();
        var includedConfigure = false;
        foreach (var item in existing)
        {
            if (item is null || item.GetValueKind() != JsonValueKind.String)
            {
                return false;
            }

            var action = item.GetValue<string>();
            if (string.IsNullOrEmpty(action))
            {
                return false;
            }

            if (string.Equals(action, ConfigureTotpAction, StringComparison.Ordinal))
            {
                if (keepConfigureTotp && !includedConfigure)
                {
                    next.Add(item.DeepClone());
                    includedConfigure = true;
                }

                continue;
            }

            next.Add(item.DeepClone());
        }

        if (keepConfigureTotp && !includedConfigure)
        {
            next.Add(JsonValue.Create(ConfigureTotpAction));
        }

        user["requiredActions"] = next;
        return true;
    }
}
