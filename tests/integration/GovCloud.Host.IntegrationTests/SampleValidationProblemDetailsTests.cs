using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GovCloud.Host;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests;

public class GovCloudApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.ConfigureTestServices(CoordinatedTestHost.Register);
        // Last source wins over appsettings, user secrets, and the process environment,
        // so readiness tests stay fail-closed even when this machine has Development secrets.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(EmptyConnectionStrings());
        });
    }

    internal static Dictionary<string, string?> EmptyConnectionStrings() =>
        new(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Primary"] = "",
            ["ConnectionStrings:RabbitMq"] = "",
        };
}

/// <summary>
/// Replaces the real dependency checks with healthy stubs. No Docker broker is required.
/// </summary>
public sealed class HealthyDependenciesFactory : GovCloudApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<HealthCheckServiceOptions>(options =>
            {
                Replace(options, "postgres", "db", "پایگاه داده PostgreSQL آماده است.");
                Replace(options, "rabbitmq", "queue", "صف RabbitMQ آماده است.");
            });
        });
    }

    private static void Replace(HealthCheckServiceOptions options, string name, string dependencyTag, string description)
    {
        var existing = options.Registrations.Where(registration => registration.Name == name).ToList();
        foreach (var registration in existing)
        {
            options.Registrations.Remove(registration);
        }

        options.Registrations.Add(new HealthCheckRegistration(
            name,
            _ => new StubHealthCheck(HealthCheckResult.Healthy(description)),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready", dependencyTag]));
    }

    private sealed class StubHealthCheck(HealthCheckResult result) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }
}

/// <summary>
/// Points both checks at a closed port with a sentinel password. The body must not echo either.
/// </summary>
public sealed class UnreachableDependenciesFactory : GovCloudApiFactory
{
    internal const string SentinelSecret = "super-secret-value";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Primary"] =
                    $"Host=127.0.0.1;Port=1;Database=govcloud;Username=app;Password={SentinelSecret};Timeout=1",
                ["ConnectionStrings:RabbitMq"] =
                    $"amqp://app:{SentinelSecret}@127.0.0.1:1/",
            });
        });
    }
}

public sealed class SampleValidationProblemDetailsTests(AuthenticationApiFactory factory)
    : IClassFixture<AuthenticationApiFactory>
{
    private const string ValidationRoute = "/api/v1/samples/validation";

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":""}""")]
    [InlineData("""{"name":null}""")]
    public async Task Invalid_name_returns_persian_validation_problem(string json)
    {
        using var client = CreateAuthorizedClient(out _);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(ValidationRoute, content);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;

        Assert.Equal("درخواست نامعتبر است", problem.GetProperty("title").GetString());
        Assert.Equal("یک یا چند فیلد ورودی معتبر نیست.", problem.GetProperty("detail").GetString());
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.StartsWith("https://", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Contains("نام الزامی است.", EnumerateErrorMessages(problem), StringComparer.Ordinal);
        AssertNoInternalLeak(body);
    }

    [Fact]
    public async Task Valid_name_returns_no_content()
    {
        using var client = CreateAuthorizedClient(out _);
        using var response = await client.PostAsJsonAsync(ValidationRoute, new { name = "نمونه" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_json_returns_persian_problem_without_parser_text()
    {
        using var client = CreateAuthorizedClient(out _);
        using var content = new StringContent("{", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(ValidationRoute, content);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        Assert.Equal("درخواست نامعتبر است", problem.GetProperty("title").GetString());
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("JsonException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("System.", body, StringComparison.Ordinal);
        AssertNoInternalLeak(body);
    }

    [Fact]
    public async Task Unknown_route_without_token_is_rejected()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/does-not-exist");
        var body = await response.Content.ReadAsStringAsync();

        // FallbackPolicy is fail-closed: anonymous callers are challenged even for unknown API paths.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        Assert.Equal("احراز هویت انجام نشده است", problem.GetProperty("title").GetString());
        Assert.Equal("برای ادامه باید وارد شوید.", problem.GetProperty("detail").GetString());
        Assert.Equal(401, problem.GetProperty("status").GetInt32());
        AssertNoInternalLeak(body);
    }

    [Fact]
    public async Task Unknown_route_with_token_returns_persian_not_found_problem()
    {
        using var client = CreateAuthorizedClient(out _);
        using var response = await client.GetAsync("/api/v1/does-not-exist");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        Assert.Equal("منبع پیدا نشد", problem.GetProperty("title").GetString());
        Assert.Equal("منبع درخواستی پیدا نشد.", problem.GetProperty("detail").GetString());
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        AssertNoInternalLeak(body);
    }

    private HttpClient CreateAuthorizedClient(out string subject)
    {
        subject = $"sample-{Guid.NewGuid():N}";
        factory.Accounts.Set(
            subject,
            LocalAccountLookup.Active(new AuthenticatedAccount(
                Guid.CreateVersion7(),
                subject,
                "نمونه",
                AccountKindDto.Human,
                [])));

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.Keys.Mint(subject));
        return client;
    }

    [Fact]
    public async Task Unhandled_exception_hides_database_message()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddGovCloudProblemDetails();

        var app = builder.Build();
        app.UseGovCloudProblemDetails();
        app.MapGet("/probe", () =>
        {
            throw new InvalidOperationException(
                "42P01: relation \"users\" does not exist; SELECT password FROM users");
        });

        await app.StartAsync();
        try
        {
            using var client = app.GetTestClient();
            using var response = await client.GetAsync("/probe");
            var body = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            using var document = JsonDocument.Parse(body);
            var problem = document.RootElement;
            Assert.Equal("خطای داخلی سرور", problem.GetProperty("title").GetString());
            Assert.Equal(
                "خطای غیرمنتظره رخ داد. شناسه پیگیری را به پشتیبانی بدهید.",
                problem.GetProperty("detail").GetString());
            Assert.Equal(500, problem.GetProperty("status").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
            Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SELECT", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("42P01", body, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
            Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
            AssertNoInternalLeak(body);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static IEnumerable<string> EnumerateErrorMessages(JsonElement problem)
    {
        if (!problem.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        foreach (var property in errors.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var message in property.Value.EnumerateArray())
            {
                var text = message.GetString();
                if (text is not null)
                {
                    yield return text;
                }
            }
        }
    }

    private static void AssertNoInternalLeak(string body)
    {
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SqlException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
    }
}
