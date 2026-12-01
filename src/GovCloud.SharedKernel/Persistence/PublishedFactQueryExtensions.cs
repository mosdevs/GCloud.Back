using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.SharedKernel.Persistence;

public static class PublishedFactQueryExtensions
{
    public static IQueryable<T> AsOf<T>(this IQueryable<T> query, Instant asOf)
        where T : PublishedFact =>
        query.IgnoreQueryFilters([QueryFilterNames.SoftDelete])
            .Where(PublishedFactQuery.AsOfPredicate<T>(asOf));
}
