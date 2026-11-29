using System.Text;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

internal static class SiemExportErrors
{
    public static string Sanitize(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = exception.Message;
        if (string.IsNullOrEmpty(message))
        {
            return "siem_export_failed";
        }

        var builder = new StringBuilder(Math.Min(message.Length, 500));
        foreach (var character in message)
        {
            if (builder.Length >= 500)
            {
                break;
            }

            if (char.IsControl(character))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }

                continue;
            }

            builder.Append(character);
        }

        var text = builder.ToString().Trim();
        return text.Length == 0 ? "siem_export_failed" : text;
    }
}
