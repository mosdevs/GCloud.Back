using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class LabTemporalPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task AsOf_restores_history_before_deletion_and_retains_other_named_filters()
    {
        var actor = Guid.NewGuid();
        var publishedAt = At(1);
        var correctedAt = At(2);
        var deletedAt = At(3);
        Guid priorId;
        Guid correctionId;
        await using (var seed = CreateContext())
        {
            var prior = NewNote(actor, "original", publishedAt);
            var correction = LabNote.CreateCorrectionDraft(
                prior, new FixedClock(correctedAt), actor, "correction", "corrected", publishedAt).Value;
            Assert.True(correction.PublishAsCorrectionOf(prior, correctedAt).IsSuccess);
            Assert.True(prior.SoftDelete(deletedAt, actor).IsSuccess);
            Assert.True(correction.SoftDelete(deletedAt, actor).IsSuccess);
            var unauthorized = NewNote(Guid.NewGuid(), "other-actor", publishedAt);
            var unpublished = LabNote.Draft(new FixedClock(publishedAt), actor, "draft", "draft", publishedAt).Value;
            var future = NewNote(actor, "future", At(4));
            seed.Notes.AddRange(prior, correction, unauthorized, unpublished, future);
            await seed.SaveChangesAsync();
            priorId = prior.Id;
            correctionId = correction.Id;
        }

        await using var context = new AuthorizedLabContext(
            new DbContextOptionsBuilder<AuthorizedLabContext>().UseNpgsql(fixture.ConnectionString).Options, actor);
        Assert.Equal(priorId, (await context.Notes.AsOf(publishedAt).SingleAsync()).Id);
        Assert.Equal(correctionId, (await context.Notes.AsOf(correctedAt).SingleAsync()).Id);
        Assert.Empty(await context.Notes.AsOf(deletedAt).ToListAsync());
        Assert.Empty(await context.Notes.AsOf(At(0)).ToListAsync());
        Assert.Empty(await context.Notes.Where(note => note.Id == priorId).AsOf(correctedAt).ToListAsync());
        Assert.Equal(4, await context.Notes.IncludeDeleted().CountAsync());
    }

    [Fact]
    public async Task Competing_contexts_cannot_publish_two_successors_or_partially_save_the_loser()
    {
        var actor = Guid.NewGuid();
        var publishedAt = At(1);
        var correctedAt = At(2);
        Guid priorId;
        await using (var seed = CreateContext())
        {
            var prior = NewNote(actor, "race", publishedAt);
            priorId = prior.Id;
            seed.Add(prior);
            await seed.SaveChangesAsync();
        }

        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();
        var firstPrior = await firstContext.Notes.AsTracking().SingleAsync(note => note.Id == priorId);
        var secondPrior = await secondContext.Notes.AsTracking().SingleAsync(note => note.Id == priorId);
        var first = Correction(firstPrior, actor, correctedAt, "candidate-a");
        var second = Correction(secondPrior, actor, At(3), "candidate-b");
        firstContext.Add(first);
        secondContext.Add(second);
        var outcomes = await Task.WhenAll(TrySaveAsync(firstContext), TrySaveAsync(secondContext));
        var error = Assert.IsAssignableFrom<DbUpdateException>(Assert.Single(outcomes, outcome => outcome is not null));
        Assert.Single(outcomes, outcome => outcome is null);
        var winner = outcomes[0] is null ? first : second;
        var loser = outcomes[0] is null ? second : first;
        Assert.True(error is DbUpdateConcurrencyException
            || error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation });

        await using var verify = CreateContext();
        Assert.Equal(winner.RecordedAt, (await verify.Notes.SingleAsync(note => note.Id == priorId)).RecordedTo);
        Assert.Equal(winner.Id, (await verify.Notes.AsOf(At(3)).SingleAsync(note => note.CreatedBy == actor)).Id);
        Assert.False(await verify.Notes.IncludeDeleted().AnyAsync(note => note.Id == loser.Id));
        Assert.Single(await verify.Notes.Where(note => note.SupersedesId == priorId).ToListAsync());
    }

    [Fact]
    public async Task Stale_predecessor_update_raises_optimistic_concurrency_conflict()
    {
        var actor = Guid.NewGuid();
        Guid priorId;
        await using (var seed = CreateContext())
        {
            var prior = NewNote(actor, "stale", At(1));
            priorId = prior.Id;
            seed.Add(prior);
            await seed.SaveChangesAsync();
        }

        await using var winner = CreateContext();
        await using var stale = CreateContext();
        var priorA = await winner.Notes.AsTracking().SingleAsync(note => note.Id == priorId);
        var priorB = await stale.Notes.AsTracking().SingleAsync(note => note.Id == priorId);
        winner.Add(Correction(priorA, actor, At(2), "first"));
        _ = Correction(priorB, actor, At(3), "not-added");
        await winner.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
    }

    [Fact]
    public async Task Multiple_drafts_are_permitted_but_duplicate_published_successors_are_rejected()
    {
        var actor = Guid.NewGuid();
        await using var context = CreateContext();
        var prior = NewNote(actor, "unique", At(1));
        context.Add(prior);
        await context.SaveChangesAsync();
        var first = LabNote.CreateCorrectionDraft(prior, new FixedClock(At(2)), actor, "draft-a", "a", At(1)).Value;
        var second = LabNote.CreateCorrectionDraft(prior, new FixedClock(At(2)), actor, "draft-b", "b", At(1)).Value;
        context.AddRange(first, second);
        await context.SaveChangesAsync();

        await using var detachedContext = CreateContext();
        var stalePrior = await detachedContext.Notes.SingleAsync(note => note.Id == prior.Id);
        Assert.True(first.PublishAsCorrectionOf(prior, At(2)).IsSuccess);
        Assert.True(first.SoftDelete(At(3), actor).IsSuccess);
        await context.SaveChangesAsync();
        Assert.True(second.PublishAsCorrectionOf(stalePrior, At(4)).IsSuccess);
        // Even if a caller fails to attach the predecessor update, the database index protects history.
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
    }

    private LabDbContext CreateContext() => new(
        new DbContextOptionsBuilder<LabDbContext>().UseNpgsql(fixture.ConnectionString).Options);

    private static async Task<DbUpdateException?> TrySaveAsync(LabDbContext context)
    {
        try
        {
            await context.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException exception)
        {
            return exception;
        }
    }

    private static LabNote NewNote(Guid actor, string code, Instant at)
    {
        var note = LabNote.Draft(new FixedClock(at), actor, code, code, at).Value;
        Assert.True(note.Publish(at).IsSuccess);
        return note;
    }

    private static LabNote Correction(LabNote prior, Guid actor, Instant at, string code)
    {
        var correction = LabNote.CreateCorrectionDraft(prior, new FixedClock(at), actor, code, code, prior.ValidFrom).Value;
        Assert.True(correction.PublishAsCorrectionOf(prior, at).IsSuccess);
        return correction;
    }

    private static Instant At(int day) => Instant.FromUtc(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(day));
}

internal sealed class AuthorizedLabContext(DbContextOptions<AuthorizedLabContext> options, Guid actor)
    : GovCloudDbContext(options, "lab")
{
    public DbSet<LabNote> Notes => Set<LabNote>();

    public Guid VisibleActor { get; } = actor;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<LabNote>().HasQueryFilter("Authorization", note => note.CreatedBy == VisibleActor);
        ApplyGovCloudConventions(modelBuilder);
    }
}
