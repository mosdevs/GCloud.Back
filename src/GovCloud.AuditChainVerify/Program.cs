using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

if (!AuditChainVerificationCommand.TryParseRange(args, out var from, out var toInclusive, out var usageError))
{
    await Console.Error.WriteLineAsync(usageError);
    return AuditChainVerificationCommand.UsageExitCode;
}

var connectionString = configuration.GetConnectionString("Primary");
if (string.IsNullOrWhiteSpace(connectionString))
{
    await Console.Error.WriteLineAsync("ConnectionStrings:Primary is required.");
    return AuditChainVerificationCommand.UsageExitCode;
}

try
{
    var store = new NpgsqlAuditEventStore(connectionString);
    var links = await store.ReadChainAsync(from, toInclusive);
    var result = AuditChainVerificationCommand.VerifyRange(links, from, toInclusive);
    if (result.IsFailure)
    {
        await Console.Error.WriteLineAsync(result.Error.Code);
        return AuditChainVerificationCommand.VerificationFailedExitCode;
    }

    await Console.Out.WriteLineAsync("OK");
    return AuditChainVerificationCommand.SuccessExitCode;
}
catch (Exception exception) when (exception is Npgsql.NpgsqlException
    or InvalidOperationException
    or TimeoutException
    or IOException
    or ArgumentOutOfRangeException)
{
    // Do not print the exception: Npgsql messages can echo the connection target.
    await Console.Error.WriteLineAsync("audit.verify_failed");
    return AuditChainVerificationCommand.UsageExitCode;
}
