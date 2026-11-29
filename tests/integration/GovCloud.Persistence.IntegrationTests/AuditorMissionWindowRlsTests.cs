using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Persistence.Rls;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class AuditorMissionWindowRlsTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Is_auditor_guc_follows_the_mission_flag_not_the_role()
    {
        var userId = Guid.Parse("019a0632-0000-7000-8000-0000000000aa");
        var programId = Guid.Parse("019a0632-0000-7000-8000-0000000000a1");
        var subprojectId = Guid.Parse("019a0632-0000-7000-8000-0000000000b1");
        var assignment = new RoleAssignmentView(
            Guid.Parse("019a0632-0000-7000-8000-0000000000c1"),
            Guid.Parse("019a0632-0000-7000-8000-0000000000c2"),
            WellKnownRoleCodes.Auditor,
            false,
            ScopeKindDto.Program,
            [programId],
            true);
        var inside = new AuthorizationSubject(userId, AccountKindDto.Human, true, [assignment], AuditorMissionActive: true);
        var outside = new AuthorizationSubject(userId, AccountKindDto.Human, true, [assignment]);

        Assert.True(AuditorRlsSession.IsEffective(inside));
        Assert.False(AuditorRlsSession.IsEffective(outside));

        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            transaction,
            new RlsSessionContext(userId, [subprojectId], "internal", AuditorRlsSession.IsEffective(outside)));
        Assert.Equal("false", await ReadAuditorFlagAsync(connection, transaction));

        await RlsSessionApplicator.Instance.ApplyAsync(
            connection,
            transaction,
            new RlsSessionContext(userId, [subprojectId], "internal", AuditorRlsSession.IsEffective(inside)));
        Assert.Equal("true", await ReadAuditorFlagAsync(connection, transaction));
    }

    private static async Task<string> ReadAuditorFlagAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        await using var command = new NpgsqlCommand(
            "SELECT current_setting('govcloud.is_auditor', true)",
            connection,
            transaction);
        var value = await command.ExecuteScalarAsync();
        return value as string ?? string.Empty;
    }
}
