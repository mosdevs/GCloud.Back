using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GovCloud.Host.IntegrationTests;

public sealed class HealthResponseRedactionTests
{
    [Theory]
    [InlineData("postgres", "اتصال به پایگاه داده PostgreSQL برقرار نشد.")]
    [InlineData("rabbitmq", "اتصال به صف RabbitMQ برقرار نشد.")]
    [InlineData("other", "بررسی آمادگی سرویس موفق نبود.")]
    public async Task Framework_timeout_or_exception_details_are_replaced_with_safe_Persian_text(string name, string expected)
    {
        const string sensitive = "Host=private;Password=never-expose-this";
        var context = new DefaultHttpContext();
        await using var body = new MemoryStream();
        context.Response.Body = body;
        var entry = new HealthReportEntry(HealthStatus.Unhealthy,
            "A timeout occurred while running check. " + sensitive, TimeSpan.Zero,
            new OperationCanceledException(sensitive), null, ["ready"]);
        var report = new HealthReport(new Dictionary<string, HealthReportEntry> { [name] = entry }, TimeSpan.Zero);

        await GovCloudHealthCheckExtensions.WriteResponseAsync(context, report);
        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body);
        var check = Assert.Single(document.RootElement.GetProperty("checks").EnumerateArray());
        Assert.Equal("Unhealthy", check.GetProperty("status").GetString());
        Assert.Equal(expected, check.GetProperty("description").GetString());
        Assert.DoesNotContain("never-expose-this", document.RootElement.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("timeout", document.RootElement.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
