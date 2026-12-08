using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class CodingRevisionPersistenceTests(PersistencePostgresFixture fixture)
{
    private readonly IClock _clock = new SystemClock();
    private readonly Guid _actorId = Guid.NewGuid();

    [Fact]
    public async Task Metadata_roundtrip_filters_and_audit_preserve_existing_links()
    {
        var (root, subA, subB) = await SeedTreeAsync();
        await using var db = Context(fixture.AppConnectionString);
        var service = Service(db);
        var actor = Actor(root.ProgramId, subA.SubprojectId);
        var command = Command(subA, "زيرساخت") with
        {
            Description = " شرح ",
            Objective = "هدف",
            ScopeDescription = "محدوده",
            ProjectType = "زيرساخت",
            ExecutionStatus = "در حال اجرا",
        };
        var created = await service.CreateAsync(actor, command);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.ToString() : "");
        Assert.Equal("شرح", created.Value.Description);
        Assert.Equal("زیرساخت", created.Value.ProjectType);
        var read = (await service.GetByIdAsync(actor, created.Value.Id)).Value;
        Assert.Equal(created.Value, read);
        Assert.Equal(CodingTestUnits.UnitId, read.ResponsibleUnitId);
        var foreignActor = Actor(root.ProgramId, subB.SubprojectId);
        var update = new UpdateWbsNodeCommand(read.Id, read.Title, 2, 0, "normal", false,
            read.ResponsibleUnitId, "تغییر", "هدف دوم", "محدوده دوم", "نوع دیگر", "خاتمه یافته");
        Assert.True((await service.UpdateAsync(foreignActor, update)).IsFailure);
        Assert.True((await service.UpdateAsync(actor, update with { Objective = new string('ه', 4001) })).IsFailure);
        var changed = await service.UpdateAsync(actor, update);
        Assert.True(changed.IsSuccess, changed.IsFailure ? changed.Error.ToString() : "");
        Assert.Equal("خاتمه یافته", changed.Value.ExecutionStatus);
        Assert.False(changed.Value.IsActive);
        Assert.Equal("تغییر", changed.Value.Description);
        Assert.DoesNotContain((await service.ListAsync(actor)).Value, n => n.Id == read.Id);
        var filtered = await service.ListAsync(actor, includeInactive: true,
            queryOptions: new WbsNodeQuery(ProjectType: "نوع دیگر", ExecutionStatus: "خاتمه یافته"));
        Assert.Equal(read.Id, Assert.Single(filtered.Value).Id);

        await using var audit = new NpgsqlConnection(fixture.AppConnectionString);
        await audit.OpenAsync();
        await using var query = new NpgsqlCommand("SELECT change_summary::text FROM audit.events WHERE entity_id=@id ORDER BY chain_sequence DESC LIMIT 1", audit);
        query.Parameters.AddWithValue("id", read.Id);
        var summary = (string)(await query.ExecuteScalarAsync())!;
        Assert.Contains("execution_status", summary, StringComparison.Ordinal);
        Assert.Contains("objective", summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sibling_title_constraint_normalizes_create_update_and_concurrent_requests()
    {
        var (root, subA, subB) = await SeedTreeAsync();
        var actor = Actor(root.ProgramId, subA.SubprojectId);
        var title = "يك عنوان " + Guid.NewGuid().ToString("N");
        async Task<GovCloud.SharedKernel.Results.Result<GovCloud.Modules.Coding.Contracts.WbsNodeView>> CreateAsync()
        {
            await using var connection = Context(fixture.AppConnectionString);
            return await Service(connection).CreateAsync(actor, Command(subA, title));
        }
        var concurrent = await Task.WhenAll(CreateAsync(), CreateAsync());
        Assert.Single(concurrent, result => result.IsSuccess);
        Assert.Equal(CodingErrors.NodeDuplicateTitleCode, Assert.Single(concurrent, result => result.IsFailure).Error.Code);
        var first = concurrent.Single(result => result.IsSuccess).Value;
        await using var db = Context(fixture.AppConnectionString);
        var service = Service(db);
        var inactive = new UpdateWbsNodeCommand(first.Id, first.Title, 1, 0, "normal", false, first.ResponsibleUnitId);
        Assert.True((await service.UpdateAsync(actor, inactive)).IsSuccess);
        var duplicate = await service.CreateAsync(actor, Command(subA, title.Replace('ي', 'ی')));
        Assert.Equal(CodingErrors.NodeDuplicateTitleCode, duplicate.Error.Code);
        var other = (await service.CreateAsync(actor, Command(subA, "عنوان دیگر"))).Value;
        var rename = inactive with { NodeId = other.Id, Title = title.Replace('ي', 'ی') };
        Assert.Equal(CodingErrors.NodeDuplicateTitleCode, (await service.UpdateAsync(actor, rename)).Error.Code);
        Assert.True((await service.CreateAsync(Actor(root.ProgramId, subB.SubprojectId), Command(subB, title))).IsSuccess);
        Assert.True((await service.DeleteAsync(actor, first.Id)).IsSuccess);
        Assert.True((await service.CreateAsync(actor, Command(subA, title))).IsSuccess);
    }

    [Fact]
    public async Task Combined_filters_sort_page_and_scope_are_applied_in_postgres()
    {
        var (root, subA, subB) = await SeedTreeAsync();
        var actor = Actor(root.ProgramId, subA.SubprojectId);
        await using var db = Context(fixture.AppConnectionString);
        var service = Service(db);
        var prefix = Guid.NewGuid().ToString("N");
        var first = await service.CreateAsync(actor, Command(subA, "زيرساخت اول") with { BusinessCode = prefix + "-A", ProjectType = "شبکه", ExecutionStatus = "اجرا" });
        var second = await service.CreateAsync(actor, Command(subA, "زیرساخت دوم") with { BusinessCode = prefix + "-B", ProjectType = "شبکه", ExecutionStatus = "اجرا" });
        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True((await service.CreateAsync(actor, Command(subA, "زیرساخت نامرتبط") with { ProjectType = "نرم افزار", ExecutionStatus = "اجرا" })).IsSuccess);
        Assert.True((await service.CreateAsync(Actor(root.ProgramId, subB.SubprojectId), Command(subB, "زیرساخت مخفی") with { ProjectType = "شبکه", ExecutionStatus = "اجرا" })).IsSuccess);
        var filter = new WbsNodeQuery("زيرساخت", "شبکه", "اجرا", WbsLevelCatalog.WorkPackageLevelId,
            CodingTestUnits.UnitId, "code", Offset: 1, Limit: 1);
        var page = await service.ListAsync(actor, queryOptions: filter);
        Assert.Equal(second.Value.Id, Assert.Single(page.Value).Id);
        var reverse = await service.ListAsync(actor, queryOptions: filter with { Offset = 0, Descending = true });
        Assert.Equal(second.Value.Id, Assert.Single(reverse.Value).Id);
        var codeSearch = await service.ListAsync(actor, queryOptions: new WbsNodeQuery(Search: prefix + "-A"));
        Assert.Equal(first.Value.Id, Assert.Single(codeSearch.Value).Id);
        Assert.Empty((await service.ListAsync(actor, subprojectId: subB.SubprojectId, queryOptions: filter with { Offset = 0 })).Value);
        Assert.Empty((await service.ListAsync(Actor(root.ProgramId, Guid.NewGuid()), queryOptions: filter with { Offset = 0 })).Value);
    }

    [Fact]
    public async Task Coding_scope_ownership_matches_macroproject_and_rejects_other_or_unknown_scopes()
    {
        var (root, subA, _) = await SeedTreeAsync(useIntrinsicSubprojectIds: true);
        var (other, _, _) = await SeedTreeAsync(useIntrinsicSubprojectIds: true);
        await using var db = Context(fixture.AppConnectionString);
        var ownership = new CodingScopeOwnershipQuery(db);
        Assert.True(await ownership.BelongsToProgramAsync(root.ProgramId, ScopeKindDto.Subproject, subA.Id));
        Assert.False(await ownership.BelongsToProgramAsync(other.ProgramId, ScopeKindDto.Subproject, subA.Id));
        Assert.False(await ownership.BelongsToProgramAsync(root.ProgramId, ScopeKindDto.Subproject, Guid.NewGuid()));
        Assert.False(await ownership.BelongsToProgramAsync(root.ProgramId, ScopeKindDto.Contract, subA.Id));
        Assert.False(await ownership.BelongsToProgramAsync(Guid.Empty, ScopeKindDto.Program, root.ProgramId));
    }

    [Fact]
    public async Task Existing_database_migration_preserves_ids_and_refuses_duplicates_without_partial_changes()
    {
        var databaseName = "cv1coding_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\" OWNER govcloud_migrator", admin))
        {
            await create.ExecuteNonQueryAsync();
        }
        var connectionString = new NpgsqlConnectionStringBuilder(fixture.MigratorConnectionString) { Database = databaseName, Pooling = false }.ConnectionString;
        try
        {
            await new IdentityModuleMigrations().ApplyMigrationsAsync(connectionString);
            await new AuditModuleMigrations().ApplyMigrationsAsync(connectionString);
            await using var db = Context(connectionString);
            await db.GetService<IMigrator>().MigrateAsync("20261202063933_AddRaciMatrix");
            await WbsLevelSeeder.EnsureDefaultsAsync(db, _clock);
            var unit = ObsUnit.Create(_clock, _actorId, "LEGACY-UNIT", "واحد", null).Value;
            db.ObsUnits.Add(unit);
            await db.SaveChangesAsync();
            var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
            foreach (var id in ids)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO coding.wbs_node (id, business_code, created_at, created_by, program_id, subproject_id,
                        parent_id, level_id, responsible_unit_id, title, title_normalized, weight, sort_order, classification_code, is_active)
                    VALUES ({id}, {id.ToString()}, {DateTime.UtcNow}, {_actorId}, {id}, {id}, NULL,
                        {WbsLevelCatalog.ProgramLevelId}, {unit.Id}, 'تکراری', 'تکراری', 1, 0, 'normal', TRUE)
                    """);
            }
            var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, failure.SqlState);
            Assert.Contains("coding.node_duplicate_title", failure.MessageText, StringComparison.Ordinal);
            await using var verify = new NpgsqlConnection(connectionString);
            await verify.OpenAsync();
            await using (var columns = new NpgsqlCommand("SELECT count(*) FROM information_schema.columns WHERE table_schema='coding' AND table_name='wbs_node' AND column_name='description'", verify))
            {
                Assert.Equal(0L, await columns.ExecuteScalarAsync());
            }
            // Explicit fixture repair models an operator decision, never migration behavior.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE coding.wbs_node SET title='رفع تعارض', title_normalized='رفع تعارض' WHERE id={ids[1]}");
            await db.Database.MigrateAsync();
            var rows = await db.WbsNodes.AsNoTracking().OrderBy(n => n.Id).ToArrayAsync();
            Assert.Equal(ids.OrderBy(id => id), rows.Select(n => n.Id));
            Assert.All(rows, row =>
            {
                Assert.Null(row.Description);
                Assert.Null(row.ExecutionStatus);
                Assert.Equal(unit.Id, row.ResponsibleUnitId);
            });
            await db.Database.MigrateAsync();
            Assert.Equal(2, await db.WbsNodes.CountAsync());
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private async Task<(WbsNode Root, WbsNode SubA, WbsNode SubB)> SeedTreeAsync(bool useIntrinsicSubprojectIds = false)
    {
        await using var db = Context(fixture.MigratorConnectionString);
        var levels = await db.WbsLevels.AsNoTracking().ToDictionaryAsync(l => l.Id);
        var suffix = Guid.NewGuid().ToString("N");
        var root = WbsNode.Create(_clock, _actorId, suffix + "-R", levels[WbsLevelCatalog.ProgramLevelId], null, null,
            Guid.Empty, Guid.Empty, "کلان پروژه " + suffix, 1, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        WbsNode Sub(string code) => WbsNode.Create(_clock, _actorId, suffix + code, levels[WbsLevelCatalog.SubprojectLevelId],
            root, levels[root.LevelId], root.ProgramId, useIntrinsicSubprojectIds ? Guid.Empty : Guid.NewGuid(),
            code, 1, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        var a = Sub("A");
        var b = Sub("B");
        db.WbsNodes.AddRange(root, a, b);
        await db.SaveChangesAsync();
        return (root, a, b);
    }

    private static CreateWbsNodeCommand Command(WbsNode parent, string title) =>
        new(Guid.NewGuid().ToString("N"), WbsLevelCatalog.WorkPackageLevelId, parent.Id,
            parent.ProgramId, parent.SubprojectId, title, 1, 0, "normal", CodingTestUnits.UnitId);

    private CodingActorContext Actor(Guid program, Guid subproject) => new(
        new AuthorizationSubject(_actorId, AccountKindDto.Human, true,
            [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.ProjectControlPlanning, true, ScopeKindDto.Subproject, [subproject], true)])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray() },
        new RlsSessionContext(_actorId, [subproject], "normal"), null, "cv1-coding");

    private WbsNodeService Service(CodingDbContext db) => new(new EfCodingStore(db,
        new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), _clock)),
        new AuthorizationDecisionService(), _clock, Options.Create(new CodingTreeOptions()));

    private static CodingDbContext Context(string connectionString) => new(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connectionString).Options);
}
