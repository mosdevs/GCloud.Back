using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Persistence;

public static class PublishedFactQueryExtensions
{
    public static IQueryable<T> AsOf<T>(this IQueryable<T> query, Instant asOf)
        where T : PublishedFact =>
        query.Where(PublishedFactQuery.AsOfPredicate<T>(asOf));
}