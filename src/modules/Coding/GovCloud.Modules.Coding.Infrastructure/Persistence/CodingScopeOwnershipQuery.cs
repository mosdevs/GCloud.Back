using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

/// <summary>
/// Resolves only ownership of a caller-authorized macroproject; never grants caller authority.
/// The application must first prove that programId belongs to the administrator's grant.
/// </summary>
internal sealed class CodingScopeOwnershipQuery(CodingDbContext db) : IIdentityScopeOwnershipQuery
{
    public async Task<bool> BelongsToProgramAsync(
        Guid programId, ScopeKindDto kind, Guid scopeId, CancellationToken cancellationToken = default)
    {
        if (programId == Guid.Empty || scopeId == Guid.Empty)
        {
            return false;
        }

        if (kind == ScopeKindDto.Program)
        {
            return programId == scopeId;
        }

        if (kind != ScopeKindDto.Subproject)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ApplyRlsSessionAsync(new RlsSessionContext(
            programId, [], DataClassification.NormalCode, allowedPrograms: [programId]), cancellationToken);
        var exists = await db.WbsNodes.AsNoTracking().AnyAsync(node =>
            node.ProgramId == programId && node.SubprojectId == scopeId
            && node.Id == scopeId && node.LevelId == WbsLevelCatalog.SubprojectLevelId
            && node.IsActive, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return exists;
    }
}
