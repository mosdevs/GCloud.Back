using System.Linq.Expressions;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Persistence;

public static class PublishedFactQuery
{
    public static Expression<Func<T, bool>> AsOfPredicate<T>(Instant asOf)
        where T : PublishedFact =>
        fact => fact.RecordedAt != null
            && fact.RecordedAt <= asOf
            && (fact.RecordedTo == null || asOf < fact.RecordedTo)
            && (fact.DeletedAt == null || asOf < fact.DeletedAt)
            && fact.ValidFrom <= asOf
            && (fact.ValidTo == null || asOf < fact.ValidTo);
}
