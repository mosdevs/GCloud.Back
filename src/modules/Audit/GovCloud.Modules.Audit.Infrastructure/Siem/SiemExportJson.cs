using System.Text.Json;
using GovCloud.Modules.Audit.Application;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

internal static class SiemExportJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static string Serialize(SiemExportPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return JsonSerializer.Serialize(payload, Options);
    }
}
