using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ObsPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Organization_crud_enforces_permissions_parent_limits_duplicates_and_audit_rollback()
    {
        await fixture.ResetAuditChainAsync();
        await using var db = Context(fixture.AppConnectionString);
        var service = Service(db);
        var actor = Actor();
        var denied = await service.CreateAsync(Actor(WellKnownRoleCodes.ProjectControlPlanning), "DENIED", "واحد", null);
        Assert.Equal(CodingErrors.UnauthorizedCode, denied.Error.Code);
        var suffix = Guid.NewGuid().ToString("N");
        var root = await service.CreateAsync(actor, suffix, "ریشه", null);
        Assert.True(root.IsSuccess, root.IsFailure ? root.Error.ToString() : string.Empty);
        Assert.Equal("coding.obs_duplicate_code", (await service.CreateAsync(actor, suffix, "تکراری", null)).Error.Code);
        var child = await service.CreateAsync(actor, suffix + "C", "فرزند", root.Value.Id);
        Assert.True(child.IsSuccess);
        Assert.Equal("coding.obs_in_use", (await service.UpdateAsync(actor, root.Value.Id, "ریشه", false)).Error.Code);
        Assert.Equal("coding.obs_in_use", (await service.DeleteAsync(actor, root.Value.Id)).Error.Code);
        Assert.Equal("coding.obs_not_found", (await service.CreateAsync(actor, suffix + "BAD", "بدون والد", Guid.NewGuid())).Error.Code);
        var limited = Service(db, new CodingTreeOptions { MaxTreeDepth = 1 });
        Assert.Equal(CodingErrors.TreeDepthExceededCode, (await limited.CreateAsync(actor, suffix + "DEEP", "عمیق", root.Value.Id)).Error.Code);
        limited = Service(db, new CodingTreeOptions { MaxChildrenPerNode = 1 });
        Assert.Equal(CodingErrors.TreeChildrenLimitExceededCode, (await limited.CreateAsync(actor, suffix + "MANY", "زیاد", root.Value.Id)).Error.Code);
        Assert.True((await service.UpdateAsync(actor, child.Value.Id, "عنوان جدید", false)).IsSuccess);
        Assert.DoesNotContain((await service.ListAsync(actor, false)).Value, unit => unit.Id == child.Value.Id);
        Assert.Contains((await service.ListAsync(actor, true)).Value, unit => unit.Id == child.Value.Id);
        Assert.True((await service.DeleteAsync(actor, child.Value.Id)).IsSuccess);
        Assert.True((await service.DeleteAsync(actor, root.Value.Id)).IsSuccess);

        var failing = Service(db, audit: new FailingAuditWriter());
        var failed = await failing.CreateAsync(actor, suffix + "ROLLBACK", "اتمیک", null);
        Assert.True(failed.IsFailure);
        Assert.False(await db.ObsUnits.AnyAsync(unit => unit.BusinessCode == suffix + "ROLLBACK"));
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand("SELECT count(*) FROM audit.events WHERE entity_type='obs_unit'", connection);
        Assert.Equal(5L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Every_wbs_node_requires_a_real_active_unit_and_assignment_is_scoped_and_atomic()
    {
        await fixture.ResetAuditChainAsync();
        await using var db = Context(fixture.AppConnectionString);
        var organization = Service(db);
        var unit = (await organization.CreateAsync(Actor(), Guid.NewGuid().ToString("N"), "واحد مسئول", null)).Value;
        var clock = new SystemClock();
        var program = Guid.NewGuid();
        var subproject = Guid.NewGuid();
        var actor = Actor(WellKnownRoleCodes.ProjectControlPlanning, program, subproject);
        var writer = Writer();
        var service = new WbsNodeService(new EfCodingStore(db, writer), new AuthorizationDecisionService(), clock, Options.Create(new CodingTreeOptions()));
        var command = new CreateWbsNodeCommand(Guid.NewGuid().ToString("N"), WbsLevelCatalog.ProgramLevelId, null,
            program, subproject, "برنامه", 1, 0, "normal", Guid.Empty);
        Assert.Equal("coding.responsible_unit_required", (await service.CreateAsync(actor, command)).Error.Code);
        Assert.Equal("coding.obs_not_found", (await service.CreateAsync(actor, command with { ResponsibleUnitId = Guid.NewGuid() })).Error.Code);
        var created = await service.CreateAsync(actor, command with { ResponsibleUnitId = unit.Id });
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.ToString() : string.Empty);
        Assert.Equal(unit.Id, (await service.GetByIdAsync(actor, created.Value.Id)).Value.ResponsibleUnitId);
        var update = new UpdateWbsNodeCommand(created.Value.Id, "برنامه", 1, 0, "normal", true, CodingTestUnits.UnitId);
        Assert.Equal(CodingErrors.NodeNotFoundCode, (await service.UpdateAsync(Actor(WellKnownRoleCodes.ProjectControlPlanning), update)).Error.Code);
        Assert.True((await service.UpdateAsync(actor, update)).IsSuccess);
        var inactive = await organization.UpdateAsync(Actor(), unit.Id, "غیرفعال", false);
        Assert.True(inactive.IsSuccess);
        Assert.Equal("coding.obs_not_found", (await service.UpdateAsync(actor, update with { ResponsibleUnitId = unit.Id })).Error.Code);
        var failing = new WbsNodeService(new EfCodingStore(db, new FailingAuditWriter()), new AuthorizationDecisionService(), clock, Options.Create(new CodingTreeOptions()));
        Assert.True((await failing.UpdateAsync(actor, update with { Title = "نباید بماند" })).IsFailure);
        await using var verify = Context(fixture.MigratorConnectionString);
        var stored = await verify.WbsNodes.SingleAsync(node => node.Id == created.Value.Id);
        Assert.Equal("برنامه", stored.Title);
        Assert.Equal(CodingTestUnits.UnitId, stored.ResponsibleUnitId);
        await using var connection = new NpgsqlConnection(fixture.MigratorConnectionString);
        await connection.OpenAsync();
        await using var missing = new NpgsqlCommand("UPDATE coding.wbs_node SET responsible_unit_id=NULL WHERE id=@id", connection);
        missing.Parameters.AddWithValue("id", stored.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(async () => await missing.ExecuteNonQueryAsync());
        Assert.Contains(error.SqlState, new[] { PostgresErrorCodes.NotNullViolation, PostgresErrorCodes.CheckViolation });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hidden_wbs_reference_and_unit_retirement_race_cannot_leave_an_invalid_assignment(bool retireFirst)
    {
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var unit = ObsUnit.Create(clock, actor, Guid.NewGuid().ToString("N"), "رقابت", null).Value;
        await using (var seed = Context(fixture.MigratorConnectionString))
        {
            seed.ObsUnits.Add(unit);
            await seed.SaveChangesAsync();
        }

        await using var insert = Context(fixture.MigratorConnectionString);
        await using var retire = Context(fixture.AppConnectionString);
        await using var insertTransaction = await insert.Database.BeginTransactionAsync();
        await using var retireTransaction = await retire.Database.BeginTransactionAsync();
        var retiring = await retire.ObsUnits.AsTracking().SingleAsync(row => row.Id == unit.Id);
        Assert.True(retiring.Update("رقابت", false).IsSuccess);
        var level = await insert.WbsLevels.SingleAsync(row => row.Id == WbsLevelCatalog.ProgramLevelId);
        var node = WbsNode.Create(clock, actor, Guid.NewGuid().ToString("N"), level, null, null,
            Guid.NewGuid(), Guid.NewGuid(), "پنهان", 1, 0, DataClassification.Confidential, unit.Id).Value;
        insert.WbsNodes.Add(node);
        DbUpdateException failure;
        if (retireFirst)
        {
            Assert.Equal(1, await retire.SaveChangesAsync());
            var pending = insert.SaveChangesAsync();
            await retireTransaction.CommitAsync();
            failure = await Assert.ThrowsAsync<DbUpdateException>(async () => await pending);
            await insertTransaction.RollbackAsync();
        }
        else
        {
            Assert.Equal(1, await insert.SaveChangesAsync());
            Assert.Empty(await retire.WbsNodes.ToListAsync());
            var pending = retire.SaveChangesAsync();
            await insertTransaction.CommitAsync();
            failure = await Assert.ThrowsAsync<DbUpdateException>(async () => await pending);
            await retireTransaction.RollbackAsync();
        }

        Assert.Equal(retireFirst ? "ck_wbs_responsible_unit" : "ck_obs_unit_in_use", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
        await using var verify = Context(fixture.MigratorConnectionString);
        Assert.Equal(!retireFirst, await verify.WbsNodes.AnyAsync(row => row.Id == node.Id));
        Assert.Equal(!retireFirst, (await verify.ObsUnits.SingleAsync(row => row.Id == unit.Id)).IsActive);
    }

    [Theory]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    public async Task Obs_guard_rejects_stale_snapshot_writes(IsolationLevel isolation)
    {
        await using var db = Context(fixture.MigratorConnectionString);
        await using var transaction = await db.Database.BeginTransactionAsync(isolation);
        db.ObsUnits.Add(ObsUnit.Create(new SystemClock(), Guid.NewGuid(), Guid.NewGuid().ToString("N"), "آزمون", null).Value);
        var error = await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.FeatureNotSupported, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        await transaction.RollbackAsync();
    }

    private CodingDbContext Context(string connection) => new(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connection).Options);
    private IAuditEventWriter Writer() => new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock());
    private ObsService Service(CodingDbContext db, CodingTreeOptions? options = null, IAuditEventWriter? audit = null)
    {
        var writer = audit ?? Writer();
        var decisions = new AuthorizationDecisionService();
        var clock = new SystemClock();
        return new(new EfObsStore(db, writer), new WbsLevelService(new EfCodingStore(db, writer), decisions, clock), decisions, clock, Options.Create(options ?? new CodingTreeOptions()));
    }

    private static CodingActorContext Actor(string role = WellKnownRoleCodes.SystemAdministrator, Guid? program = null, Guid? subproject = null)
    {
        var user = Guid.NewGuid();
        var scope = subproject ?? program ?? Guid.NewGuid();
        var subject = new AuthorizationSubject(user, AccountKindDto.Human, true,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), role, role != WellKnownRoleCodes.SystemAdministrator,
                subproject.HasValue ? ScopeKindDto.Subproject : ScopeKindDto.Program, [scope], true)])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true };
        return new(subject, new RlsSessionContext(user, subproject.HasValue ? [subproject.Value] : [], "normal",
            allowedPrograms: program.HasValue ? [program.Value] : []), null, null);
    }

    private sealed class FailingAuditWriter : IAuditEventWriter
    {
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<AuditEventReceipt>(new Error("test.audit_unavailable", "Unavailable")));
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) =>
            AppendAsync(draft, cancellationToken);
    }
}
