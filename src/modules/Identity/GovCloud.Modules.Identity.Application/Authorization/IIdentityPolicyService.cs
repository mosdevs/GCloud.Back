using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application.Authorization;

public interface IIdentityPolicyService
{
    Task<Result<IReadOnlyList<ManagedRoleView>>> ListAsync(AuthorizationSubject? actor, Guid programId, CancellationToken cancellationToken);
    Task<Result<ManagedRoleView>> CreateAsync(AuthorizationSubject? actor, Guid programId, ManagedRoleInput input, string traceId, CancellationToken cancellationToken);
    Task<Result<ManagedRoleView>> UpdateAsync(AuthorizationSubject? actor, Guid programId, Guid roleId, ManagedRoleUpdate input, string traceId, CancellationToken cancellationToken);
    Task<Result> AssignAsync(AuthorizationSubject? actor, Guid programId, Guid userId, ManagedAssignmentInput input, string traceId, CancellationToken cancellationToken);
    Task<Result> RevokeAsync(AuthorizationSubject? actor, Guid programId, Guid userId, Guid assignmentId, bool temporary, string traceId, CancellationToken cancellationToken);
}
