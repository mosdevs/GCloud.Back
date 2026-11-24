using GovCloud.SharedKernel.Messaging;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using GovCloud.SharedKernel.Ids;
using GovCloud.SharedKernel.Time;
using System.Diagnostics;

namespace GovCloud.Host.IntegrationTests.Outbox;

public sealed class OutboxFixture : IAsyncLifetime
{
    public const string ProbeSchema = "outbox_probe";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("pgvector/pgvector:0.8.7-pg16-bookworm")
        .WithDatabase("govcloud")
        .WithUsername("app")
        .WithPassword("outbox-test")
        .Build();

    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder("rabbitmq:3.13.7-management")
        .WithUsername("app")
        .WithPassword("outbox-test")
        .Build();

    private IHost _consumerHost = null!;

    public string PostgresConnectionString => _postgres.GetConnectionString();

    public string RabbitMqConnectionString => _rabbitMq.GetConnectionString();

    public OutboxRecordingSink Sink { get; } = new();

    public DuplicateGuard Guard { get; } = new();

    public OutboxWebFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());

        await using (var connection = new NpgsqlConnection(PostgresConnectionString))
        {
            await connection.OpenAsync();
            await OutboxWriter.EnsureSchemaAsync(connection, ProbeSchema);
            await using var command = connection.CreateCommand();
            command.CommandText =
                $"""
                 CREATE TABLE IF NOT EXISTS "{ProbeSchema}".probe_item (
                   id uuid PRIMARY KEY
                 )
                 """;
            await command.ExecuteNonQueryAsync();
        }

        _consumerHost = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton(Sink);
                services.AddSingleton(Guard);
                services.AddMassTransit(bus =>
                {
                    bus.AddConsumer<OutboxRecordingConsumer>();
                    bus.UsingRabbitMq((context, configurator) =>
                    {
                        configurator.Host(RabbitMqConnectionString);
                        configurator.ReceiveEndpoint("govcloud-outbox-probe", endpoint =>
                        {
                            endpoint.ConfigureConsumer<OutboxRecordingConsumer>(context);
                        });
                    });
                });
            })
            .Build();
        await _consumerHost.StartAsync();

        Factory = new OutboxWebFactory(PostgresConnectionString, RabbitMqConnectionString);
        _ = Factory.CreateClient();
        await Task.Delay(TimeSpan.FromSeconds(2));
    }

    public async Task DisposeAsync()
    {
        Factory.Dispose();
        await _consumerHost.StopAsync();
        _consumerHost.Dispose();

        await using (var connection = new NpgsqlConnection(PostgresConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"DROP SCHEMA IF EXISTS \"{ProbeSchema}\" CASCADE";
            await command.ExecuteNonQueryAsync();
        }

        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _rabbitMq.DisposeAsync().AsTask());
    }
}

[CollectionDefinition(Name)]
public sealed class OutboxCollection : ICollectionFixture<OutboxFixture>
{
    public const string Name = "outbox-containers";
}

public sealed class OutboxWebFactory(string postgresConnectionString, string rabbitMqConnectionString)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        // UseSetting is available while Program registers services; in-memory collection alone can be too late.
        builder.UseSetting("ConnectionStrings:Primary", postgresConnectionString);
        builder.UseSetting("ConnectionStrings:RabbitMq", rabbitMqConnectionString);
        builder.UseSetting("Outbox:Enabled", "true");
        builder.UseSetting("Outbox:PollIntervalSeconds", "1");
        builder.UseSetting("Outbox:Schemas:0", OutboxFixture.ProbeSchema);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Primary"] = postgresConnectionString,
                ["ConnectionStrings:RabbitMq"] = rabbitMqConnectionString,
                ["Outbox:Enabled"] = "true",
                ["Outbox:PollIntervalSeconds"] = "1",
                ["Outbox:Schemas:0"] = OutboxFixture.ProbeSchema,
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, OutboxProbeStartupFilter>();
        });
    }
}

internal sealed class OutboxProbeStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.UseMiddleware<OutboxProbeMiddleware>();
            next(app);
        };
}

internal sealed class OutboxProbeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, IConfiguration configuration, IClock clock)
    {
        if (!HttpMethods.IsPost(http.Request.Method)
            || !string.Equals(http.Request.Path, "/_test/outbox", StringComparison.Ordinal))
        {
            await next(http);
            return;
        }

        var traceId = Activity.Current?.Id ?? http.TraceIdentifier;
        var connectionString = configuration.GetConnectionString("Primary")
            ?? throw new InvalidOperationException("Primary connection string missing.");

        var message = OutboxMessage.Create(
            "probe.saved",
            """{"source":"probe"}""",
            traceId,
            clock);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(http.RequestAborted);
        await using var transaction = await connection.BeginTransactionAsync(http.RequestAborted);

        await using (var insertProbe = connection.CreateCommand())
        {
            insertProbe.Transaction = transaction;
            insertProbe.CommandText =
                $"""INSERT INTO "{OutboxFixture.ProbeSchema}".probe_item (id) VALUES (@id)""";
            var id = insertProbe.CreateParameter();
            id.ParameterName = "id";
            id.Value = EntityId.New(clock);
            insertProbe.Parameters.Add(id);
            await insertProbe.ExecuteNonQueryAsync(http.RequestAborted);
        }

        await OutboxWriter.InsertAsync(
            transaction,
            OutboxFixture.ProbeSchema,
            message,
            http.RequestAborted);
        await transaction.CommitAsync(http.RequestAborted);

        http.Response.StatusCode = StatusCodes.Status200OK;
        http.Response.ContentType = "application/json";
        await http.Response.WriteAsJsonAsync(
            new OutboxProbeResponse(message.MessageId, traceId),
            http.RequestAborted);
    }
}

internal sealed record OutboxProbeResponse(Guid MessageId, string TraceId);
