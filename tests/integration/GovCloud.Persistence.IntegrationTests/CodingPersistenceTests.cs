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
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class CodingPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid SysAdminId = Guid.Parse("019a0801-0000-7000-8000-000000000001");
    private static readonly Guid PlannerId = Guid.Parse("019a0801-0000-7000-8000-000000000002");

    [Fact]
    public async Task Coding_migrator_seeds_five_default_wbs_levels()
    {
        await using var context = CreateContext(fixture.AppConnectionString);
        var levels = await context.WbsLevels
            .AsNoTracking()
            .OrderBy(level => level.BusinessCode)
            .ToListAsync();

        Assert.True(levels.Count >= WbsLevelCatalog.Defaults.Count);
        foreach (var (_, code, title, _, _) in WbsLevelCatalog.Defaults)
        {
            Assert.Contains(levels, l => l.BusinessCode == code && l.Title == title && l.IsSystemDefault);
        }
    }

    [Fact]
    public async Task Custom_level_inserted_in_database_supports_nodes_and_audit_without_code_change()
    {
        await fixture.ResetAuditChainAsync();

        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc)));
        var programId = Guid.Parse("019a0801-0000-7000-8000-000000000100");
        var subprojectId = Guid.Parse("019a0801-0000-7000-8000-000000000101");

        // Seed program + subproject nodes as migrator (ProgramManager / bootstrap scope).
        await using (var bootstrapDb = CreateContext(fixture.MigratorConnectionString))
        {
            var levels = await bootstrapDb.WbsLevels.AsNoTracking().ToDictionaryAsync(l => l.BusinessCode, StringComparer.Ordinal);
            var programNode = WbsNode.Create(
                clock,
                SysAdminId,
                "PRG-PERSIST-01",
                levels[WellKnownWbsLevelCodes.Program],
                null,
                null,
                programId,
                programId,
                "برنامه آزمایشی",
                100m,
                1,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;

            var subNode = WbsNode.Create(
                clock,
                SysAdminId,
                "SUB-PERSIST-01",
                levels[WellKnownWbsLevelCodes.Subproject],
                programNode,
                levels[WellKnownWbsLevelCodes.Program],
                programId,
                subprojectId,
                "زیرپروژه آزمایشی",
                100m,
                1,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;

            bootstrapDb.WbsNodes.AddRange(programNode, subNode);
            await bootstrapDb.SaveChangesAsync();

            await using var appDb = CreateContext(fixture.AppConnectionString);
            var auditWriter = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), clock);
            var store = new EfCodingStore(appDb, auditWriter);
            var decisions = new AuthorizationDecisionService();
            var levelService = new WbsLevelService(store, decisions, clock);
            var nodeService = new WbsNodeService(
                store,
                decisions,
                clock,
                Options.Create(new CodingTreeOptions()));

            var adminActor = new CodingActorContext(
                new AuthorizationSubject(
                    SysAdminId,
                    AccountKindDto.Human,
                    true,
                    [
                        new RoleAssignmentView(
                            Guid.Parse("019a0801-0000-7000-8000-000000000301"),
                            Guid.Parse("019a0801-0000-7000-8000-000000000401"),
                            WellKnownRoleCodes.SystemAdministrator,
                            RequiresExplicitScope: false,
                            ScopeKindDto.Program,
                            [programId],
                            GrantsDetailedDataAccess: true),
                    ])
                { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true },
                new RlsSessionContext(SysAdminId, [], DataClassification.NormalCode),
                "198.51.100.20",
                "trace-coding-level");

            var customLevel = await levelService.CreateAsync(
                adminActor,
                new CreateWbsLevelCommand("stage_custom", "مرحله سفارشی", [WbsLevelCatalog.SubprojectLevelId], true));
            Assert.True(customLevel.IsSuccess, customLevel.IsFailure ? customLevel.Error.ToString() : string.Empty);

            var plannerActor = new CodingActorContext(
                new AuthorizationSubject(
                    PlannerId,
                    AccountKindDto.Human,
                    true,
                    [
                        new RoleAssignmentView(
                            Guid.Parse("019a0801-0000-7000-8000-000000000302"),
                            Guid.Parse("019a0801-0000-7000-8000-000000000402"),
                            WellKnownRoleCodes.ProjectControlPlanning,
                            RequiresExplicitScope: true,
                            ScopeKindDto.Subproject,
                            [subprojectId],
                            GrantsDetailedDataAccess: true),
                    ])
                { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray(), MfaSatisfied = true },
                new RlsSessionContext(PlannerId, [subprojectId], DataClassification.InternalCode),
                "198.51.100.21",
                "trace-coding-node");

            var stageNode = await nodeService.CreateAsync(
                plannerActor,
                new CreateWbsNodeCommand(
                    "STG-PERSIST-01",
                    customLevel.Value.Id,
                    subNode.Id,
                    programId,
                    subprojectId,
                    "مرحله اول",
                    60m,
                    1,
                    DataClassification.NormalCode, CodingTestUnits.UnitId));
            Assert.True(stageNode.IsSuccess, stageNode.IsFailure ? stageNode.Error.ToString() : string.Empty);

            var activityNode = await nodeService.CreateAsync(
                plannerActor,
                new CreateWbsNodeCommand(
                    "ACT-PERSIST-01",
                    WbsLevelCatalog.ActivityLevelId,
                    stageNode.Value.Id,
                    programId,
                    subprojectId,
                    "فعالیت زیر مرحله سفارشی",
                    30m,
                    1,
                    DataClassification.InternalCode, CodingTestUnits.UnitId));
            Assert.True(activityNode.IsSuccess, activityNode.IsFailure ? activityNode.Error.ToString() : string.Empty);

            var updated = await nodeService.UpdateAsync(
                plannerActor,
                new UpdateWbsNodeCommand(
                    activityNode.Value.Id,
                    "فعالیت اصلاح‌شده",
                    40m,
                    2,
                    DataClassification.InternalCode,
                    true, CodingTestUnits.UnitId));
            Assert.True(updated.IsSuccess);
            Assert.Equal(40m, updated.Value.Weight);

            var deleted = await nodeService.DeleteAsync(plannerActor, activityNode.Value.Id);
            Assert.True(deleted.IsSuccess);
        }

        await using var auditConnection = new NpgsqlConnection(fixture.AppConnectionString);
        await auditConnection.OpenAsync();
        await using var auditCount = new NpgsqlCommand(
            "SELECT COUNT(*) FROM audit.events WHERE entity_type IN ('wbs_level_definition', 'wbs_node')",
            auditConnection);
        var count = (long)(await auditCount.ExecuteScalarAsync() ?? 0L);
        Assert.Equal(5L, count);
    }

    [Fact]
    public async Task Wbs_nodes_honor_subproject_isolation_and_classification_ceiling_rls()
    {
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));
        var programId = Guid.Parse("019a0801-0000-7000-8000-000000000200");
        var subprojectA = Guid.Parse("019a0801-0000-7000-8000-000000000201");
        var subprojectB = Guid.Parse("019a0801-0000-7000-8000-000000000202");

        WbsNode confidentialA;
        WbsNode normalB;

        await using (var seed = CreateContext(fixture.MigratorConnectionString))
        {
            var levels = await seed.WbsLevels.AsNoTracking().ToDictionaryAsync(l => l.BusinessCode, StringComparer.Ordinal);
            var prog = WbsNode.Create(
                clock,
                SysAdminId,
                "PRG-RLS-01",
                levels[WellKnownWbsLevelCodes.Program],
                null,
                null,
                programId,
                programId,
                "برنامه RLS",
                100m,
                1,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;
            var subA = WbsNode.Create(
                clock,
                SysAdminId,
                "SUB-RLS-A",
                levels[WellKnownWbsLevelCodes.Subproject],
                prog,
                levels[WellKnownWbsLevelCodes.Program],
                programId,
                subprojectA,
                "زیرپروژه الف",
                50m,
                1,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;
            var subB = WbsNode.Create(
                clock,
                SysAdminId,
                "SUB-RLS-B",
                levels[WellKnownWbsLevelCodes.Subproject],
                prog,
                levels[WellKnownWbsLevelCodes.Program],
                programId,
                subprojectB,
                "زیرپروژه ب",
                50m,
                2,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;
            confidentialA = WbsNode.Create(
                clock,
                SysAdminId,
                "WP-RLS-A-CONF",
                levels[WellKnownWbsLevelCodes.WorkPackage],
                subA,
                levels[WellKnownWbsLevelCodes.Subproject],
                programId,
                subprojectA,
                "بسته محرمانه الف",
                50m,
                1,
                DataClassification.Confidential, CodingTestUnits.UnitId).Value;
            normalB = WbsNode.Create(
                clock,
                SysAdminId,
                "WP-RLS-B-NORM",
                levels[WellKnownWbsLevelCodes.WorkPackage],
                subB,
                levels[WellKnownWbsLevelCodes.Subproject],
                programId,
                subprojectB,
                "بسته عادی ب",
                50m,
                1,
                DataClassification.Normal, CodingTestUnits.UnitId).Value;

            seed.WbsNodes.AddRange(prog, subA, subB, confidentialA, normalB);
            await seed.SaveChangesAsync();
        }

        await using var appA = CreateContext(fixture.AppConnectionString);
        await using (var txA = await appA.Database.BeginTransactionAsync())
        {
            await appA.Database.ApplyRlsSessionAsync(
                new RlsSessionContext(PlannerId, [subprojectA], DataClassification.NormalCode));
            var idsA = await appA.WbsNodes.Select(n => n.Id).ToListAsync();
            Assert.DoesNotContain(normalB.Id, idsA);
            Assert.DoesNotContain(confidentialA.Id, idsA);
            await txA.CommitAsync();
        }

        await using var appAConf = CreateContext(fixture.AppConnectionString);
        await using (var txAConf = await appAConf.Database.BeginTransactionAsync())
        {
            await appAConf.Database.ApplyRlsSessionAsync(
                new RlsSessionContext(PlannerId, [subprojectA], DataClassification.ConfidentialCode));
            var idsAConf = await appAConf.WbsNodes.Select(n => n.Id).ToListAsync();
            Assert.Contains(confidentialA.Id, idsAConf);
            Assert.DoesNotContain(normalB.Id, idsAConf);
            await txAConf.CommitAsync();
        }
    }

    [Fact]
    public void Coding_data_dictionary_contains_persian_descriptions()
    {
        var violations = EntityDescriptionRules.MissingPersianDescriptions(typeof(WbsNode).Assembly);
        Assert.Empty(violations);

        using var context = CreateContext(fixture.ConnectionString);
        var markdown = DataDictionaryWriter.WriteMarkdown(context);
        Assert.Contains("تعریف سطح ساختار شکست کار", markdown, StringComparison.Ordinal);
        Assert.Contains("گره ساختار شکست کار", markdown, StringComparison.Ordinal);

        var repoRoot = LocateRepoRoot();
        var outputPath = Path.Combine(repoRoot, "docs", "data-dictionary", "coding.md");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(outputPath, markdown);
    }

    private static CodingDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<CodingDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(CodingModuleMigrations).Assembly.GetName().Name))
            .Options;
        return new CodingDbContext(options);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GovCloud.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
