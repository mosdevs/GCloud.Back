using System.Data;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class EfIdentityPolicyService(IdentityDbContext db, IClock clock, IAuditOutcomeRecorder audit,
    IIdentityScopeOwnershipQuery ownership) : IIdentityPolicyService
{
    private static Error Forbidden => new("identity.administration_forbidden", "اجازه مدیریت این نقش یا محدوده را ندارید.");
    private static Error Invalid => new("identity.policy_invalid", "تعریف نقش، سیاست یا محدوده معتبر نیست.");
    private static Error Conflict => new("identity.policy_conflict", "داده همزمان تغییر کرده یا تکراری است؛ دوباره دریافت کنید.");
    private static Error Missing => new("identity.policy_not_found", "نقش یا تخصیص پیدا نشد.");

    public async Task<Result<IReadOnlyList<ManagedRoleView>>> ListAsync(AuthorizationSubject? actor, Guid programId, CancellationToken cancellationToken)
    {
        if (!IdentityAdministration.IsAdministrator(actor, programId)) return Result.Failure<IReadOnlyList<ManagedRoleView>>(Forbidden);
        var roles = await db.RoleDefinitions.Where(r => r.OwnerProgramId == null || r.OwnerProgramId == programId)
            .OrderBy(r => r.BusinessCode).Take(200).ToArrayAsync(cancellationToken);
        var ids = roles.Select(r => r.Id).ToArray();
        var rules = await db.AuthorizationPolicies.Where(p => ids.Contains(p.RoleDefinitionId)).ToArrayAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ManagedRoleView>>(roles.Select(r => View(r, rules.Where(p => p.RoleDefinitionId == r.Id))).ToArray());
    }

    public async Task<Result<ManagedRoleView>> CreateAsync(AuthorizationSubject? actor, Guid programId, ManagedRoleInput input,
        string traceId, CancellationToken cancellationToken)
    {
        if (!IdentityAdministration.IsAdministrator(actor, programId)) return Result.Failure<ManagedRoleView>(Forbidden);
        if (input is null || !ValidCode(input.Code) || !ValidName(input.DisplayName) || !PolicyDelegation.RulesAllowed(input.Rules))
            return Result.Failure<ManagedRoleView>(Invalid);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var role = RoleDefinition.Create(clock, actor!.UserAccountId, input.Code, input.DisplayName,
            input.RequiresExplicitScope, input.RequiresExplicitScope ? [ScopeKind.Subproject] : [ScopeKind.Program]);
        if (role.IsFailure) return Result.Failure<ManagedRoleView>(role.Error);
        var ownershipSet = role.Value.SetOwnerProgram(programId);
        if (ownershipSet.IsFailure) return Result.Failure<ManagedRoleView>(ownershipSet.Error);
        db.RoleDefinitions.Add(role.Value);
        var rules = BuildRules(role.Value, input.Rules, actor.UserAccountId);
        db.AuthorizationPolicies.AddRange(rules);
        var committed = await SaveAsync(actor, role.Value.Id, "policy", null, PolicySummary(role.Value, rules), traceId, transaction, cancellationToken);
        return committed.IsFailure ? Result.Failure<ManagedRoleView>(committed.Error) : Result.Success(View(role.Value, rules));
    }

    public async Task<Result<ManagedRoleView>> UpdateAsync(AuthorizationSubject? actor, Guid programId, Guid roleId,
        ManagedRoleUpdate input, string traceId, CancellationToken cancellationToken)
    {
        if (!IdentityAdministration.IsAdministrator(actor, programId)) return Result.Failure<ManagedRoleView>(Forbidden);
        if (input is null || !ValidName(input.DisplayName) || !PolicyDelegation.RulesAllowed(input.Rules)) return Result.Failure<ManagedRoleView>(Invalid);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({roleId.ToString()}, 815))", cancellationToken);
        var role = await db.RoleDefinitions.AsTracking().SingleOrDefaultAsync(r => r.Id == roleId, cancellationToken);
        if (role is null) return Result.Failure<ManagedRoleView>(Missing);
        if (role.OwnerProgramId != programId || actor!.Assignments.Any(a => a.RoleDefinitionId == roleId)) return Result.Failure<ManagedRoleView>(Forbidden);
        if (role.Version != input.ExpectedVersion) return Result.Failure<ManagedRoleView>(Conflict);
        var old = await db.AuthorizationPolicies.AsTracking().Where(p => p.RoleDefinitionId == roleId).ToArrayAsync(cancellationToken);
        // Old rules remain as history. Live uniqueness is restricted to non-deleted rows.
        foreach (var rule in old) rule.SoftDelete(clock.UtcNow, actor.UserAccountId);
        await db.SaveChangesAsync(cancellationToken);
        var before = PolicySummary(role, old);
        role.RenameDisplay(input.DisplayName);
        role.Revise(input.IsActive);
        var rules = BuildRules(role, input.Rules, actor.UserAccountId);
        db.AuthorizationPolicies.AddRange(rules);
        var committed = await SaveAsync(actor, role.Id, "policy", before, PolicySummary(role, rules), traceId, transaction, cancellationToken);
        return committed.IsFailure ? Result.Failure<ManagedRoleView>(committed.Error) : Result.Success(View(role, rules));
    }

    public async Task<Result> AssignAsync(AuthorizationSubject? actor, Guid programId, Guid userId, ManagedAssignmentInput input,
        string traceId, CancellationToken cancellationToken)
    {
        if (!IdentityAdministration.IsAdministrator(actor, programId) || actor!.UserAccountId == userId) return Result.Failure(Forbidden);
        if (input is null || input.ScopeIds is not { Count: > 0 and <= 100 } || input.ScopeIds.Any(id => id == Guid.Empty)
            || !Enum.IsDefined(input.ScopeKind)) return Result.Failure(Invalid);
        foreach (var id in input.ScopeIds)
            if (!await ownership.BelongsToProgramAsync(programId, input.ScopeKind, id, cancellationToken)) return Result.Failure(Forbidden);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockAccountAsync(userId, cancellationToken);
        var target = await db.UserAccounts.AsTracking().Include(a => a.Assignments).SingleOrDefaultAsync(a => a.Id == userId, cancellationToken);
        var role = await db.RoleDefinitions.SingleOrDefaultAsync(r => r.Id == input.RoleId && r.IsActive, cancellationToken);
        if (target is null || role is null) return Result.Failure(Missing);
        if (target.Kind != AccountKind.Human || target.Status != AccountStatus.Active
            || target.Assignments.Any(a => PolicyDelegation.IsSpecialRole(a.RoleCode))
            || PolicyDelegation.IsSpecialRole(role.Code) || (role.OwnerProgramId.HasValue && role.OwnerProgramId != programId))
            return Result.Failure(Forbidden);
        if (!await TargetWithinProgramAsync(target, programId, actor.UserAccountId, cancellationToken)) return Result.Failure(Forbidden);

        if (input.StartsAt.HasValue || input.ExpiresAt.HasValue)
        {
            if (!input.StartsAt.HasValue || !input.ExpiresAt.HasValue || input.ExpectedAssignmentId.HasValue) return Result.Failure(Invalid);
            var extra = AdditionalAccessGrant.Create(clock, actor.UserAccountId, userId, role, (ScopeKind)(int)input.ScopeKind,
                input.ScopeIds, Instant.FromDateTimeOffset(input.StartsAt.Value), Instant.FromDateTimeOffset(input.ExpiresAt.Value), input.Reason ?? string.Empty);
            if (extra.IsFailure) return Result.Failure(extra.Error);
            db.AdditionalAccessGrants.Add(extra.Value);
        }
        else
        {
            var existing = target.Assignments.SingleOrDefault(a => a.RoleDefinitionId == role.Id && !a.IsDeleted);
            if (existing is null)
            {
                if (input.ExpectedAssignmentId.HasValue) return Result.Failure(Conflict);
                var result = target.AssignRole(clock, actor.UserAccountId, role, (ScopeKind)(int)input.ScopeKind, input.ScopeIds);
                if (result.IsFailure) return result;
            }
            else
            {
                if (input.ExpectedAssignmentId != existing.Id || input.ExpectedVersion != existing.Version) return Result.Failure(Conflict);
                var result = existing.ChangeScopes(role, (ScopeKind)(int)input.ScopeKind, input.ScopeIds);
                if (result.IsFailure) return result;
            }
        }
        return await SaveAsync(actor, userId, "assignment", null,
            $"{role.Code}:{input.ScopeKind}:{string.Join(',', input.ScopeIds.Order())}:{input.StartsAt:O}:{input.ExpiresAt:O}", traceId, transaction, cancellationToken);
    }

    public async Task<Result> RevokeAsync(AuthorizationSubject? actor, Guid programId, Guid userId, Guid assignmentId,
        bool temporary, string traceId, CancellationToken cancellationToken)
    {
        if (!IdentityAdministration.IsAdministrator(actor, programId) || actor!.UserAccountId == userId) return Result.Failure(Forbidden);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockAccountAsync(userId, cancellationToken);
        var target = await db.UserAccounts.AsTracking().Include(a => a.Assignments).SingleOrDefaultAsync(a => a.Id == userId, cancellationToken);
        if (target is null || !await TargetWithinProgramAsync(target, programId, actor.UserAccountId, cancellationToken)) return Result.Failure(Forbidden);
        string role;
        if (temporary)
        {
            var grant = await db.AdditionalAccessGrants.AsTracking().SingleOrDefaultAsync(g => g.Id == assignmentId && g.UserAccountId == userId, cancellationToken);
            if (grant is null) return Result.Failure(Missing);
            role = grant.RoleCode;
            if (PolicyDelegation.IsSpecialRole(role)) return Result.Failure(Forbidden);
            foreach (var scope in grant.ScopeIds)
                if (!await ownership.BelongsToProgramAsync(programId, (ScopeKindDto)(int)grant.ScopeKind, scope, cancellationToken)) return Result.Failure(Forbidden);
            grant.SoftDelete(clock.UtcNow, actor.UserAccountId);
        }
        else
        {
            var assignment = target.Assignments.SingleOrDefault(a => a.Id == assignmentId && !a.IsDeleted);
            if (assignment is null) return Result.Failure(Missing);
            role = assignment.RoleCode;
            if (PolicyDelegation.IsSpecialRole(role)) return Result.Failure(Forbidden);
            assignment.SoftDelete(clock.UtcNow, actor.UserAccountId);
        }
        return await SaveAsync(actor, userId, "assignment", role, null, traceId, transaction, cancellationToken);
    }

    private async Task<bool> TargetWithinProgramAsync(UserAccount target, Guid programId, Guid actor, CancellationToken ct)
    {
        var extra = await db.AdditionalAccessGrants.Where(g => g.UserAccountId == target.Id).ToArrayAsync(ct);
        var assignments = target.Assignments.Where(a => !a.IsDeleted).Select(UserAccountMapper.ToAssignmentView)
            .Concat(extra.Select(UserAccountMapper.ToAssignmentView)).ToArray();
        if (assignments.Length == 0 && target.CreatedBy != actor) return false;
        foreach (var assignment in assignments)
        {
            if (assignment.ScopeIds.Count == 0) return false;
            foreach (var scope in assignment.ScopeIds)
                if (!await ownership.BelongsToProgramAsync(programId, assignment.ScopeKind, scope, ct)) return false;
        }
        return true;
    }

    private Task LockAccountAsync(Guid id, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 814))", ct);

    private async Task<Result> SaveAsync(AuthorizationSubject actor, Guid id, string field, string? before, string? after,
        string traceId, IDbContextTransaction transaction, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            var outcome = await audit.AccessChangeAsync(new AuditEventDraft(actor.UserAccountId, WellKnownRoleCodes.SystemAdministrator,
                AuditActions.AccessChange, "identity.policy", id, null, "internal", null, traceId,
                [AuditChangeField.Value(field, before, after)]), transaction.GetDbTransaction(), ct);
            if (outcome.IsFailure) return Result.Failure(outcome.Error);
            await transaction.CommitAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return Result.Failure(Conflict); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" or "40001" }) { return Result.Failure(Conflict); }
        catch (Npgsql.PostgresException ex) when (ex.SqlState == "40001") { return Result.Failure(Conflict); }
    }

    private AuthorizationPolicyRule[] BuildRules(RoleDefinition role, IReadOnlyList<PolicyRuleInput> inputs, Guid actor) =>
        inputs.Select(r => AuthorizationPolicyRule.Create(clock, actor, role.Id, (int)r.ResourceType, (int)r.Action, r.RequiresOwnResult).Value).ToArray();

    private static ManagedRoleView View(RoleDefinition role, IEnumerable<AuthorizationPolicyRule> rules) =>
        new(role.Id, role.Code, role.DisplayName, role.OwnerProgramId, role.RequiresExplicitScope, role.IsActive, role.Version,
            rules.OrderBy(r => r.ResourceType).ThenBy(r => r.Action)
                .Select(r => new PolicyRuleInput((AuthorizationResourceType)r.ResourceType, (AuthorizationAction)r.Action, r.RequiresOwnResult)).ToArray());

    private static string PolicySummary(RoleDefinition role, IEnumerable<AuthorizationPolicyRule> rules) =>
        $"{role.Code}|{role.DisplayName}|{role.IsActive}|{role.OwnerProgramId}|{role.Version}|"
        + string.Join(',', rules.OrderBy(r => r.ResourceType).ThenBy(r => r.Action).Select(r => $"{r.ResourceType}:{r.Action}:{r.RequiresOwnResult}"));

    private static bool ValidCode(string? code) => code is { Length: > 0 and <= 100 }
        && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 200 && !name.Any(char.IsControl);
}
