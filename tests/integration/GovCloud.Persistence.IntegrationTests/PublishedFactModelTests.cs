using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests;

public sealed class PublishedFactModelTests
{
    [Fact]
    public void AsOf_sql_retains_other_named_filters_and_temporal_deletion_predicate()
    {
        using var context = new AuthorizedLabContext(
            new DbContextOptionsBuilder<AuthorizedLabContext>().UseNpgsql("Host=localhost;Database=unused").Options,
            Guid.NewGuid());

        var sql = context.Notes.AsOf(Instant.FromUtc(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))).ToQueryString();

        Assert.Contains("created_by =", sql, StringComparison.Ordinal);
        Assert.Contains("deleted_at IS NULL OR", sql, StringComparison.Ordinal);
        Assert.Contains("< l.deleted_at", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Published_fact_conventions_enforce_stale_closure_and_single_published_successor()
    {
        using var context = new LabDbContext(
            new DbContextOptionsBuilder<LabDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);
        var entity = context.Model.FindEntityType(typeof(LabNote))!;

        Assert.True(entity.FindProperty(nameof(PublishedFact.RecordedTo))!.IsConcurrencyToken);
        var successorIndex = Assert.Single(entity.GetIndexes());
        Assert.True(successorIndex.IsUnique);
        Assert.Equal(nameof(PublishedFact.SupersedesId), Assert.Single(successorIndex.Properties).Name);
        Assert.Equal("recorded_at IS NOT NULL", successorIndex.GetFilter());
    }
}
