using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class RaciPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.NewGuid();
    private const string Decision = "progress.review";

    [Fact]
    public async Task Matrix_round_trip_replaces_all_roles_keeps_identity_and_separates_decision_types()
    {
        var node = await SeedNodeAsync();
        await using var db = Context(fixture.AppConnectionString);
        var store = new EfRaciStore(db, Writer());
        var missing = await ReadAsync(store, node);
        Assert.True(missing.IsSuccess);
        Assert.Null(missing.Value);
        var created = await PutAsync(store, node, ["supervisor"], ["program_manager"], ["contract_owner"], ["auditor"]);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.ToString() : string.Empty);
        Assert.NotNull(created.Value);
        var firstId = created.Value.Id;
        var read = await ReadAsync(store, node);
        Assert.Equal(new[] { "supervisor" }, read.Value!.ResponsibleRoleCodes);
        Assert.Equal(new[] { "program_manager" }, read.Value.AccountableRoleCodes);
        Assert.Equal(new[] { "contract_owner" }, read.Value.ConsultedRoleCodes);
        Assert.Equal(new[] { "auditor" }, read.Value.InformedRoleCodes);
        var replaced = await PutAsync(store, node, ["project_control.planning"], [], [], []);
        Assert.Equal(firstId, replaced.Value!.Id);
        var other = await PutAsync(store, node, ["supervisor"], [], [], [], "quality.acceptance");
        Assert.NotEqual(firstId, other.Value!.Id);
        var final = await ReadAsync(store, node);
        Assert.Equal(new[] { "project_control.planning" }, final.Value!.ResponsibleRoleCodes);
        Assert.Empty(final.Value.AccountableRoleCodes);
        Assert.Empty(final.Value.ConsultedRoleCodes);
        Assert.Empty(final.Value.InformedRoleCodes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Audit_failure_rolls_back_insert_and_update_and_clears_tracking(bool update)
    {
        var node = await SeedNodeAsync();
        await using var db = Context(fixture.AppConnectionString);
        if (update)
        {
            AssertSuccess(await PutAsync(new EfRaciStore(db, Writer()), node, ["supervisor"], [], [], []));
        }

        var failed = await PutAsync(new EfRaciStore(db, new FailingAuditWriter()), node, ["program_manager"], [], [], []);
        Assert.True(failed.IsFailure);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(0, await db.SaveChangesAsync());
        var reloaded = await ReadAsync(new EfRaciStore(db, Writer()), node);
        if (update)
        {
            Assert.Equal(new[] { "supervisor" }, reloaded.Value!.ResponsibleRoleCodes);
        }
        else
        {
            Assert.Null(reloaded.Value);
        }
    }

    [Fact]
    public async Task Reused_store_reloads_other_connections_changes_before_replacing_roles()
    {
        var node = await SeedNodeAsync();
        await using var first = Context(fixture.AppConnectionString);
        await using var second = Context(fixture.AppConnectionString);
        var firstStore = new EfRaciStore(first, Writer());
        var secondStore = new EfRaciStore(second, Writer());
        AssertSuccess(await PutAsync(firstStore, node, ["supervisor"], [], [], []));
        AssertSuccess(await PutAsync(secondStore, node, ["program_manager"], [], [], []));
        var final = await PutAsync(firstStore, node, ["supervisor"], [], [], []);
        Assert.True(final.IsSuccess, final.IsFailure ? final.Error.ToString() : string.Empty);
        await using var verify = Context(fixture.MigratorConnectionString);
        var stored = await verify.RaciMatrices.SingleAsync(matrix => matrix.WbsNodeId == node.Id);
        Assert.Equal(new[] { "supervisor" }, stored.ResponsibleRoleCodes);
        await using var connection = new NpgsqlConnection(fixture.MigratorConnectionString);
        await connection.OpenAsync();
        await using var audit = new NpgsqlCommand("SELECT change_summary::text FROM audit.events WHERE entity_type='raci_matrix' AND entity_id=@id ORDER BY chain_sequence DESC LIMIT 1", connection);
        audit.Parameters.AddWithValue("id", stored.Id);
        var summary = Assert.IsType<string>(await audit.ExecuteScalarAsync());
        Assert.Contains("program_manager", summary);
        Assert.Contains("supervisor", summary);
    }

    [Fact]
    public async Task Rls_tracks_current_parent_scope_classification_and_soft_delete()
    {
        var node = await SeedNodeAsync();
        await using var db = Context(fixture.AppConnectionString);
        var store = new EfRaciStore(db, Writer());
        AssertSuccess(await PutAsync(store, node, ["supervisor"], [], [], []));
        var wrongScope = new RlsSessionContext(ActorId, [Guid.NewGuid()], "normal");
        var hidden = await ReadAsync(store, node, wrongScope);
        Assert.True(hidden.IsFailure);
        Assert.Equal(CodingErrors.NodeNotFoundCode, hidden.Error.Code);
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ApplyRlsSessionAsync(wrongScope);
            Assert.Empty(await db.RaciMatrices.Where(matrix => matrix.WbsNodeId == node.Id).ToListAsync());
            await transaction.CommitAsync();
        }

        await using var owner = Context(fixture.MigratorConnectionString);
        await owner.Database.ExecuteSqlInterpolatedAsync($"UPDATE coding.wbs_node SET classification_code = 'confidential' WHERE id = {node.Id}");
        var classified = await ReadAsync(store, node);
        Assert.True(classified.IsFailure);
        var allowed = await ReadAsync(store, node, new RlsSessionContext(ActorId, [node.SubprojectId], "confidential"));
        Assert.NotNull(allowed.Value);
        await owner.Database.ExecuteSqlInterpolatedAsync($"UPDATE coding.wbs_node SET classification_code = 'normal' WHERE id = {node.Id}");
        var deleteError = await Assert.ThrowsAsync<PostgresException>(async () =>
            await owner.Database.ExecuteSqlInterpolatedAsync($"UPDATE coding.wbs_node SET deleted_at = now(), deleted_by = {ActorId} WHERE id = {node.Id}"));
        Assert.Equal("ck_wbs_raci_in_use", deleteError.ConstraintName);
    }

    [Fact]
    public async Task Concurrent_first_replacements_produce_one_complete_matrix_and_two_audits()
    {
        var node = await SeedNodeAsync();
        async Task<Result<RaciMatrix?>> WriteAsync(string role)
        {
            await using var db = Context(fixture.AppConnectionString);
            return await PutAsync(new EfRaciStore(db, Writer()), node, [role], [], [], []);
        }

        var writes = await Task.WhenAll(WriteAsync("supervisor"), WriteAsync("program_manager"));
        Assert.All(writes, AssertSuccess);
        Assert.Equal(writes[0].Value!.Id, writes[1].Value!.Id);
        await using var verify = Context(fixture.MigratorConnectionString);
        var rows = await verify.RaciMatrices.Where(matrix => matrix.WbsNodeId == node.Id).ToListAsync();
        var stored = Assert.Single(rows);
        Assert.Contains(Assert.Single(stored.ResponsibleRoleCodes), new[] { "supervisor", "program_manager" });
        await using var connection = new NpgsqlConnection(fixture.MigratorConnectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand("SELECT count(*) FROM audit.events WHERE entity_type='raci_matrix' AND entity_id=@id", connection);
        count.Parameters.AddWithValue("id", stored.Id);
        Assert.Equal(2L, await count.ExecuteScalarAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Matrix_reference_and_node_retirement_race_preserves_link_integrity(bool retireFirst)
    {
        var node = await SeedNodeAsync();
        await using var insert = Context(fixture.MigratorConnectionString);
        await using var retire = Context(fixture.MigratorConnectionString);
        await using var insertTransaction = await insert.Database.BeginTransactionAsync();
        await using var retireTransaction = await retire.Database.BeginTransactionAsync();
        var retiring = await retire.WbsNodes.AsTracking().SingleAsync(row => row.Id == node.Id);
        Assert.True(retiring.SoftDelete(new SystemClock().UtcNow, ActorId).IsSuccess);
        insert.RaciMatrices.Add(RaciMatrix.Create(new SystemClock(), ActorId, node.Id, Decision, ["supervisor"], [], [], []).Value);
        DbUpdateException error;
        if (retireFirst)
        {
            Assert.Equal(1, await retire.SaveChangesAsync());
            var pending = insert.SaveChangesAsync();
            await retireTransaction.CommitAsync();
            error = await Assert.ThrowsAsync<DbUpdateException>(async () => await pending);
            await insertTransaction.RollbackAsync();
        }
        else
        {
            Assert.Equal(1, await insert.SaveChangesAsync());
            var pending = retire.SaveChangesAsync();
            await insertTransaction.CommitAsync();
            error = await Assert.ThrowsAsync<DbUpdateException>(async () => await pending);
            await retireTransaction.RollbackAsync();
        }

        Assert.Equal(retireFirst ? "ck_raci_active_node" : "ck_wbs_raci_in_use", Assert.IsType<PostgresException>(error.InnerException).ConstraintName);
    }

    [Theory]
    [InlineData("responsible_role_codes", "ARRAY[]::text[]")]
    [InlineData("accountable_role_codes", "ARRAY['supervisor','program_manager']::text[]")]
    [InlineData("consulted_role_codes", "ARRAY['bad role']::text[]")]
    [InlineData("informed_role_codes", "ARRAY['auditor','auditor']::text[]")]
    [InlineData("responsible_role_codes", "ARRAY[NULL]::text[]")]
    public async Task Database_rejects_invalid_role_arrays(string column, string expression)
    {
        var node = await SeedNodeAsync();
        await using var app = Context(fixture.AppConnectionString);
        AssertSuccess(await PutAsync(new EfRaciStore(app, Writer()), node, ["supervisor"], [], [], []));
        await using var connection = new NpgsqlConnection(fixture.MigratorConnectionString);
        await connection.OpenAsync();
        // Column and expression are fixed theory constants; the identifier remains a SQL parameter.
        await using var command = new NpgsqlCommand($"UPDATE coding.raci_matrix SET {column}={expression} WHERE wbs_node_id=@node", connection);
        command.Parameters.AddWithValue("node", node.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }

    [Theory]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    public async Task Direct_matrix_write_rejects_stale_snapshot_isolation(IsolationLevel isolation)
    {
        var node = await SeedNodeAsync();
        await using var db = Context(fixture.MigratorConnectionString);
        await using var transaction = await db.Database.BeginTransactionAsync(isolation);
        db.RaciMatrices.Add(RaciMatrix.Create(new SystemClock(), ActorId, node.Id, Decision, ["supervisor"], [], [], []).Value);
        var error = await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.FeatureNotSupported, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        await transaction.RollbackAsync();
    }

    private async Task<WbsNode> SeedNodeAsync()
    {
        // The broader persistence suite deliberately creates historical/future audit chain tips.
        // Start this test's business transactions with a clean chain so the real writer accepts UTC now.
        await fixture.ResetAuditChainAsync();
        await using var db = Context(fixture.MigratorConnectionString);
        var level = await db.WbsLevels.SingleAsync(row => row.Id == WbsLevelCatalog.ProgramLevelId);
        var node = WbsNode.Create(new SystemClock(), ActorId, Guid.NewGuid().ToString("N"), level, null, null,
            Guid.NewGuid(), Guid.NewGuid(), "گره آزمون ماتریس " + Guid.NewGuid().ToString("N"), 1m, 0, DataClassification.Normal, CodingTestUnits.UnitId).Value;
        db.WbsNodes.Add(node);
        await db.SaveChangesAsync();
        return node;
    }

    private static Task<Result<RaciMatrix?>> ReadAsync(EfRaciStore store, WbsNode node, RlsSessionContext? session = null) =>
        store.ExecuteAsync(session ?? Session(node), node.Id, Decision,
            (_, _, matrix) => Result.Success(matrix), (_, _) => null, false);

    private static Task<Result<RaciMatrix?>> PutAsync(EfRaciStore store, WbsNode node,
        IReadOnlyList<string> responsible, IReadOnlyList<string> accountable,
        IReadOnlyList<string> consulted, IReadOnlyList<string> informed, string decision = Decision)
    {
        string? before = null;
        return store.ExecuteAsync(Session(node), node.Id, decision, (_, _, current) =>
        {
            before = current is null ? null : string.Join(',', current.ResponsibleRoleCodes);
            if (current is null)
            {
                var created = RaciMatrix.Create(new SystemClock(), ActorId, node.Id, decision, responsible, accountable, consulted, informed);
                return created.IsSuccess ? Result.Success<RaciMatrix?>(created.Value) : Result.Failure<RaciMatrix?>(created.Error);
            }

            var replaced = current.ReplaceRoles(responsible, accountable, consulted, informed);
            return replaced.IsSuccess ? Result.Success<RaciMatrix?>(current) : Result.Failure<RaciMatrix?>(replaced.Error);
        }, (storedNode, matrix) => new AuditEventDraft(ActorId, "program_manager", AuditActions.Change, "raci_matrix",
            matrix!.Id, storedNode.SubprojectId, storedNode.ClassificationCode, null, null,
            [AuditChangeField.Value("responsible_roles", before, string.Join(',', matrix.ResponsibleRoleCodes))]), true);
    }

    private static RlsSessionContext Session(WbsNode node) => new(ActorId, [node.SubprojectId], "normal");

    private static void AssertSuccess(Result<RaciMatrix?> result) =>
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : string.Empty);
    private CodingDbContext Context(string connection) => new(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connection).Options);
    private IAuditEventWriter Writer() => new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock());

    private sealed class FailingAuditWriter : IAuditEventWriter
    {
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<AuditEventReceipt>(new Error("test.audit_failure", "آزمون شکست ممیزی")));

        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) =>
            AppendAsync(draft, cancellationToken);
    }
}
