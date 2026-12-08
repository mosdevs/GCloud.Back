using System.Data;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

internal sealed class EfCodingStore(
    CodingDbContext db,
    IAuditEventWriter auditWriter) : ICodingStore
{
    public async Task<IReadOnlyList<WbsLevelDefinition>> ListLevelsAsync(
        bool includeInactive,
        CancellationToken cancellationToken = default)
    {
        var query = db.WbsLevels.AsNoTracking();
        if (!includeInactive)
        {
            query = query.Where(level => level.IsActive);
        }

        return await query
            .OrderByDescending(level => level.IsSystemDefault)
            .ThenBy(level => level.CreatedAt)
            .ThenBy(level => level.BusinessCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<WbsLevelDefinition?> FindLevelByIdAsync(
        Guid levelId,
        CancellationToken cancellationToken = default) =>
        await db.WbsLevels
            .AsNoTracking()
            .SingleOrDefaultAsync(level => level.Id == levelId, cancellationToken);

    public async Task<Result<WbsLevelDefinition>> CommitCreateLevelAsync(
        WbsLevelDefinition level,
        Func<IReadOnlySet<Guid>, Result> validateParentLevels,
        AuditEventDraft auditDraft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(validateParentLevels);
        ArgumentNullException.ThrowIfNull(auditDraft);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var existingLevelIds = await LoadActiveLevelIdSetAsync(cancellationToken);
            var parentCheck = validateParentLevels(existingLevelIds);
            if (parentCheck.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsLevelDefinition>(parentCheck.Error);
            }

            db.WbsLevels.Add(level);
            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(auditDraft, transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsLevelDefinition>(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(level);
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            if (TryMapLevelDuplicate(exception, out var duplicate) || TryMapLevelReferenceViolation(exception, out duplicate))
            {
                return Result.Failure<WbsLevelDefinition>(duplicate);
            }

            throw;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result<WbsLevelDefinition>> CommitUpdateLevelAsync(
        Guid levelId,
        Func<WbsLevelDefinition, IReadOnlySet<Guid>, Result> update,
        Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var level = await db.WbsLevels
                .AsTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == levelId, cancellationToken);
            if (level is null)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsLevelDefinition>(CodingErrors.LevelNotFound());
            }

            var existingLevelIds = await LoadActiveLevelIdSetAsync(cancellationToken);
            var decision = update(level, existingLevelIds);
            if (decision.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsLevelDefinition>(decision.Error);
            }

            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(buildAudit(level), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsLevelDefinition>(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(level);
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            if (TryMapLevelDuplicate(exception, out var duplicate) || TryMapLevelReferenceViolation(exception, out duplicate))
            {
                return Result.Failure<WbsLevelDefinition>(duplicate);
            }

            throw;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result> CommitDeleteLevelAsync(
        Guid levelId,
        Func<WbsLevelDefinition, bool, Result> delete,
        Func<WbsLevelDefinition, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var level = await db.WbsLevels
                .AsTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == levelId, cancellationToken);
            if (level is null)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure(CodingErrors.LevelNotFound());
            }

            var inUse = await db.WbsNodes
                .IgnoreQueryFilters()
                .AnyAsync(node => node.LevelId == levelId && node.DeletedAt == null, cancellationToken);

            var decision = delete(level, inUse);
            if (decision.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return decision;
            }

            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(buildAudit(level), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (TryMapLevelReferenceViolation(exception, out _))
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            TryMapLevelReferenceViolation(exception, out var error);
            return Result.Failure(error);
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<WbsNode>> ListNodesAsync(
        RlsSessionContext rlsSession,
        Guid? subprojectId,
        Guid? parentId,
        bool includeInactive,
        CancellationToken cancellationToken = default,
        WbsNodeQuery? queryOptions = null)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        var options = queryOptions ?? new WbsNodeQuery();
        if (options.Validate().IsFailure)
        {
            throw new ArgumentException("Invalid bounded WBS query.", nameof(queryOptions));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            var query = db.WbsNodes.AsNoTracking();
            if (subprojectId.HasValue)
            {
                query = query.Where(node => node.SubprojectId == subprojectId.Value);
            }

            if (parentId.HasValue)
            {
                query = query.Where(node => node.ParentId == parentId.Value);
            }

            if (!includeInactive)
            {
                query = query.Where(node => node.IsActive);
            }

            var search = PersianTextNormalization.Normalize(options.Search?.Trim() ?? string.Empty);
            if (search.Length > 0)
            {
                query = query.Where(node => node.TitleNormalized.Contains(search) || node.BusinessCode.Contains(search));
            }

            if (!string.IsNullOrWhiteSpace(options.ProjectType))
            {
                var type = PersianTextNormalization.Normalize(options.ProjectType.Trim());
                query = query.Where(node => node.ProjectType == type);
            }

            if (!string.IsNullOrWhiteSpace(options.ExecutionStatus))
            {
                var status = PersianTextNormalization.Normalize(options.ExecutionStatus.Trim());
                query = query.Where(node => node.ExecutionStatus == status);
            }

            if (options.LevelId.HasValue)
            {
                query = query.Where(node => node.LevelId == options.LevelId.Value);
            }

            if (options.ResponsibleUnitId.HasValue)
            {
                query = query.Where(node => node.ResponsibleUnitId == options.ResponsibleUnitId.Value);
            }

            var ordered = (options.SortBy, options.Descending) switch
            {
                ("title", false) => query.OrderBy(node => node.TitleNormalized),
                ("title", true) => query.OrderByDescending(node => node.TitleNormalized),
                ("code", false) => query.OrderBy(node => node.BusinessCode),
                ("code", true) => query.OrderByDescending(node => node.BusinessCode),
                (_, true) => query.OrderByDescending(node => node.SortOrder),
                _ => query.OrderBy(node => node.SortOrder),
            };
            var rows = await ordered.ThenBy(node => node.Id)
                .Skip(options.Offset).Take(options.Limit)
                .ToListAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return rows;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result<WbsNode?>> FindNodeByIdAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, AuditEventDraft?> buildConfidentialViewAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        ArgumentNullException.ThrowIfNull(buildConfidentialViewAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            var node = await db.WbsNodes
                .AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == nodeId, cancellationToken);
            if (node is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return Result.Success<WbsNode?>(null);
            }

            var auditDraft = buildConfidentialViewAudit(node);
            if (auditDraft is not null)
            {
                var audit = await auditWriter.AppendAsync(auditDraft, transaction.GetDbTransaction(), cancellationToken);
                if (audit.IsFailure)
                {
                    await RollbackAndClearAsync(transaction, cancellationToken);
                    return Result.Failure<WbsNode?>(audit.Error);
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success<WbsNode?>(node);
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result<WbsNode>> CommitCreateNodeAsync(
        RlsSessionContext rlsSession,
        Guid levelId,
        Guid? parentId,
        Func<WbsLevelDefinition, WbsNode?, WbsLevelDefinition?, int, int, Result<WbsNode>> buildNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        ArgumentNullException.ThrowIfNull(buildNode);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            var level = await db.WbsLevels
                .AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == levelId, cancellationToken);
            if (level is null)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsNode>(CodingErrors.LevelNotFound());
            }

            WbsNode? parent = null;
            WbsLevelDefinition? parentLevel = null;
            var parentDepth = 0;

            if (parentId.HasValue)
            {
                if (parentId.Value == Guid.Empty)
                {
                    await RollbackAndClearAsync(transaction, cancellationToken);
                    return Result.Failure<WbsNode>(CodingErrors.ParentNodeNotFound());
                }

                parent = await LockNodeByIdAsync(parentId.Value, cancellationToken);
                if (parent is null)
                {
                    await RollbackAndClearAsync(transaction, cancellationToken);
                    return Result.Failure<WbsNode>(CodingErrors.ParentNodeNotFound());
                }

                parentLevel = await db.WbsLevels
                    .AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.Id == parent.LevelId, cancellationToken);
                if (parentLevel is null)
                {
                    await RollbackAndClearAsync(transaction, cancellationToken);
                    return Result.Failure<WbsNode>(CodingErrors.ParentLevelInvalid());
                }

                var depthResult = await ComputeDepthAsync(parent, cancellationToken);
                if (depthResult.IsFailure)
                {
                    await RollbackAndClearAsync(transaction, cancellationToken);
                    return Result.Failure<WbsNode>(depthResult.Error);
                }

                parentDepth = depthResult.Value;
            }

            var siblingCount = await db.WbsNodes
                .AsNoTracking()
                .CountAsync(node => node.ParentId == parentId, cancellationToken);

            var built = buildNode(level, parent, parentLevel, parentDepth, siblingCount);
            if (built.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return built;
            }

            var node = built.Value;
            db.WbsNodes.Add(node);
            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(buildAudit(node), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsNode>(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(node);
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            if (IsUniqueViolation(exception, "ux_wbs_node_parent_title"))
            {
                return Result.Failure<WbsNode>(CodingErrors.NodeDuplicateTitle());
            }

            if (IsUniqueViolation(exception, "ux_wbs_node_business_code"))
            {
                return Result.Failure<WbsNode>(CodingErrors.NodeDuplicateCode());
            }

            if (TryMapLevelReferenceViolation(exception, out var invalidLevel))
            {
                return Result.Failure<WbsNode>(invalidLevel);
            }

            if (TryMapLevelReferenceViolation(exception, out var unauthorized) || TryMapRlsViolation(exception, out unauthorized))
            {
                return Result.Failure<WbsNode>(unauthorized);
            }

            throw;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result<WbsNode>> CommitUpdateNodeAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, Result> updateNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        ArgumentNullException.ThrowIfNull(updateNode);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            var node = await LockNodeByIdAsync(nodeId, cancellationToken);
            if (node is null)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsNode>(CodingErrors.NodeNotFound());
            }

            var decision = updateNode(node);
            if (decision.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsNode>(decision.Error);
            }

            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(buildAudit(node), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure<WbsNode>(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(node);
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            if (IsUniqueViolation(exception, "ux_wbs_node_parent_title"))
            {
                return Result.Failure<WbsNode>(CodingErrors.NodeDuplicateTitle());
            }

            if (TryMapLevelReferenceViolation(exception, out var invalidReference))
            {
                return Result.Failure<WbsNode>(invalidReference);
            }

            if (TryMapRlsViolation(exception, out var unauthorized))
            {
                return Result.Failure<WbsNode>(unauthorized);
            }

            throw;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    public async Task<Result> CommitDeleteNodeAsync(
        RlsSessionContext rlsSession,
        Guid nodeId,
        Func<WbsNode, bool, Result> deleteNode,
        Func<WbsNode, AuditEventDraft> buildAudit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rlsSession);
        ArgumentNullException.ThrowIfNull(deleteNode);
        ArgumentNullException.ThrowIfNull(buildAudit);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await db.Database.ApplyRlsSessionAsync(rlsSession, cancellationToken);

            var node = await LockNodeByIdAsync(nodeId, cancellationToken);
            if (node is null)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure(CodingErrors.NodeNotFound());
            }

            var hasChildren = await db.WbsNodes
                .AsNoTracking()
                .AnyAsync(child => child.ParentId == nodeId, cancellationToken);

            var hasRaci = await db.RaciMatrices.AnyAsync(matrix => matrix.WbsNodeId == nodeId, cancellationToken);
            var decision = deleteNode(node, hasChildren || hasRaci);
            if (decision.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return decision;
            }

            await db.SaveChangesAsync(cancellationToken);

            var audit = await auditWriter.AppendAsync(buildAudit(node), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await RollbackAndClearAsync(transaction, cancellationToken);
                return Result.Failure(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            if (TryMapRlsViolation(exception, out var unauthorized))
            {
                return Result.Failure(unauthorized);
            }

            throw;
        }
        catch (Exception)
        {
            await RollbackAndClearAsync(transaction, cancellationToken);
            throw;
        }
    }

    private async Task<HashSet<Guid>> LoadActiveLevelIdSetAsync(CancellationToken cancellationToken)
    {
        var ids = await db.WbsLevels
            .AsNoTracking()
            .Select(level => level.Id)
            .ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    private async Task<WbsNode?> LockNodeByIdAsync(Guid nodeId, CancellationToken cancellationToken) =>
        await db.WbsNodes
            .FromSql(
                $"""
                 SELECT id, program_id, subproject_id, parent_id, level_id, responsible_unit_id, title, title_normalized,
                        description, objective, scope_description, project_type, execution_status,
                        weight, sort_order, classification_code, is_active,
                        business_code, created_at, created_by, deleted_at, deleted_by
                 FROM coding.wbs_node
                 WHERE id = {nodeId} AND deleted_at IS NULL
                 FOR UPDATE
                 """)
            .AsTracking()
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<Result<int>> ComputeDepthAsync(WbsNode leaf, CancellationToken cancellationToken)
    {
        var visited = new HashSet<Guid> { leaf.Id };
        var depth = 1;
        var currentParentId = leaf.ParentId;

        while (currentParentId.HasValue)
        {
            if (!visited.Add(currentParentId.Value))
            {
                return Result.Failure<int>(CodingErrors.TreeCycleDetected());
            }

            var nextParentId = await db.WbsNodes
                .AsNoTracking()
                .Where(node => node.Id == currentParentId.Value)
                .Select(node => (Guid?)node.ParentId)
                .SingleOrDefaultAsync(cancellationToken);

            depth++;
            currentParentId = nextParentId;
        }

        return Result.Success(depth);
    }

    private static bool TryMapLevelReferenceViolation(Exception exception, out Error error)
    {
        var reference = exception as PostgresException ?? exception.InnerException as PostgresException;
        if (reference?.ConstraintName == "ck_wbs_responsible_unit")
        {
            error = CodingErrors.ObsNotFound();
            return true;
        }
        foreach (var postgres in EnumeratePostgresExceptions(exception))
        {
            if (postgres.SqlState != PostgresErrorCodes.CheckViolation) continue;
            error = postgres.ConstraintName switch
            {
                "ck_wbs_level_in_use" => CodingErrors.LevelInUse(),
                "ck_wbs_parent_level" => CodingErrors.ParentLevelInvalid(),
                "ck_wbs_active_level" => CodingErrors.LevelInactive(),
                "ck_wbs_raci_in_use" => CodingErrors.NodeHasChildren(),
                _ => default,
            };
            if (!string.IsNullOrEmpty(error.Code)) return true;
        }
        error = default;
        return false;
    }
    private static bool TryMapLevelDuplicate(Exception exception, out Error duplicate)
    {
        if (IsUniqueViolation(exception, "ux_wbs_level_definition_business_code"))
        {
            duplicate = CodingErrors.LevelDuplicateCode();
            return true;
        }

        if (IsUniqueViolation(exception, "ux_wbs_level_definition_title_normalized"))
        {
            duplicate = CodingErrors.LevelDuplicateTitle();
            return true;
        }

        duplicate = default;
        return false;
    }

    private static bool TryMapRlsViolation(Exception exception, out Error error)
    {
        foreach (var postgres in EnumeratePostgresExceptions(exception))
        {
            if (postgres.SqlState == PostgresErrorCodes.InsufficientPrivilege)
            {
                error = CodingErrors.Unauthorized();
                return true;
            }
        }

        error = default;
        return false;
    }

    private static bool IsUniqueViolation(Exception exception, string constraintName)
    {
        foreach (var postgres in EnumeratePostgresExceptions(exception))
        {
            if (postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && string.Equals(postgres.ConstraintName, constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<PostgresException> EnumeratePostgresExceptions(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                yield return postgres;
            }
        }
    }

    private async Task RollbackAndClearAsync(IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        await transaction.RollbackAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

}
