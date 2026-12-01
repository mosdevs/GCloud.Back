using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;

namespace GovCloud.Host;

/// <summary>
/// PostgreSQL readiness for <c>/health/ready</c>.
/// A missing or unusable connection string is Unhealthy.
/// The HTTP description is fixed Persian text. Exception messages can contain the server address or SQL,
/// so they are logged and kept off the response.
/// </summary>
internal sealed class PostgresReadinessCheck : IHealthCheck
{
    internal const string UnavailableDescription = "اتصال به پایگاه داده PostgreSQL برقرار نشد.";

    private readonly IConfiguration _configuration;
    private readonly ILogger<PostgresReadinessCheck> _logger;

    public PostgresReadinessCheck(IConfiguration configuration, ILogger<PostgresReadinessCheck> logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = _configuration.GetConnectionString(ReadinessConnectionStringNames.Primary);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _logger.LogWarning("PostgreSQL readiness check has no connection string.");
            return HealthCheckResult.Unhealthy("رشته اتصال پایگاه داده تنظیم نشده است.");
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timeout = 3,
                CommandTimeout = 3,
            };

            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is null)
            {
                _logger.LogWarning("PostgreSQL readiness check returned no row.");
                return HealthCheckResult.Unhealthy("پایگاه داده PostgreSQL پاسخ نداد.");
            }

            return HealthCheckResult.Healthy("پایگاه داده PostgreSQL آماده است.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "PostgreSQL readiness check failed.");
            return HealthCheckResult.Unhealthy(UnavailableDescription);
        }
    }
}

/// <summary>
/// RabbitMQ readiness for <c>/health/ready</c>.
/// A missing, blank, or non-amqp connection string is Unhealthy.
/// The HTTP description is fixed Persian text. The URI is not written to the response or to the log message,
/// because it carries the password.
/// </summary>
internal sealed class RabbitMqReadinessCheck : IHealthCheck
{
    internal const string UnavailableDescription = "اتصال به صف RabbitMQ برقرار نشد.";

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);

    private readonly IConfiguration _configuration;
    private readonly ILogger<RabbitMqReadinessCheck> _logger;

    public RabbitMqReadinessCheck(IConfiguration configuration, ILogger<RabbitMqReadinessCheck> logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = _configuration.GetConnectionString(ReadinessConnectionStringNames.RabbitMq);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _logger.LogWarning("RabbitMQ readiness check has no connection string.");
            return HealthCheckResult.Unhealthy("رشته اتصال صف تنظیم نشده است.");
        }

        if (!Uri.TryCreate(connectionString, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != "amqp" && endpoint.Scheme != "amqps"))
        {
            _logger.LogWarning("RabbitMQ readiness check connection string is not an amqp or amqps URI.");
            return HealthCheckResult.Unhealthy("رشته اتصال صف معتبر نیست.");
        }

        try
        {
            var factory = new ConnectionFactory
            {
                Uri = endpoint,
                AutomaticRecoveryEnabled = false,
                RequestedConnectionTimeout = ConnectTimeout,
                ClientProvidedName = "govcloud-host-ready",
            };

            await using var connection = await factory.CreateConnectionAsync(cancellationToken);
            if (!connection.IsOpen)
            {
                _logger.LogWarning("RabbitMQ readiness check connection was not open.");
                return HealthCheckResult.Unhealthy(UnavailableDescription);
            }

            return HealthCheckResult.Healthy("صف RabbitMQ آماده است.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "RabbitMQ readiness check failed.");
            return HealthCheckResult.Unhealthy(UnavailableDescription);
        }
    }
}

internal static class ReadinessConnectionStringNames
{
    internal const string Primary = "Primary";
    internal const string RabbitMq = "RabbitMq";
}
