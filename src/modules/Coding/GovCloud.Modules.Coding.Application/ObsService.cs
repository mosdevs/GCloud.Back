using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Coding.Application;

public sealed class ObsService(
    IObsStore store,
    IWbsLevelService levels,
    IAuthorizationDecision decisions,
    IClock clock,
    IOptions<CodingTreeOptions> options)
{
    public async Task<Result<IReadOnlyList<ObsUnitView>>> ListAsync(CodingActorContext actor, bool includeInactive, CancellationToken cancellationToken = default)
    {
        var access = await levels.ListAsync(actor, cancellationToken: cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<IReadOnlyList<ObsUnitView>>(access.Error);
        }

        var units = await store.ListAsync(cancellationToken);
        return units.IsSuccess
            ? Result.Success<IReadOnlyList<ObsUnitView>>(units.Value.Where(unit => includeInactive || unit.IsActive).Select(View).ToArray())
            : Result.Failure<IReadOnlyList<ObsUnitView>>(units.Error);
    }

    public Task<Result<ObsUnitView>> CreateAsync(CodingActorContext actor, string code, string title, Guid? parentId, CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, units =>
        {
            var depth = 1;
            var current = parentId;
            var visited = new HashSet<Guid>();
            while (current.HasValue)
            {
                if (!visited.Add(current.Value))
                {
                    return Result.Failure<ObsUnit>(CodingErrors.TreeCycleDetected());
                }

                var parent = units.SingleOrDefault(unit => unit.Id == current.Value && !unit.IsDeleted && unit.IsActive);
                if (parent is null)
                {
                    return Result.Failure<ObsUnit>(CodingErrors.ObsNotFound());
                }

                current = parent.ParentId;
                depth++;
            }

            if (depth > options.Value.MaxTreeDepth)
            {
                return Result.Failure<ObsUnit>(CodingErrors.TreeDepthExceeded(options.Value.MaxTreeDepth));
            }

            if (units.Count(unit => !unit.IsDeleted && unit.ParentId == parentId) >= options.Value.MaxChildrenPerNode)
            {
                return Result.Failure<ObsUnit>(CodingErrors.TreeChildrenLimitExceeded(options.Value.MaxChildrenPerNode));
            }

            return ObsUnit.Create(clock, actor.Subject.UserAccountId, code, title, parentId);
        }, "created", true, cancellationToken);

    public async Task<Result<ObsUnitView>> GetAsync(CodingActorContext actor, Guid id, CancellationToken cancellationToken = default)
    {
        var result = await ListAsync(actor, true, cancellationToken);
        if (result.IsFailure)
        {
            return Result.Failure<ObsUnitView>(result.Error);
        }

        var unit = result.Value.SingleOrDefault(unit => unit.Id == id);
        return unit is null ? Result.Failure<ObsUnitView>(CodingErrors.ObsNotFound()) : Result.Success(unit);
    }

    public Task<Result<ObsUnitView>> UpdateAsync(CodingActorContext actor, Guid id, string title, bool isActive, CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, units =>
        {
            var unit = units.SingleOrDefault(unit => unit.Id == id && !unit.IsDeleted);
            if (unit is null)
            {
                return Result.Failure<ObsUnit>(CodingErrors.ObsNotFound());
            }

            var result = unit.Update(title, isActive);
            return result.IsSuccess ? Result.Success(unit) : Result.Failure<ObsUnit>(result.Error);
        }, "updated", false, cancellationToken);

    public Task<Result<ObsUnitView>> DeleteAsync(CodingActorContext actor, Guid id, CancellationToken cancellationToken = default) =>
        ChangeAsync(actor, units =>
        {
            var unit = units.SingleOrDefault(unit => unit.Id == id && !unit.IsDeleted);
            if (unit is null)
            {
                return Result.Failure<ObsUnit>(CodingErrors.ObsNotFound());
            }

            var result = unit.SoftDelete(clock.UtcNow, actor.Subject.UserAccountId);
            return result.IsSuccess ? Result.Success(unit) : Result.Failure<ObsUnit>(result.Error);
        }, "deleted", false, cancellationToken);

    private async Task<Result<ObsUnitView>> ChangeAsync(CodingActorContext actor, Func<IReadOnlyList<ObsUnit>, Result<ObsUnit>> mutate, string operation, bool add, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var permitted = (actor.Subject.Assignments ?? []).Any(assignment =>
            assignment.ScopeKind == ScopeKindDto.Program && assignment.ScopeIds.Any(program => program != Guid.Empty &&
                decisions.Authorize(actor.Subject, AuthorizationAction.Register,
                    new AuthorizationResource(AuthorizationResourceType.UsersAndConfiguration, Guid.Empty, ProgramId: program)).IsAllowed));
        if (!permitted)
        {
            return Result.Failure<ObsUnitView>(CodingErrors.Unauthorized());
        }

        ObsUnitView? before = null;
        var result = await store.CommitAsync(units =>
        {
            var snapshots = units.ToDictionary(unit => unit.Id, View);
            var changed = mutate(units);
            if (changed.IsSuccess)
            {
                snapshots.TryGetValue(changed.Value.Id, out before);
            }

            return changed;
        }, unit => new AuditEventDraft(
            actor.Subject.UserAccountId, CodingAuditHelper.ResolveActiveRole(actor.Subject), AuditActions.Change,
            "obs_unit", unit.Id, null, "normal", actor.ClientIp, actor.TraceId,
            [AuditChangeField.Value("operation", null, operation), AuditChangeField.Value("code", before?.Code, unit.BusinessCode),
             AuditChangeField.Value("title", before?.Title, unit.Title),
             AuditChangeField.Value("is_active", before is null ? null : CodingAuditHelper.FormatBool(before.IsActive), CodingAuditHelper.FormatBool(unit.IsActive)),
             AuditChangeField.Value("parent_id", before?.ParentId?.ToString("D"), unit.ParentId?.ToString("D"))]), add, cancellationToken);
        return result.IsSuccess ? Result.Success(View(result.Value)) : Result.Failure<ObsUnitView>(result.Error);
    }

    private static ObsUnitView View(ObsUnit unit) => new(unit.Id, unit.BusinessCode, unit.Title, unit.ParentId, unit.IsActive);
}
