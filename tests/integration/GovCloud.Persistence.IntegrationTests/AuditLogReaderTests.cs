using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class AuditLogReaderTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Query_combines_scope_classification_actor_action_half_open_time_and_cursor()
    {
        await fixture.ResetAuditChainAsync();
        var now = DateTimeOffset.UtcNow;
        var clock = new TestClock(new Instant(now));
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), clock);
        var actor = Guid.NewGuid();
        var subproject = Guid.NewGuid();
        async Task Append(Guid? scope, string classification, string action, Guid who)
        {
            var result = await writer.AppendAsync(new(who, "test", action, "test", null, scope, classification, null, null, []));
            Assert.True(result.IsSuccess);
        }

        await Append(subproject, "normal", "test.read", actor);
        await Append(subproject, "normal", "test.read", actor);
        await Append(Guid.NewGuid(), "normal", "test.read", actor);
        await Append(subproject, "confidential", "test.read", actor);
        await Append(null, "normal", "test.read", actor);
        await Append(subproject, "normal", "test.other", actor);
        await Append(subproject, "normal", "test.read", Guid.NewGuid());
        var reader = new NpgsqlAuditLogReader(fixture.AppConnectionString);
        var query = new AuditLogQuery(now.AddMinutes(-1), now.AddMinutes(1), actor, "test.read", Limit: 1);
        var access = new AuditLogAccess(subproject, false, ["normal"]);
        var first = await reader.ReadAsync(query, access);
        Assert.Equal(2, first.Count); // extra row signals next page
        Assert.All(first, e => { Assert.Equal(subproject, e.SubprojectId); Assert.Equal(actor, e.ActorId); Assert.Equal("normal", e.Classification); });
        var second = await reader.ReadAsync(query with { AfterSequence = first[0].Sequence }, access);
        Assert.Single(second);
        Assert.Equal(first[1].Id, second[0].Id);
        Assert.Empty(await reader.ReadAsync(query with { To = first[0].OccurredAt }, access));
        var globals = await reader.ReadAsync(query, new(null, true, ["normal"]));
        Assert.Null(Assert.Single(globals).SubprojectId);
    }

    private sealed class TestClock(Instant now) : IClock { public Instant UtcNow => now; }
}
