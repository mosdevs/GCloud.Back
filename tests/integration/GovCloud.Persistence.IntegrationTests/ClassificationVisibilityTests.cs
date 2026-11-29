using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ClassificationVisibilityTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0620-0000-7000-8000-0000000000aa");
    private static readonly Guid UserId = Guid.Parse("019a0620-0000-7000-8000-0000000000bb");
    private static readonly Guid SubprojectA = Guid.Parse("019a0620-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0620-0000-7000-8000-0000000000b2");
    private static readonly Guid NormalId = Guid.Parse("019a0620-0000-7000-8000-000000000011");
    private static readonly Guid InternalId = Guid.Parse("019a0620-0000-7000-8000-000000000022");
    private static readonly Guid ConfidentialId = Guid.Parse("019a0620-0000-7000-8000-000000000033");
    private static readonly Guid OtherConfidentialId = Guid.Parse("019a0620-0000-7000-8000-000000000044");
    private static readonly DateTime CreatedAt = new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Undefined_classification_cannot_be_stored_on_the_lab_row()
    {
        var clock = new FixedClock(Instant.FromUtc(CreatedAt));
        var created = LabProjectRow.Create(clock, ActorId, "LAB-BAD", SubprojectA, default);
        Assert.Equal(CommonErrors.RequiredFieldCode, created.Error.Code);
    }

    [Fact]
    public async Task Ordinary_user_cannot_see_confidential_in_list_or_get_and_a_higher_ceiling_can()
    {
        await InsertAsync(NormalId, SubprojectA, "CLS-N", DataClassification.NormalCode);
        await InsertAsync(InternalId, SubprojectA, "CLS-I", DataClassification.InternalCode);
        await InsertAsync(ConfidentialId, SubprojectA, "CLS-C", DataClassification.ConfidentialCode);
        await InsertAsync(OtherConfidentialId, SubprojectB, "CLS-OTHER", DataClassification.ConfidentialCode);

        var stored = await LoadSubprojectAsync(SubprojectA);
        var ordinary = DataClassification.ForSessionCeiling(string.Empty);
        var ordinaryList = ClassifiedRecordAccess.List(stored, ordinary, row => row.Classification);
        Assert.Equal([NormalId], ordinaryList.Select(row => row.Id).ToArray());
        Assert.Null(ClassifiedRecordAccess.GetById(stored, ConfidentialId, ordinary, row => row.Id, row => row.Classification));
        Assert.Null(ClassifiedRecordAccess.GetById(stored, InternalId, ordinary, row => row.Id, row => row.Classification));
        Assert.Equal(NormalId, ClassifiedRecordAccess.GetById(stored, NormalId, ordinary, row => row.Id, row => row.Classification)!.Id);

        var confidentialCeiling = DataClassification.ForSessionCeiling("محرمانه");
        var visible = ClassifiedRecordAccess.List(stored, confidentialCeiling, row => row.Classification);
        AssertSameIds([NormalId, InternalId, ConfidentialId], visible.Select(row => row.Id).ToArray());
        Assert.Equal(
            ConfidentialId,
            ClassifiedRecordAccess.GetById(stored, ConfidentialId, confidentialCeiling, row => row.Id, row => row.Classification)!.Id);

        AssertSameIds([NormalId], await SelectIdsAsync(string.Empty));
        AssertSameIds([NormalId], await SelectIdsAsync("normal"));
        AssertSameIds([NormalId], await SelectIdsAsync("not-a-level"));
        AssertSameIds([NormalId, InternalId], await SelectIdsAsync("internal"));
        AssertSameIds([NormalId, InternalId], await SelectIdsAsync("داخلی"));
        AssertSameIds([NormalId, InternalId, ConfidentialId], await SelectIdsAsync("confidential"));
        AssertSameIds([NormalId, InternalId, ConfidentialId], await SelectIdsAsync("محرمانه"));

        Assert.Null(await SelectIdAsync("normal", ConfidentialId));
        Assert.Null(await SelectIdAsync(string.Empty, ConfidentialId));
        Assert.Equal(ConfidentialId, await SelectIdAsync("محرمانه", ConfidentialId));
        Assert.Equal(InternalId, await SelectIdAsync("internal", InternalId));
        Assert.Null(await SelectIdAsync("confidential", OtherConfidentialId));

        await AssertPromotionBlockedAsync();
    }

    private static void AssertSameIds(IEnumerable<Guid> expected, IEnumerable<Guid> actual) =>
        Assert.Equal(expected.OrderBy(id => id).ToArray(), actual.OrderBy(id => id).ToArray());

    private async Task AssertPromotionBlockedAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            transaction,
            new RlsSessionContext(UserId, [SubprojectA], "normal"));
        await using var update = new NpgsqlCommand(
            """
            UPDATE lab.lab_project_row
            SET classification_code = 'confidential'
            WHERE id = @id
            """,
            connection,
            transaction);
        update.Parameters.AddWithValue("id", NormalId);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }

    private async Task<List<LabProjectRow>> LoadSubprojectAsync(Guid subprojectId)
    {
        await using var context = CreateContext(fixture.MigratorConnectionString);
        return await context.ProjectRows
            .Where(row => row.SubprojectId == subprojectId)
            .OrderBy(row => row.Id)
            .ToListAsync();
    }

    private async Task<Guid[]> SelectIdsAsync(string ceiling)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            transaction,
            new RlsSessionContext(UserId, [SubprojectA], ceiling));
        await using var command = new NpgsqlCommand(
            """
            SELECT id
            FROM lab.lab_project_row
            WHERE subproject_id = @subproject_id
            ORDER BY id
            """,
            connection,
            transaction);
        command.Parameters.AddWithValue("subproject_id", SubprojectA);
        var ids = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids.ToArray();
    }

    private async Task<Guid?> SelectIdAsync(string ceiling, Guid id)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            transaction,
            new RlsSessionContext(UserId, [SubprojectA], ceiling));
        await using var command = new NpgsqlCommand(
            "SELECT id FROM lab.lab_project_row WHERE id = @id",
            connection,
            transaction);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync();
        return result is Guid found ? found : null;
    }

    private async Task InsertAsync(Guid id, Guid subprojectId, string businessCode, string classificationCode)
    {
        await using var connection = new NpgsqlConnection(fixture.MigratorConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO lab.lab_project_row
                (id, business_code, created_at, created_by, subproject_id, classification_code)
            VALUES
                (@id, @business_code, @created_at, @created_by, @subproject_id, @classification_code)
            """,
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("business_code", businessCode);
        command.Parameters.AddWithValue("created_at", CreatedAt);
        command.Parameters.AddWithValue("created_by", ActorId);
        command.Parameters.AddWithValue("subproject_id", subprojectId);
        command.Parameters.AddWithValue("classification_code", classificationCode);
        _ = await command.ExecuteNonQueryAsync();
    }

    private LabDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<LabDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(LabModuleMigrations).Assembly.GetName().Name))
            .Options;
        return new LabDbContext(options);
    }
}
