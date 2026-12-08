using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using GovCloud.SharedKernel.Results;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ManagedPolicyPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Managed_mutation_commits_real_audit_rejects_stale_version_and_rolls_back_on_audit_failure()
    {
        var program = Guid.NewGuid();
        var actor = Admin(program);
        var code = "mutation-" + Guid.NewGuid().ToString("N");
        ManagedRoleView role;
        await using (var create = Context())
        {
            var result = await Service(create).CreateAsync(actor, program,
                new(code, "نقش اولیه", false, [new(AuthorizationResourceType.PlanProgress, AuthorizationAction.View)]), "policy-create", default);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : string.Empty);
            role = result.Value;
        }
        await using (var first = Context())
        {
            var result = await Service(first).UpdateAsync(actor, program, role.Id,
                new(role.Version, "نقش تازه", true, [new(AuthorizationResourceType.Document, AuthorizationAction.View)]), "policy-update", default);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : string.Empty);
            Assert.Equal(role.Version + 1, result.Value.Version);
        }
        await using (var stale = Context())
        {
            var result = await Service(stale).UpdateAsync(actor, program, role.Id,
                new(role.Version, "نام کهنه", true, [new(AuthorizationResourceType.Document, AuthorizationAction.View)]), "policy-stale", default);
            Assert.Equal("identity.policy_conflict", result.Error.Code);
        }
        var failedCode = "rollback-" + Guid.NewGuid().ToString("N");
        await using (var failing = Context())
        {
            var result = await Service(failing, new AuditOutcomeRecorder(new FailingWriter())).CreateAsync(actor, program,
                new(failedCode, "نباید ذخیره شود", false, [new(AuthorizationResourceType.Document, AuthorizationAction.View)]), "policy-rollback", default);
            Assert.True(result.IsFailure);
        }
        await using var verify = Context();
        Assert.False(await verify.RoleDefinitions.AnyAsync(r => r.BusinessCode == failedCode));
        Assert.Equal("نقش تازه", (await verify.RoleDefinitions.SingleAsync(r => r.Id == role.Id)).DisplayName);
        Assert.Equal(1, await verify.AuthorizationPolicies.CountAsync(p => p.RoleDefinitionId == role.Id));
        var auditCount = await verify.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM audit.events WHERE entity_id = {role.Id}").SingleAsync();
        Assert.Equal(2, auditCount);
    }

    [Fact]
    public async Task Fresh_lookup_uses_custom_policy_and_revocation_and_seed_never_restores_revoked_rows()
    {
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var program = Guid.NewGuid();
        var code = "managed-" + Guid.NewGuid().ToString("N");
        await using var db = Context();
        var role = RoleDefinition.Create(clock, actor, code, "نقش سفارشی", false, [ScopeKind.Program]).Value;
        role.SetOwnerProgram(program);
        var account = UserAccount.Register(clock, actor, "user-" + code, "kc-" + code, "کاربر").Value;
        account.AssignRole(clock, actor, role, ScopeKind.Program, [program]);
        var rule = AuthorizationPolicyRule.Create(clock, actor, role.Id, (int)AuthorizationResourceType.PlanProgress, (int)AuthorizationAction.View).Value;
        db.RoleDefinitions.Add(role);
        db.UserAccounts.Add(account);
        db.AuthorizationPolicies.Add(rule);
        await db.SaveChangesAsync();
        var resource = new AuthorizationResource(AuthorizationResourceType.PlanProgress, Guid.NewGuid(), program, Guid.NewGuid());

        var first = await Lookup(account.KeycloakSubjectId);
        Assert.NotNull(first.Account);
        Assert.False(first.Account.CanReadGlobalAudit);
        Assert.True(new AuthorizationDecisionService().Authorize(AuthorizationSubject.FromAccount(first.Account), AuthorizationAction.View, resource).IsAllowed);
        var oldId = role.Id;
        await db.AuthorizationPolicies.Where(p => p.Id == rule.Id).ExecuteDeleteAsync();
        await IdentityPolicySeeder.EnsureDefaultsAsync(db, clock);
        var second = await Lookup(account.KeycloakSubjectId);
        Assert.False(new AuthorizationDecisionService().Authorize(AuthorizationSubject.FromAccount(second.Account!), AuthorizationAction.View, resource).IsAllowed);
        Assert.Equal(oldId, (await db.RoleDefinitions.SingleAsync(r => r.Id == oldId)).Id);
        Assert.False(await db.AuthorizationPolicies.AnyAsync(p => p.RoleDefinitionId == oldId));
        // Simulate the separately authorized operational bootstrap, never a scoped management API.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.user_account SET can_read_global_audit = true WHERE id = {account.Id}");
        var privileged = await Lookup(account.KeycloakSubjectId);
        Assert.True(privileged.Account!.CanReadGlobalAudit);
        Assert.True(privileged.Account.MfaRequired);
    }

    [Fact]
    public async Task Inactive_role_removes_raci_catalog_and_policy_but_preserves_assignment_and_code()
    {
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var program = Guid.NewGuid();
        var code = "inactive-" + Guid.NewGuid().ToString("N");
        await using var db = Context();
        var role = RoleDefinition.Create(clock, actor, code, "نقش", false, [ScopeKind.Program]).Value;
        role.SetOwnerProgram(program);
        var account = UserAccount.Register(clock, actor, "u-" + code, "s-" + code, "کاربر").Value;
        account.AssignRole(clock, actor, role, ScopeKind.Program, [program]);
        db.AddRange(role, account, AuthorizationPolicyRule.Create(clock, actor, role.Id, 2, 3).Value);
        await db.SaveChangesAsync();
        Assert.Contains(code, await new RaciRoleCatalog(db).GetKnownCodesAsync());
        var lookup = await Lookup(account.KeycloakSubjectId);
        Assert.True(lookup.Account!.MfaRequired);
        role.Revise(false);
        await db.SaveChangesAsync();
        Assert.DoesNotContain(code, await new RaciRoleCatalog(db).GetKnownCodesAsync());
        var inactive = await Lookup(account.KeycloakSubjectId);
        Assert.Empty(inactive.Account!.PolicyGrants!);
        Assert.Equal(code, Assert.Single(inactive.Account.Roles).RoleCode);
    }

    private async Task<LocalAccountLookup> Lookup(string subject)
    {
        await using var db = Context();
        return await new LocalAccountBySubjectQuery(db, NullLogger<LocalAccountBySubjectQuery>.Instance).FindAsync(subject, default);
    }
    private IdentityDbContext Context() => new(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(fixture.ConnectionString).Options);

    private EfIdentityPolicyService Service(IdentityDbContext db, IAuditOutcomeRecorder? recorder = null) => new(db,
        new SystemClock(), recorder ?? new AuditOutcomeRecorder(new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock())), new ProgramOwnership());

    private static AuthorizationSubject Admin(Guid program) => new(Guid.NewGuid(), AccountKindDto.Human, true,
        [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator, false, ScopeKindDto.Program, [program], true)])
    {
        MfaSatisfied = true,
        PolicyGrants = [new(WellKnownRoleCodes.SystemAdministrator, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.ManageAccounts, false, false)],
    };
    private sealed class ProgramOwnership : IIdentityScopeOwnershipQuery
    {
        public Task<bool> BelongsToProgramAsync(Guid programId, ScopeKindDto kind, Guid scopeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(kind == ScopeKindDto.Program && programId == scopeId);
    }
    private sealed class FailingWriter : IAuditEventWriter
    {
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<AuditEventReceipt>(new Error("audit.injected_failure", "ثبت ممیزی شکست خورد.")));
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) => AppendAsync(draft, cancellationToken);
    }
}
