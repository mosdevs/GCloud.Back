using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class PublishedFactLifecycleTests
{
    private sealed class SampleFact : PublishedFact
    {
        private SampleFact(
            Guid id,
            string businessCode,
            Instant createdAt,
            Guid createdBy,
            Instant validFrom)
            : base(id, businessCode, createdAt, createdBy, validFrom, validTo: null)
        {
        }

        public static SampleFact Draft(IClock clock, string code, Instant validFrom)
        {
            var identity = NewIdentity(clock, code);
            Assert.True(identity.IsSuccess);
            var (id, createdAt) = identity.Value;
            return new SampleFact(id, code, createdAt, Guid.CreateVersion7(), validFrom);
        }

        public Result<SampleFact> CreateCorrection(IClock clock, string bodyCode)
        {
            var draft = Draft(clock, bodyCode, ValidFrom);
            var link = draft.LinkSupersedes(this);
            return link.IsFailure
                ? Result.Failure<SampleFact>(link.Error)
                : Result.Success(draft);
        }
    }

    [Fact]
    public void RenameBusinessCode_fails_after_publish()
    {
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        var fact = SampleFact.Draft(clock, "N-1", clock.UtcNow);
        Assert.True(fact.Publish(clock.UtcNow).IsSuccess);

        Entity asEntity = fact;
        var rename = asEntity.RenameBusinessCode("N-2");

        Assert.True(rename.IsFailure);
        Assert.Equal(CommonErrors.PublishedFactImmutableCode, rename.Error.Code);
    }

    [Fact]
    public void Publish_rejects_correction_draft_without_closing_prior()
    {
        var day0 = Instant.FromUtc(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var day1 = Instant.FromUtc(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var prior = SampleFact.Draft(new FixedClock(day0), "N-1", day0);
        Assert.True(prior.Publish(day0).IsSuccess);

        var correction = prior.CreateCorrection(new FixedClock(day1), "N-1");
        Assert.True(correction.IsSuccess);

        var publishAlone = correction.Value.Publish(day1);
        Assert.True(publishAlone.IsFailure);
        Assert.Equal(CommonErrors.CorrectionRequiresOpenPriorCode, publishAlone.Error.Code);
        Assert.Null(prior.RecordedTo);
    }

    [Fact]
    public void PublishAsCorrectionOf_closes_prior_and_publishes_new_row()
    {
        var day0 = Instant.FromUtc(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var day1 = Instant.FromUtc(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var prior = SampleFact.Draft(new FixedClock(day0), "N-1", day0);
        Assert.True(prior.Publish(day0).IsSuccess);

        var correction = prior.CreateCorrection(new FixedClock(day1), "N-1").Value;
        Assert.True(correction.PublishAsCorrectionOf(prior, day1).IsSuccess);
        Assert.Equal(day1, prior.RecordedTo);
        Assert.Equal(prior.Id, correction.SupersedesId);
        Assert.Equal(day1, correction.RecordedAt);
    }
}
