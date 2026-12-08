using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Coding.Application;

public sealed class WbsNodeService(
    ICodingStore store,
    IAuthorizationDecision decisions,
    IClock clock,
    IOptions<CodingTreeOptions> treeOptions) : IWbsNodeService
{
    private readonly CodingTreeOptions _options = treeOptions.Value;

    public async Task<Result<IReadOnlyList<WbsNodeView>>> ListAsync(
        CodingActorContext actor,
        Guid? subprojectId = null,
        Guid? parentId = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default,
        WbsNodeQuery? queryOptions = null)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!actor.Subject.IsActive || actor.Subject.UserAccountId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<WbsNodeView>>(CodingErrors.Unauthorized());
        }

        if (!DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling))
        {
            ceiling = DataClassification.Normal;
        }

        var query = queryOptions ?? new WbsNodeQuery();
        var validation = query.Validate();
        if (validation.IsFailure)
        {
            return Result.Failure<IReadOnlyList<WbsNodeView>>(validation.Error);
        }

        var nodes = await store.ListNodesAsync(
            actor.RlsSession,
            subprojectId,
            parentId,
            includeInactive,
            cancellationToken,
            query);

        var visible = new List<WbsNodeView>(nodes.Count);
        foreach (var node in nodes)
        {
            if (!CanAccessNode(actor.Subject, AuthorizationAction.View, node, ceiling))
            {
                continue;
            }

            visible.Add(CodingMappers.ToView(node));
        }

        return Result.Success<IReadOnlyList<WbsNodeView>>(visible);
    }

    public async Task<Result<WbsNodeView>> GetByIdAsync(
        CodingActorContext actor,
        Guid nodeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!actor.Subject.IsActive || actor.Subject.UserAccountId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.Unauthorized());
        }

        if (nodeId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.NodeNotFound());
        }

        if (!DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling))
        {
            ceiling = DataClassification.Normal;
        }

        var found = await store.FindNodeByIdAsync(
            actor.RlsSession,
            nodeId,
            node =>
            {
                if (!CanAccessNode(actor.Subject, AuthorizationAction.View, node, ceiling))
                {
                    return null;
                }

                return node.Classification == DataClassification.Confidential
                    ? CodingAuditHelper.CreateNodeConfidentialViewDraft(actor, node)
                    : null;
            },
            cancellationToken);

        if (found.IsFailure)
        {
            return Result.Failure<WbsNodeView>(found.Error);
        }

        var node = found.Value;
        if (node is null || !CanAccessNode(actor.Subject, AuthorizationAction.View, node, ceiling))
        {
            return Result.Failure<WbsNodeView>(CodingErrors.NodeNotFound());
        }

        return Result.Success(CodingMappers.ToView(node));
    }

    public async Task<Result<WbsNodeView>> CreateAsync(
        CodingActorContext actor,
        CreateWbsNodeCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(command);

        if (command.ResponsibleUnitId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.ResponsibleUnitRequired());
        }

        if (!actor.Subject.IsActive || actor.Subject.UserAccountId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.Unauthorized());
        }

        if (command.LevelId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.LevelNotFound());
        }

        if (!DataClassification.TryParse(command.ClassificationCode, out var classification))
        {
            return Result.Failure<WbsNodeView>(CodingErrors.NodeClassificationInvalid());
        }

        if (!DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling)
            || !ClassifiedRecordAccess.IsVisible(classification, ceiling))
        {
            return Result.Failure<WbsNodeView>(CodingErrors.Unauthorized());
        }

        var committed = await store.CommitCreateNodeAsync(
            actor.RlsSession,
            command.LevelId,
            command.ParentId,
            (level, parent, parentLevel, parentDepth, siblingCount) =>
            {
                var nextDepth = parent is null ? 1 : parentDepth + 1;
                if (nextDepth > _options.MaxTreeDepth)
                {
                    return Result.Failure<WbsNode>(CodingErrors.TreeDepthExceeded(_options.MaxTreeDepth));
                }

                if (siblingCount >= _options.MaxChildrenPerNode)
                {
                    return Result.Failure<WbsNode>(
                        CodingErrors.TreeChildrenLimitExceeded(_options.MaxChildrenPerNode));
                }

                var created = WbsNode.Create(
                    clock,
                    actor.Subject.UserAccountId,
                    command.BusinessCode,
                    level,
                    parent,
                    parentLevel,
                    command.ProgramId,
                    command.SubprojectId,
                    command.Title,
                    command.Weight,
                    command.SortOrder,
                    classification,
                    command.ResponsibleUnitId,
                    command.Description,
                    command.Objective,
                    command.ScopeDescription,
                    command.ProjectType,
                    command.ExecutionStatus);
                if (created.IsFailure)
                {
                    return created;
                }

                var candidate = created.Value;
                if (!CanAccessNode(actor.Subject, AuthorizationAction.Register, candidate, ceiling))
                {
                    return Result.Failure<WbsNode>(CodingErrors.Unauthorized());
                }

                return Result.Success(candidate);
            },
            node =>
            {
                var isConfidential = node.Classification == DataClassification.Confidential;
                return CodingAuditHelper.CreateNodeChangeDraft(
                    actor,
                    node,
                    [
                        CodingAuditHelper.Field("business_code", null, node.BusinessCode, isConfidential),
                        CodingAuditHelper.Field("title", null, node.Title, isConfidential),
                        CodingAuditHelper.Field("description", null, node.Description, isConfidential),
                        CodingAuditHelper.Field("objective", null, node.Objective, isConfidential),
                        CodingAuditHelper.Field("scope_description", null, node.ScopeDescription, isConfidential),
                        CodingAuditHelper.Field("project_type", null, node.ProjectType, isConfidential),
                        CodingAuditHelper.Field("execution_status", null, node.ExecutionStatus, isConfidential),
                        CodingAuditHelper.Field("responsible_unit_id", null, node.ResponsibleUnitId.ToString("D"), isConfidential),
                        CodingAuditHelper.Field(
                            "weight",
                            null,
                            CodingAuditHelper.FormatDecimal(node.Weight),
                            isConfidential),
                    ]);
            },
            cancellationToken);

        return committed.IsSuccess
            ? Result.Success(CodingMappers.ToView(committed.Value))
            : Result.Failure<WbsNodeView>(committed.Error);
    }

    public async Task<Result<WbsNodeView>> UpdateAsync(
        CodingActorContext actor,
        UpdateWbsNodeCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(command);

        if (command.ResponsibleUnitId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.ResponsibleUnitRequired());
        }

        if (!actor.Subject.IsActive || actor.Subject.UserAccountId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.Unauthorized());
        }

        if (command.NodeId == Guid.Empty)
        {
            return Result.Failure<WbsNodeView>(CodingErrors.NodeNotFound());
        }

        if (!DataClassification.TryParse(command.ClassificationCode, out var nextClassification))
        {
            return Result.Failure<WbsNodeView>(CodingErrors.NodeClassificationInvalid());
        }

        if (!DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling)
            || !ClassifiedRecordAccess.IsVisible(nextClassification, ceiling))
        {
            return Result.Failure<WbsNodeView>(CodingErrors.Unauthorized());
        }

        var changes = new List<AuditChangeField>();
        var committed = await store.CommitUpdateNodeAsync(
            actor.RlsSession,
            command.NodeId,
            node =>
            {
                if (!CanAccessNode(actor.Subject, AuthorizationAction.Register, node, ceiling))
                {
                    return Result.Failure(CodingErrors.Unauthorized());
                }

                var beforeMetadata = new[] { node.Description, node.Objective, node.ScopeDescription, node.ProjectType, node.ExecutionStatus };
                var beforeResponsible = node.ResponsibleUnitId;
                var beforeTitle = node.Title;
                var beforeWeight = node.Weight;
                var beforeSortOrder = node.SortOrder;
                var beforeClassification = node.ClassificationCode;
                var beforeActive = node.IsActive;

                var updated = node.UpdateDetails(
                    command.Title,
                    command.Weight,
                    command.SortOrder,
                    nextClassification,
                    command.IsActive,
                    command.ResponsibleUnitId,
                    command.Description,
                    command.Objective,
                    command.ScopeDescription,
                    command.ProjectType,
                    command.ExecutionStatus);
                if (updated.IsFailure)
                {
                    return updated;
                }

                var confidential = beforeClassification == DataClassification.ConfidentialCode
                    || node.Classification == DataClassification.Confidential;

                changes.Clear();
                var nextMetadata = new[] { node.Description, node.Objective, node.ScopeDescription, node.ProjectType, node.ExecutionStatus };
                var metadataKeys = new[] { "description", "objective", "scope_description", "project_type", "execution_status" };
                for (var index = 0; index < metadataKeys.Length; index++)
                {
                    if (!string.Equals(beforeMetadata[index], nextMetadata[index], StringComparison.Ordinal))
                    {
                        changes.Add(CodingAuditHelper.Field(metadataKeys[index], beforeMetadata[index], nextMetadata[index], confidential));
                    }
                }
                if (beforeResponsible != node.ResponsibleUnitId)
                {
                    changes.Add(CodingAuditHelper.Field("responsible_unit_id", beforeResponsible.ToString("D"), node.ResponsibleUnitId.ToString("D"), confidential));
                }
                if (!string.Equals(beforeTitle, node.Title, StringComparison.Ordinal))
                {
                    changes.Add(CodingAuditHelper.Field("title", beforeTitle, node.Title, confidential));
                }

                if (beforeWeight != node.Weight)
                {
                    changes.Add(
                        CodingAuditHelper.Field(
                            "weight",
                            CodingAuditHelper.FormatDecimal(beforeWeight),
                            CodingAuditHelper.FormatDecimal(node.Weight),
                            confidential));
                }

                if (beforeSortOrder != node.SortOrder)
                {
                    changes.Add(
                        CodingAuditHelper.Field(
                            "sort_order",
                            CodingAuditHelper.FormatInt(beforeSortOrder),
                            CodingAuditHelper.FormatInt(node.SortOrder),
                            confidential));
                }

                if (!string.Equals(beforeClassification, node.ClassificationCode, StringComparison.Ordinal))
                {
                    changes.Add(
                        CodingAuditHelper.Field(
                            "classification_code",
                            beforeClassification,
                            node.ClassificationCode,
                            confidential));
                }

                if (beforeActive != node.IsActive)
                {
                    changes.Add(
                        CodingAuditHelper.Field(
                            "is_active",
                            CodingAuditHelper.FormatBool(beforeActive),
                            CodingAuditHelper.FormatBool(node.IsActive),
                            confidential));
                }

                return Result.Success();
            },
            node => CodingAuditHelper.CreateNodeChangeDraft(actor, node, changes),
            cancellationToken);

        return committed.IsSuccess
            ? Result.Success(CodingMappers.ToView(committed.Value))
            : Result.Failure<WbsNodeView>(committed.Error);
    }

    public async Task<Result> DeleteAsync(
        CodingActorContext actor,
        Guid nodeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!actor.Subject.IsActive || actor.Subject.UserAccountId == Guid.Empty)
        {
            return Result.Failure(CodingErrors.Unauthorized());
        }

        if (nodeId == Guid.Empty)
        {
            return Result.Failure(CodingErrors.NodeNotFound());
        }

        if (!DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling))
        {
            ceiling = DataClassification.Normal;
        }

        return await store.CommitDeleteNodeAsync(
            actor.RlsSession,
            nodeId,
            (node, hasChildren) =>
            {
                if (!CanAccessNode(actor.Subject, AuthorizationAction.Register, node, ceiling))
                {
                    return Result.Failure(CodingErrors.Unauthorized());
                }

                if (hasChildren)
                {
                    return Result.Failure(CodingErrors.NodeHasChildren());
                }

                return node.SoftDelete(clock.UtcNow, actor.Subject.UserAccountId);
            },
            node => CodingAuditHelper.CreateNodeChangeDraft(
                actor,
                node,
                [
                    CodingAuditHelper.Field(
                        "deleted",
                        "false",
                        "true",
                        node.Classification == DataClassification.Confidential),
                ]),
            cancellationToken);
    }

    private bool CanAccessNode(
        AuthorizationSubject subject,
        AuthorizationAction action,
        WbsNode node,
        DataClassification ceiling)
    {
        if (!ClassifiedRecordAccess.IsVisible(node.Classification, ceiling))
        {
            return false;
        }

        var resource = new AuthorizationResource(
            AuthorizationResourceType.PlanProgress,
            node.Id,
            ProgramId: node.ProgramId,
            SubprojectId: node.SubprojectId,
            ClassificationCode: node.ClassificationCode);

        return decisions.Authorize(subject, action, resource).IsAllowed;
    }
}
