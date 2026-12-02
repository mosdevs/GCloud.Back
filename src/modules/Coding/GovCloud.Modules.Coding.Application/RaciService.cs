using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Application;

public sealed class RaciService(
    IRaciStore store,
    IAuthorizationDecision decisions,
    IRaciRoleCatalog roles,
    IClock clock) : IRaciCandidateQuery
{
    public Task<Result<RaciMatrixView>> GetCandidatesAsync(
        RaciQueryContext context, Guid nodeId, string? decisionType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        return GetAsync(new CodingActorContext(context.Subject, context.RlsSession, context.ClientIp, context.TraceId),
            nodeId, decisionType, cancellationToken);
    }

    public async Task<Result<RaciMatrixView>> GetAsync(
        CodingActorContext actor,
        Guid nodeId,
        string? decisionType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!IsActiveHuman(actor))
        {
            return Result.Failure<RaciMatrixView>(CodingErrors.Unauthorized());
        }

        var decision = RaciMatrix.NormalizeDecisionType(decisionType);
        if (decision.IsFailure)
        {
            return Result.Failure<RaciMatrixView>(decision.Error);
        }

        var result = await store.ExecuteAsync(
            actor.RlsSession,
            nodeId,
            decision.Value,
            (node, level, matrix) =>
            {
                if (!CanAccess(actor, node, AuthorizationAction.View))
                {
                    return Result.Failure<RaciMatrix?>(CodingErrors.NodeNotFound());
                }

                return decision.Value.Length == 0 && !level.IsActivityLevel
                    ? Result.Failure<RaciMatrix?>(RaciErrors.ActivityRequired())
                    : Result.Success(matrix);
            },
            (node, matrix) => node.Classification == DataClassification.Confidential
                ? Audit(actor, node, matrix, AuditActions.ConfidentialView, [])
                : null,
            write: false,
            cancellationToken);

        return result.IsSuccess
            ? Result.Success(ToView(nodeId, decision.Value, result.Value))
            : Result.Failure<RaciMatrixView>(result.Error);
    }

    public async Task<Result<RaciMatrixView>> PutAsync(
        CodingActorContext actor,
        Guid nodeId,
        string? decisionType,
        RaciRoles command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(command);
        if (!IsActiveHuman(actor))
        {
            return Result.Failure<RaciMatrixView>(CodingErrors.Unauthorized());
        }

        var candidate = RaciMatrix.Create(clock, actor.Subject.UserAccountId, nodeId, decisionType,
            command.ResponsibleRoleCodes, command.AccountableRoleCodes, command.ConsultedRoleCodes, command.InformedRoleCodes);
        if (candidate.IsFailure)
        {
            return Result.Failure<RaciMatrixView>(candidate.Error);
        }

        var next = candidate.Value;
        var knownRoles = await roles.GetKnownCodesAsync(cancellationToken);
        AuditEventDraft? audit = null;
        var result = await store.ExecuteAsync(
            actor.RlsSession,
            nodeId,
            next.DecisionType,
            (node, level, matrix) =>
            {
                if (!CanAccess(actor, node, AuthorizationAction.View))
                {
                    return Result.Failure<RaciMatrix?>(CodingErrors.NodeNotFound());
                }

                if (!CanAccess(actor, node, AuthorizationAction.Approve))
                {
                    return Result.Failure<RaciMatrix?>(CodingErrors.Unauthorized());
                }

                if (!node.IsActive || !level.IsActive)
                {
                    return Result.Failure<RaciMatrix?>(RaciErrors.NodeInactive());
                }

                if (next.DecisionType.Length == 0 && !level.IsActivityLevel)
                {
                    return Result.Failure<RaciMatrix?>(RaciErrors.ActivityRequired());
                }

                if (next.ResponsibleRoleCodes.Concat(next.AccountableRoleCodes)
                    .Concat(next.ConsultedRoleCodes).Concat(next.InformedRoleCodes)
                    .Any(code => !knownRoles.Contains(code)))
                {
                    return Result.Failure<RaciMatrix?>(RaciErrors.RoleUnknown());
                }

                var confidential = node.Classification == DataClassification.Confidential;
                var changes = new[]
                {
                    RoleChange("responsible_roles", matrix?.ResponsibleRoleCodes, next.ResponsibleRoleCodes, confidential),
                    RoleChange("accountable_roles", matrix?.AccountableRoleCodes, next.AccountableRoleCodes, confidential),
                    RoleChange("consulted_roles", matrix?.ConsultedRoleCodes, next.ConsultedRoleCodes, confidential),
                    RoleChange("informed_roles", matrix?.InformedRoleCodes, next.InformedRoleCodes, confidential),
                };
                if (matrix is null)
                {
                    matrix = next;
                }
                else
                {
                    var replace = matrix.ReplaceRoles(next.ResponsibleRoleCodes, next.AccountableRoleCodes,
                        next.ConsultedRoleCodes, next.InformedRoleCodes);
                    if (replace.IsFailure)
                    {
                        return Result.Failure<RaciMatrix?>(replace.Error);
                    }
                }

                audit = Audit(actor, node, matrix, AuditActions.Change, changes);
                return Result.Success<RaciMatrix?>(matrix);
            },
            (_, _) => audit,
            write: true,
            cancellationToken);

        return result.IsSuccess
            ? Result.Success(ToView(nodeId, next.DecisionType, result.Value))
            : Result.Failure<RaciMatrixView>(result.Error);
    }

    private static bool IsActiveHuman(CodingActorContext actor) =>
        actor.Subject.IsActive && actor.Subject.Kind == AccountKindDto.Human
        && actor.Subject.UserAccountId != Guid.Empty && actor.Subject.UserAccountId == actor.RlsSession.UserId;

    private bool CanAccess(CodingActorContext actor, WbsNode node, AuthorizationAction action) =>
        !node.IsDeleted
        && DataClassification.TryParse(actor.RlsSession.MaxClassification, out var ceiling)
        && ClassifiedRecordAccess.IsVisible(node.Classification, ceiling)
        && decisions.Authorize(actor.Subject, action,
            new AuthorizationResource(AuthorizationResourceType.PlanProgress, node.Id,
                ProgramId: node.ProgramId, SubprojectId: node.SubprojectId, ClassificationCode: node.ClassificationCode)).IsAllowed;

    private static RaciMatrixView ToView(Guid nodeId, string decisionType, RaciMatrix? matrix) =>
        new(matrix?.Id, nodeId, decisionType,
            matrix?.ResponsibleRoleCodes.ToArray() ?? [], matrix?.AccountableRoleCodes.ToArray() ?? [],
            matrix?.ConsultedRoleCodes.ToArray() ?? [], matrix?.InformedRoleCodes.ToArray() ?? [],
            matrix is null || matrix.AccountableRoleCodes.Count == 0);

    private static AuditChangeField RoleChange(string name, IReadOnlyList<string>? before, IReadOnlyList<string> after, bool confidential) =>
        CodingAuditHelper.Field(name, before is null ? null : string.Join(',', before), string.Join(',', after), confidential);

    private static AuditEventDraft Audit(
        CodingActorContext actor,
        WbsNode node,
        RaciMatrix? matrix,
        string action,
        IReadOnlyList<AuditChangeField> changes) =>
        new(actor.Subject.UserAccountId, CodingAuditHelper.ResolveActiveRole(actor.Subject), action,
            "raci_matrix", matrix?.Id ?? node.Id, node.SubprojectId, node.ClassificationCode,
            actor.ClientIp, actor.TraceId, changes);
}
