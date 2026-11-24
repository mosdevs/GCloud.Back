using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GovCloud.Host;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;

namespace GovCloud.Host.IntegrationTests;

public sealed class GovCloudApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
    }
}

public sealed class SampleValidationProblemDetailsTests(GovCloudApiFactory factory)
    : IClassFixture<GovCloudApiFactory>
{
    private const string ValidationRoute = "/api/v1/samples/validation";

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":""}""")]
    [InlineData("""{"name":null}""")]
    public async Task Invalid_name_returns_persian_validation_problem(string json)
    {
        using var client = factory.CreateClient();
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
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(ValidationRoute, new { name = "نمونه" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_json_returns_persian_problem_without_parser_text()
    {
        using var client = factory.CreateClient();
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
    public async Task Unknown_route_returns_persian_not_found_problem()
    {
        using var client = factory.CreateClient();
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
