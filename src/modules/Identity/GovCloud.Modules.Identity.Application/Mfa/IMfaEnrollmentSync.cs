using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Applies the P055 MFA marker. Machine accounts never call Keycloak. When the admin client is
/// disabled, requiring MFA fails closed and clearing it is a no-op.
/// </summary>
public interface IMfaEnrollmentSync
{
    Task<Result> ApplyAsync(
        AccountKind kind,
        string keycloakSubjectId,
        bool mfaRequired,
        CancellationToken cancellationToken);
}
