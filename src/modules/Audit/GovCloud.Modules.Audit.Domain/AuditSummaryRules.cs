namespace GovCloud.Modules.Audit.Domain;

internal static class AuditSummaryRules
{
    public static bool IsSecretField(string normalizedName)
    {
        if (normalizedName.Contains("api_key", StringComparison.Ordinal)
            || normalizedName.Contains("private_key", StringComparison.Ordinal)
            || normalizedName.Contains("client_secret", StringComparison.Ordinal)
            || normalizedName.Contains("document_body", StringComparison.Ordinal)
            || normalizedName.Contains("document_content", StringComparison.Ordinal)
            || normalizedName.Contains("raw_document", StringComparison.Ordinal)
            || normalizedName.Contains("file_bytes", StringComparison.Ordinal)
            || normalizedName.Contains("file_content", StringComparison.Ordinal)
            || normalizedName.Contains("apikey", StringComparison.Ordinal)
            || normalizedName.Contains("privatekey", StringComparison.Ordinal)
            || normalizedName.Contains("clientsecret", StringComparison.Ordinal)
            || normalizedName.Contains("documentbody", StringComparison.Ordinal)
            || normalizedName.Contains("documentcontent", StringComparison.Ordinal)
            || normalizedName.Contains("rawdocument", StringComparison.Ordinal))
        {
            return true;
        }

        var segments = normalizedName.Split(['_', '.'], StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            if (segment is "password" or "passwd" or "pwd" or "secret" or "token")
            {
                return true;
            }
        }

        return false;
    }

    public static bool LooksLikeSecretValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        if (value.Contains("-----BEGIN", StringComparison.Ordinal)
            || value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!value.StartsWith("eyJ", StringComparison.Ordinal) || value.Contains(' '))
        {
            return false;
        }

        var dots = 0;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '.')
            {
                dots++;
            }
        }

        return dots == 2;
    }
}
