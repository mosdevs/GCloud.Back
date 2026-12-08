using System.Collections.Concurrent;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;

namespace GovCloud.Host.IntegrationTests.Authentication;

internal sealed class FakeLocalAccountBySubjectQuery : ILocalAccountBySubjectQuery
{
    private readonly ConcurrentDictionary<string, LocalAccountLookup> _accounts =
        new(StringComparer.Ordinal);

    private Exception? _throwOnFind;

    public void Set(string subject, LocalAccountLookup lookup) =>
        _accounts[subject] = lookup.Account is null || lookup.Account.PolicyGrants is not null ? lookup
            : LocalAccountLookup.Active(lookup.Account with
            {
                PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(),
            });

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
