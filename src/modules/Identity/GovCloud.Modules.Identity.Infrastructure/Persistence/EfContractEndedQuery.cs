using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class EfContractEndedQuery(IdentityDbContext db) : IContractEndedQuery
{
    public async Task<IReadOnlyList<Guid>> ListPendingInvitationIdsAsync(
        Guid contractId,
        CancellationToken cancellationToken)
    {
        return await db.ContractorInvitations
            .AsNoTracking()
            .Where(invitation =>
                invitation.ContractId == contractId
                && invitation.Status == InvitationStatus.Pending)
            .Select(invitation => invitation.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListContractorAccountIdsAsync(
        Guid contractId,
        CancellationToken cancellationToken)
    {
        // ScopeIds is ignored by EF; containment must use the uuid[] column.
        return await db.Database
            .SqlQuery<Guid>(
                $"""
                 SELECT DISTINCT ua.id AS "Value"
                 FROM identity.user_account ua
                 INNER JOIN identity.role_assignment ra
                     ON ra.user_account_id = ua.id
                     AND ra.deleted_at IS NULL
                 WHERE ua.deleted_at IS NULL
                   AND ua.kind = {nameof(AccountKind.Human)}
                   AND ra.role_code = {WellKnownRoleCodes.ContractorUser}
                   AND ra.scope_kind = {nameof(ScopeKind.Contract)}
                   AND ra.scope_ids @> ARRAY[{contractId}]::uuid[]
                 """)
            .ToListAsync(cancellationToken);
    }
}
