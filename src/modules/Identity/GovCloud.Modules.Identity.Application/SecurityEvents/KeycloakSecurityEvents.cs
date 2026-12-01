using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

public sealed record KeycloakSecurityEvent(string Id, string Type, Instant OccurredAt, string? Subject, string? ClientIp);

public sealed record KeycloakSecurityEventCursor(string Realm, long FromMilliseconds, long ToMilliseconds, int Offset);

public interface IKeycloakSecurityEventSource
{
    const int PageSize = 25;
    Task<IReadOnlyList<KeycloakSecurityEvent>> ReadAsync(KeycloakSecurityEventCursor cursor, CancellationToken cancellationToken);
}

public interface IKeycloakSecurityEventInbox
{
    Task<KeycloakSecurityEventCursor?> GetCursorAsync(Instant now, CancellationToken cancellationToken);
    Task<bool> CommitPageAsync(KeycloakSecurityEventCursor cursor, IReadOnlyList<KeycloakSecurityEvent> events, CancellationToken cancellationToken);
}

public sealed class KeycloakSecurityEventImporter(IKeycloakSecurityEventSource source, IKeycloakSecurityEventInbox inbox, IClock clock)
{
    public async Task ImportAsync(CancellationToken cancellationToken)
    {
        // Bounded work per pass; a durable page offset resumes larger backlogs on the next pass.
        for (var page = 0; page < 10; page++)
        {
            var cursor = await inbox.GetCursorAsync(clock.UtcNow, cancellationToken);
            if (cursor is null)
            {
                return;
            }

            var events = await source.ReadAsync(cursor, cancellationToken);
            if (events.Count > IKeycloakSecurityEventSource.PageSize)
            {
                throw new InvalidOperationException("Keycloak security event page exceeds its limit.");
            }

            if (!await inbox.CommitPageAsync(cursor, events, cancellationToken)
                || events.Count < IKeycloakSecurityEventSource.PageSize)
            {
                return;
            }
        }
    }
}
