using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Contracts;

/// <summary>Trusted server context; never bind this context from an HTTP request body.</summary>
public sealed record RaciQueryContext(
    AuthorizationSubject Subject,
    RlsSessionContext RlsSession,
    string? ClientIp,
    string? TraceId);

/// <summary>
/// Authorized candidate role lookup for Workflow. A result supplies routing candidates only;
/// Workflow must still enforce task permissions, effective assignments and separation of duties.
/// </summary>
public interface IRaciCandidateQuery
{
    Task<Result<RaciMatrixView>> GetCandidatesAsync(
        RaciQueryContext context,
        Guid nodeId,
        string? decisionType,
        CancellationToken cancellationToken = default);
}
