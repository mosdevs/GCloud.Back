using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Application;

public sealed class WbsLevelService(
    ICodingStore store,
    IAuthorizationDecision decisions,
    IClock clock) : IWbsLevelService
{
    public async Task<Result<IReadOnlyList<WbsLevelView>>> ListAsync(
        CodingActorContext actor,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!CanViewLevels(actor.Subject))
        {
            return Result.Failure<IReadOnlyList<WbsLevelView>>(CodingErrors.Unauthorized());
        }

        var levels = await store.ListLevelsAsync(includeInactive, cancellationToken);
        return Result.Success<IReadOnlyList<WbsLevelView>>(levels.Select(CodingMappers.ToView).ToArray());
    }

    public async Task<Result<WbsLevelView>> GetByIdAsync(
        CodingActorContext actor,
        Guid levelId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!CanViewLevels(actor.Subject))
        {
            return Result.Failure<WbsLevelView>(CodingErrors.Unauthorized());
        }

        if (levelId == Guid.Empty)
        {
            return Result.Failure<WbsLevelView>(CodingErrors.LevelNotFound());
        }

        var level = await store.FindLevelByIdAsync(levelId, cancellationToken);
        if (level is null)
        {
            return Result.Failure<WbsLevelView>(CodingErrors.LevelNotFound());
        }

        return Result.Success(CodingMappers.ToView(level));
    }

    public async Task<Result<WbsLevelView>> CreateAsync(
        CodingActorContext actor,
        CreateWbsLevelCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(command);

        if (!CanManageLevels(actor.Subject))
        {
            return Result.Failure<WbsLevelView>(CodingErrors.Unauthorized());
        }

        var created = WbsLevelDefinition.Create(
            clock,
            actor.Subject.UserAccountId,
            command.Code,
            command.Title,
            command.AllowedParentLevelIds,
            command.AcceptsActivities);
        if (created.IsFailure)
        {
            return Result.Failure<WbsLevelView>(created.Error);
        }

        var level = created.Value;
        var auditDraft = CodingAuditHelper.CreateLevelChangeDraft(
            actor,
            level.Id,
            [
                AuditChangeField.Value("code", null, level.BusinessCode),
                AuditChangeField.Value("title", null, level.Title),
                AuditChangeField.Value("accepts_activities", null, CodingAuditHelper.FormatBool(level.AcceptsActivities)),
            ]);

        var committed = await store.CommitCreateLevelAsync(
            level,
            existingLevelIds => ValidateParentLevelsExist(level.AllowedParentLevelIds, existingLevelIds),
            auditDraft,
            cancellationToken);

        return committed.IsSuccess
            ? Result.Success(CodingMappers.ToView(committed.Value))
            : Result.Failure<WbsLevelView>(committed.Error);
    }

    public async Task<Result<WbsLevelView>> UpdateAsync(
        CodingActorContext actor,
        UpdateWbsLevelCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(command);

        if (!CanManageLevels(actor.Subject))
        {
            return Result.Failure<WbsLevelView>(CodingErrors.Unauthorized());
        }

        if (command.LevelId == Guid.Empty)
        {
            return Result.Failure<WbsLevelView>(CodingErrors.LevelNotFound());
        }

        var changes = new List<AuditChangeField>();
        var committed = await store.CommitUpdateLevelAsync(
            command.LevelId,
            (level, existingLevelIds) =>
            {
                var beforeTitle = level.Title;
                var beforeAccepts = level.AcceptsActivities;
                var beforeActive = level.IsActive;

                var updated = level.Update(
                    command.Title,
                    command.AllowedParentLevelIds,
                    command.AcceptsActivities,
                    command.IsActive);
                if (updated.IsFailure)
                {
                    return updated;
                }

                var parentCheck = ValidateParentLevelsExist(level.AllowedParentLevelIds, existingLevelIds);
                if (parentCheck.IsFailure)
                {
                    return parentCheck;
                }

                changes.Clear();
                if (!string.Equals(beforeTitle, level.Title, StringComparison.Ordinal))
                {
                    changes.Add(AuditChangeField.Value("title", beforeTitle, level.Title));
                }

                if (beforeAccepts != level.AcceptsActivities)
                {
                    changes.Add(
                        AuditChangeField.Value(
                            "accepts_activities",
                            CodingAuditHelper.FormatBool(beforeAccepts),
                            CodingAuditHelper.FormatBool(level.AcceptsActivities)));
                }

                if (beforeActive != level.IsActive)
                {
                    changes.Add(
                        AuditChangeField.Value(
                            "is_active",
                            CodingAuditHelper.FormatBool(beforeActive),
                            CodingAuditHelper.FormatBool(level.IsActive)));
                }

                return Result.Success();
            },
            level => CodingAuditHelper.CreateLevelChangeDraft(actor, level.Id, changes),
            cancellationToken);

        return committed.IsSuccess
            ? Result.Success(CodingMappers.ToView(committed.Value))
            : Result.Failure<WbsLevelView>(committed.Error);
    }

    public async Task<Result> DeleteAsync(
        CodingActorContext actor,
        Guid levelId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!CanManageLevels(actor.Subject))
        {
            return Result.Failure(CodingErrors.Unauthorized());
        }

        if (levelId == Guid.Empty)
        {
            return Result.Failure(CodingErrors.LevelNotFound());
        }

        return await store.CommitDeleteLevelAsync(
            levelId,
            (level, inUse) =>
            {
                if (level.IsSystemDefault)
                {
                    return Result.Failure(CodingErrors.LevelSystemProtected());
                }

                if (inUse)
                {
                    return Result.Failure(CodingErrors.LevelInUse());
                }

                return level.SoftDelete(clock.UtcNow, actor.Subject.UserAccountId);
            },
            level => CodingAuditHelper.CreateLevelChangeDraft(
                actor,
                level.Id,
                [AuditChangeField.Value("deleted", "false", "true")]),
            cancellationToken);
    }

    private bool CanManageLevels(AuthorizationSubject subject) =>
        AnyProgramScopeAllows(subject, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.Register);

    private bool CanViewLevels(AuthorizationSubject subject)
    {
        if (AnyProgramScopeAllows(subject, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.View))
        {
            return true;
        }

        foreach (var assignment in subject.Assignments ?? [])
        {
            if (assignment is null || assignment.ScopeIds is null || assignment.ScopeIds.Count == 0)
            {
                continue;
            }

            var scopeId = assignment.ScopeIds[0];
            if (scopeId == Guid.Empty)
            {
                continue;
            }

            var resource = assignment.ScopeKind switch
            {
                ScopeKindDto.Program => new AuthorizationResource(
                    AuthorizationResourceType.PlanProgress,
                    Guid.Empty,
                    ProgramId: scopeId),
                ScopeKindDto.Subproject => new AuthorizationResource(
                    AuthorizationResourceType.PlanProgress,
                    Guid.Empty,
                    SubprojectId: scopeId),
                ScopeKindDto.Contract => new AuthorizationResource(
                    AuthorizationResourceType.PlanProgress,
                    Guid.Empty,
                    ContractId: scopeId),
                _ => null,
            };

            if (resource is not null
                && decisions.Authorize(subject, AuthorizationAction.View, resource).IsAllowed)
            {
                return true;
            }
        }

        return false;
    }

    private bool AnyProgramScopeAllows(
        AuthorizationSubject subject,
        AuthorizationResourceType resourceType,
        AuthorizationAction action)
    {
        foreach (var assignment in subject.Assignments ?? [])
        {
            if (assignment is null
                || assignment.ScopeKind != ScopeKindDto.Program
                || assignment.ScopeIds is null)
            {
                continue;
            }

            foreach (var programId in assignment.ScopeIds)
            {
                if (programId == Guid.Empty)
                {
                    continue;
                }

                var resource = new AuthorizationResource(
                    resourceType,
                    Guid.Empty,
                    ProgramId: programId,
                    ClassificationCode: DataClassification.NormalCode);

                if (decisions.Authorize(subject, action, resource).IsAllowed)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Result ValidateParentLevelsExist(
        IReadOnlyList<Guid> allowedParentLevelIds,
        IReadOnlySet<Guid> existingLevelIds)
    {
        foreach (var parentId in allowedParentLevelIds)
        {
            if (!existingLevelIds.Contains(parentId))
            {
                return Result.Failure(CodingErrors.ParentLevelInvalid());
            }
        }

        return Result.Success();
    }
}
