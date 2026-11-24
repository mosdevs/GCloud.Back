using System.Collections.Concurrent;
using GovCloud.Modules.Identity.Application;

namespace GovCloud.Host.IntegrationTests.Authentication;

internal sealed class FakeLocalAccountBySubjectQuery : ILocalAccountBySubjectQuery
{
    private readonly ConcurrentDictionary<string, LocalAccountLookup> _accounts =
        new(StringComparer.Ordinal);

    private Exception? _throwOnFind;

    public void Set(string subject, LocalAccountLookup lookup) =>
        _accounts[subject] = lookup;

    public void ThrowOnceOnFind(Exception exception) =>
        _throwOnFind = exception;

    public Task<LocalAccountLookup> FindAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_throwOnFind is not null)
        {
            var exception = _throwOnFind;
            _throwOnFind = null;
            throw exception;
        }

        if (_accounts.TryGetValue(keycloakSubjectId, out var lookup))
        {
            return Task.FromResult(lookup);
        }

        return Task.FromResult(LocalAccountLookup.Missing());
    }
}
