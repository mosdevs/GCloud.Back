using System.Net;
using System.Text.Json;

namespace GovCloud.Host.IntegrationTests;

public sealed class OpenApiAndHealthTests(GovCloudApiFactory factory)
    : IClassFixture<GovCloudApiFactory>
{
    private const string SampleRoute = "/api/v1/samples/validation";

    [Fact]
    public async Task Live_returns_process_health_without_dependency_checks()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/live");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());

        var check = Assert.Single(document.RootElement.GetProperty("checks").EnumerateArray());
        Assert.Equal("process", check.GetProperty("name").GetString());
        Assert.Equal("Healthy", check.GetProperty("status").GetString());
        Assert.Equal(["live"], ReadTags(check));
        Assert.DoesNotContain("db", body, StringComparison.Ordinal);
        Assert.DoesNotContain("queue", body, StringComparison.Ordinal);
        AssertNoInternalLeak(body);
    }

    [Fact]
    public async Task Ready_is_unhealthy_when_connection_strings_are_missing()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        Assert.Equal("Unhealthy", document.RootElement.GetProperty("status").GetString());

        var checks = document.RootElement.GetProperty("checks").EnumerateArray().ToArray();
        var postgres = Assert.Single(checks, check => check.GetProperty("name").GetString() == "postgres");
        var rabbit = Assert.Single(checks, check => check.GetProperty("name").GetString() == "rabbitmq");

        Assert.Equal("Unhealthy", postgres.GetProperty("status").GetString());
        Assert.Equal("رشته اتصال پایگاه داده تنظیم نشده است.", postgres.GetProperty("description").GetString());
        Assert.Equal(["ready", "db"], ReadTags(postgres));

        Assert.Equal("Unhealthy", rabbit.GetProperty("status").GetString());
        Assert.Equal("رشته اتصال صف تنظیم نشده است.", rabbit.GetProperty("description").GetString());
        Assert.Equal(["ready", "queue"], ReadTags(rabbit));
        AssertNoInternalLeak(body);
    }

    [Fact]
    public async Task OpenApi_document_is_generated_from_the_sample_endpoint()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var openApiVersion = root.GetProperty("openapi").GetString();
        Assert.NotNull(openApiVersion);
        Assert.StartsWith("3.1", openApiVersion, StringComparison.Ordinal);

        var info = root.GetProperty("info");
        Assert.Equal("GovCloud", info.GetProperty("title").GetString());
        Assert.Equal("v1", info.GetProperty("version").GetString());
        Assert.Contains("نسخه ۱", info.GetProperty("description").GetString(), StringComparison.Ordinal);

        var operation = root.GetProperty("paths").GetProperty(SampleRoute).GetProperty("post");
        Assert.Equal("ValidateSample", operation.GetProperty("operationId").GetString());
        Assert.Equal("اعتبارسنجی نمونه", operation.GetProperty("summary").GetString());
        Assert.Contains("فارسی", operation.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Contains("کسب‌وکار", operation.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Equal("نمونه", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        Assert.True(operation.GetProperty("responses").TryGetProperty("204", out _));
        Assert.True(operation.GetProperty("responses").TryGetProperty("400", out _));
        Assert.True(operation.GetProperty("responses").TryGetProperty("401", out _));

        var documentSecurity = Assert.Single(root.GetProperty("security").EnumerateArray());
        Assert.True(documentSecurity.TryGetProperty("bearer", out _));

        var bearerScheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("bearer");
        Assert.Equal("http", bearerScheme.GetProperty("type").GetString());
        Assert.Equal("bearer", bearerScheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearerScheme.GetProperty("bearerFormat").GetString());

        var paths = root.GetProperty("paths");
        Assert.False(paths.TryGetProperty("/health/live", out _));
        Assert.False(paths.TryGetProperty("/health/ready", out _));
        Assert.False(paths.TryGetProperty("/openapi/v1.json", out _));
    }

    [Fact]
    public async Task Unknown_openapi_document_is_not_found()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v2.json");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static void AssertNoInternalLeak(string body)
    {
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amqp://", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", body, StringComparison.Ordinal);
    }

    private static string[] ReadTags(JsonElement check)
    {
        return check.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()!).ToArray();
    }
}

public sealed class ReadyWhenDependenciesHealthyTests(HealthyDependenciesFactory factory)
    : IClassFixture<HealthyDependenciesFactory>
{
    [Fact]
    public async Task Ready_is_green_when_postgres_and_rabbitmq_report_healthy()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());

        var checks = document.RootElement.GetProperty("checks").EnumerateArray().ToArray();
        var postgres = Assert.Single(checks, check => check.GetProperty("name").GetString() == "postgres");
        var rabbit = Assert.Single(checks, check => check.GetProperty("name").GetString() == "rabbitmq");
        Assert.Equal("Healthy", postgres.GetProperty("status").GetString());
        Assert.Equal("Healthy", rabbit.GetProperty("status").GetString());
        Assert.Equal(["ready", "db"], ReadTags(postgres));
        Assert.Equal(["ready", "queue"], ReadTags(rabbit));
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
    }

    private static string[] ReadTags(JsonElement check)
    {
        return check.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()!).ToArray();
    }
}

public sealed class ReadyWhenDependenciesUnreachableTests(UnreachableDependenciesFactory factory)
    : IClassFixture<UnreachableDependenciesFactory>
{
    [Fact]
    public async Task Ready_does_not_leak_connection_failures()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        using var document = JsonDocument.Parse(body);
        Assert.Equal("Unhealthy", document.RootElement.GetProperty("status").GetString());

        var checks = document.RootElement.GetProperty("checks").EnumerateArray().ToArray();
        var postgres = Assert.Single(checks, check => check.GetProperty("name").GetString() == "postgres");
        var rabbit = Assert.Single(checks, check => check.GetProperty("name").GetString() == "rabbitmq");
        Assert.Equal("Unhealthy", postgres.GetProperty("status").GetString());
        Assert.Equal("اتصال به پایگاه داده PostgreSQL برقرار نشد.", postgres.GetProperty("description").GetString());
        Assert.Equal("Unhealthy", rabbit.GetProperty("status").GetString());
        Assert.Equal("اتصال به صف RabbitMQ برقرار نشد.", rabbit.GetProperty("description").GetString());

        Assert.DoesNotContain(UnreachableDependenciesFactory.SentinelSecret, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amqp://", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", body, StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT", body, StringComparison.OrdinalIgnoreCase);
    }
}
