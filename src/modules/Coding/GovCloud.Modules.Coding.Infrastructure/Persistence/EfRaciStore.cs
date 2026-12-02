using System.Data;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public sealed class EfRaciStore(CodingDbContext db, IAuditEventWriter auditWriter) : IRaciStore
{
    public async Task<Result<RaciMatrix?>> ExecuteAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        string decisionType,
        Func<WbsNode, WbsLevelDefinition, RaciMatrix?, Result<RaciMatrix?>> operation,
        Func<WbsNode, RaciMatrix?, AuditEventDraft?> buildAudit,
        bool write,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            // The node lock covers the complete read/authorization/audit or replacement transaction.
            // It also serializes concurrent first writes without a process-wide lock.
            var query = write
                ? db.WbsNodes.FromSql($"SELECT * FROM coding.wbs_node WHERE id = {nodeId} FOR UPDATE")
                : db.WbsNodes.FromSql($"SELECT * FROM coding.wbs_node WHERE id = {nodeId} FOR SHARE");
            var node = await query.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (node is null)
            {
                await RollbackAsync(transaction);
                return Result.Failure<RaciMatrix?>(CodingErrors.NodeNotFound());
            }

            var level = await db.WbsLevels.SingleOrDefaultAsync(row => row.Id == node.LevelId, cancellationToken);
            if (level is null)
            {
                await RollbackAsync(transaction);
                return Result.Failure<RaciMatrix?>(CodingErrors.LevelNotFound());
            }

            var matrices = write ? db.RaciMatrices.AsTracking() : db.RaciMatrices.AsNoTracking();
            var current = await matrices.SingleOrDefaultAsync(
                row => row.WbsNodeId == nodeId && row.DecisionType == decisionType, cancellationToken);
            var result = operation(node, level, current);
            if (result.IsFailure)
            {
                await RollbackAsync(transaction);
                return result;
            }

            if (write)
            {
                var replacement = result.Value;
                if (replacement is null || replacement.WbsNodeId != nodeId || replacement.DecisionType != decisionType
                    || (current is not null && !ReferenceEquals(current, replacement)))
                {
                    throw new InvalidOperationException("RACI replacement must retain its node, decision and tracked identity.");
                }

                if (current is null)
                {
                    db.RaciMatrices.Add(replacement);
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            var draft = buildAudit(node, result.Value);
            if (draft is not null)
            {
                var appended = await auditWriter.AppendAsync(draft, transaction.GetDbTransaction(), cancellationToken);
                if (appended.IsFailure)
                {
                    await RollbackAsync(transaction);
                    return Result.Failure<RaciMatrix?>(appended.Error);
                }
            }
            else if (write)
            {
                throw new InvalidOperationException("RACI writes require an audit event.");
            }

            await transaction.CommitAsync(cancellationToken);
            if (write && result.Value is not null)
            {
                // A later operation on this scope must reload the last committed roles,
                // including changes made through another connection.
                db.Entry(result.Value).State = EntityState.Detached;
            }

            return result;
        }
        catch
        {
            await RollbackAsync(transaction);
            throw;
        }
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
