using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class WbsProgramScopeTests(PersistencePostgresFixture fixture)
{
    [Theory]
    [InlineData(System.Data.IsolationLevel.RepeatableRead)]
    [InlineData(System.Data.IsolationLevel.Serializable)]
    public async Task Reference_guard_rejects_snapshot_isolation_writes(System.Data.IsolationLevel isolation)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var level = WbsLevelDefinition.Create(new SystemClock(), Guid.NewGuid(),
            "iso_" + suffix, "سطح جداسازی " + suffix, [], true).Value;
        await using var db = Context(fixture.MigratorConnectionString);
        await using var transaction = await db.Database.BeginTransactionAsync(isolation);
        db.WbsLevels.Add(level);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.FeatureNotSupported, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        await transaction.RollbackAsync();
        await using var verify = Context(fixture.MigratorConnectionString);
        Assert.False(await verify.WbsLevels.AnyAsync(row => row.Id == level.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concurrent_node_insert_and_level_delete_cannot_leave_a_dangling_reference(bool deleteFirst)
    {
        var actor = Guid.NewGuid();
        var program = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N");
        var clock = new SystemClock();
        var level = WbsLevelDefinition.Create(clock, actor, "race_" + suffix, "سطح رقابت " + suffix, [], true).Value;
        var node = WbsNode.Create(clock, actor, "RACE-" + suffix, level, null, null,
            program, program, "گره رقابت", 1, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        await using (var seed = Context(fixture.MigratorConnectionString))
        {
            seed.WbsLevels.Add(level);
            await seed.SaveChangesAsync();
        }

        await using var insertDb = Context(fixture.MigratorConnectionString);
        await using var deleteDb = Context(fixture.MigratorConnectionString);
        await using var insertTransaction = await insertDb.Database.BeginTransactionAsync();
        await using var deleteTransaction = await deleteDb.Database.BeginTransactionAsync();
        var deleting = await deleteDb.WbsLevels.AsTracking().SingleAsync(row => row.Id == level.Id);
        Assert.True(deleting.SoftDelete(clock.UtcNow, actor).IsSuccess);
        insertDb.WbsNodes.Add(node);

        DbUpdateException failure;
        if (deleteFirst)
        {
            Assert.Equal(1, await deleteDb.SaveChangesAsync());
            var pendingInsert = insertDb.SaveChangesAsync();
            await deleteTransaction.CommitAsync();
            failure = await Assert.ThrowsAsync<DbUpdateException>(async () => await pendingInsert);
            await insertTransaction.RollbackAsync();
        }
        else
        {
            Assert.Equal(1, await insertDb.SaveChangesAsync());
            var pendingDelete = deleteDb.SaveChangesAsync();
            await insertTransaction.CommitAsync();
            failure = await Assert.ThrowsAsync<DbUpdateException>(async () => await pendingDelete);
            await deleteTransaction.RollbackAsync();
        }

        var postgres = Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
        Assert.Equal(deleteFirst ? "ck_wbs_active_level" : "ck_wbs_level_in_use", postgres.ConstraintName);
        await using var verify = Context(fixture.MigratorConnectionString);
        Assert.Equal(!deleteFirst, await verify.WbsLevels.AnyAsync(row => row.Id == level.Id));
        Assert.Equal(!deleteFirst, await verify.WbsNodes.AnyAsync(row => row.Id == node.Id));
    }

    [Fact]
    public async Task Configuration_admin_cannot_delete_a_level_used_by_an_Rls_hidden_node()
    {
        var user = Guid.NewGuid();
        var program = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N");
        var clock = new SystemClock();
        var level = WbsLevelDefinition.Create(clock, user, "test_" + suffix, "سطح " + suffix, [], true).Value;
        var node = WbsNode.Create(clock, user, "REF-" + suffix, level, null, null,
            program, program, "گره دارای سطح", 1, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        await using (var seed = Context(fixture.MigratorConnectionString))
        {
            seed.WbsLevels.Add(level);
            await seed.SaveChangesAsync();
            seed.WbsNodes.Add(node);
            await seed.SaveChangesAsync();
        }

        await using var db = Context(fixture.AppConnectionString);
        Assert.Empty(await db.WbsNodes.ToListAsync());
        var store = new EfCodingStore(db,
            new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), clock));
        var service = new WbsLevelService(store, new AuthorizationDecisionService(), clock);
        var subject = new AuthorizationSubject(user, AccountKindDto.Human, true,
            [new RoleAssignmentView(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator,
                false, ScopeKindDto.Program, [program], true)])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true };
        var actor = new CodingActorContext(subject, new RlsSessionContext(user, [], "normal"), null, null);
        var result = await service.DeleteAsync(actor, level.Id);
        Assert.True(result.IsFailure);
        Assert.Equal(CodingErrors.LevelInUseCode, result.Error.Code);
        await using var verify = Context(fixture.MigratorConnectionString);
        Assert.True(await verify.WbsLevels.AnyAsync(row => row.Id == level.Id));
        Assert.True(await verify.WbsNodes.AnyAsync(row => row.Id == node.Id));
    }

    [Fact]
    public async Task Program_scope_is_explicit_classified_isolated_and_transaction_local()
    {
        var user = Guid.NewGuid();
        var programA = Guid.NewGuid();
        var programB = Guid.NewGuid();
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc)));
        var level = WbsLevelCatalog.CreateDefaults(clock, user).Value
            .Single(level => level.BusinessCode == WellKnownWbsLevelCodes.Program);
        var normalA = WbsNode.Create(clock, user, $"PA-{programA:N}", level, null, null,
            programA, programA, "برنامه الف", 100, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        var secretA = WbsNode.Create(clock, user, $"PS-{programA:N}", level, null, null,
            programA, programA, "برنامه محرمانه الف", 100, 0, DataClassification.Confidential, CodingTestUnits.UnitId).Value;
        var normalB = WbsNode.Create(clock, user, $"PB-{programB:N}", level, null, null,
            programB, programB, "برنامه ب", 100, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;

        await using (var seed = Context(fixture.MigratorConnectionString))
        {
            seed.WbsNodes.AddRange(normalA, secretA, normalB);
            await seed.SaveChangesAsync();
        }

        await using var db = Context(fixture.AppConnectionString);
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ApplyRlsSessionAsync(new RlsSessionContext(
                user, [], DataClassification.NormalCode, allowedPrograms: [programA]));
            var visible = await db.WbsNodes.Select(node => node.Id).ToListAsync();
            Assert.Contains(normalA.Id, visible);
            Assert.DoesNotContain(secretA.Id, visible);
            Assert.DoesNotContain(normalB.Id, visible);
            await transaction.CommitAsync();
        }

        // The same pooled connection must not retain a previous caller's program scope.
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            Assert.Empty(await db.WbsNodes.ToListAsync());
            await db.Database.ApplyRlsSessionAsync(new RlsSessionContext(
                user, [], DataClassification.ConfidentialCode, allowedPrograms: [programA]));
            Assert.True(await db.WbsNodes.AnyAsync(node => node.Id == secretA.Id));
            Assert.False(await db.WbsNodes.AnyAsync(node => node.Id == normalB.Id));
            await transaction.CommitAsync();
        }

        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ApplyRlsSessionAsync(new RlsSessionContext(user, [], DataClassification.ConfidentialCode));
            Assert.Empty(await db.WbsNodes.ToListAsync());
            await transaction.CommitAsync();
        }
    }

    private static CodingDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connectionString).Options);
}
