using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.DirectorySync;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Tests;

public sealed class DirectorySyncPortTests
{
    [Fact]
    public async Task No_op_succeeds_without_inventing_users()
    {
        var sync = new NoOpDirectorySync(new CaptureLogger<NoOpDirectorySync>());

        var result = await sync.SyncInternalUsersAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Unimplemented_adapter_fail_closes_when_ldap_flag_on()
    {
        var logger = new CaptureLogger<UnimplementedDirectorySync>();
        var sync = new UnimplementedDirectorySync(logger);

        var result = await sync.SyncInternalUsersAsync(CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.DirectorySyncUnavailableCode, result.Error.Code);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    private sealed class CaptureLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
