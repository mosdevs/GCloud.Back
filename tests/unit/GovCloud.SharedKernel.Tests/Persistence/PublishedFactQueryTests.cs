using System.Reflection;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class PublishedFactQueryTests
{
  private sealed class StubFact : PublishedFact
  {
    private StubFact()
    {
    }

    public static StubFact Create(
      Instant validFrom,
      Instant? validTo,
      Instant? recordedAt,
      Instant? recordedTo)
    {
      var fact = new StubFact();
      Set(nameof(ValidFrom), validFrom);
      Set(nameof(ValidTo), validTo);
      Set(nameof(RecordedAt), recordedAt);
      Set(nameof(RecordedTo), recordedTo);
      return fact;

      void Set(string propertyName, object? value) =>
        typeof(PublishedFact).GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public)!
          .SetValue(fact, value);
    }
  }

  [Fact]
  public void AsOfPredicate_selects_open_published_row_for_timestamp()
  {
    var day0 = Instant.FromUtc(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var day1 = Instant.FromUtc(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
    var day2 = Instant.FromUtc(new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));

    var prior = StubFact.Create(day0, validTo: null, day0, recordedTo: day1);
    var current = StubFact.Create(day0, validTo: null, day1, recordedTo: null);

    var endOfDay0 = Instant.FromUtc(new DateTime(2026, 1, 1, 23, 0, 0, DateTimeKind.Utc));
    var facts = new PublishedFact[] { prior, current };
    var predicate = PublishedFactQuery.AsOfPredicate<PublishedFact>(endOfDay0);

    var asOfYesterday = facts.AsQueryable().Where(predicate).ToList();
    Assert.Single(asOfYesterday);
    Assert.Same(prior, asOfYesterday[0]);

    var predicateToday = PublishedFactQuery.AsOfPredicate<PublishedFact>(day2);
    var asOfToday = facts.AsQueryable().Where(predicateToday).ToList();
    Assert.Single(asOfToday);
    Assert.Same(current, asOfToday[0]);
  }
}