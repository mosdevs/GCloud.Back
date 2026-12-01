using Microsoft.EntityFrameworkCore;

namespace GovCloud.SharedKernel.Persistence.EntityFramework;

public static class AuditorQuery
{
    public static IQueryable<T> IncludeDeleted<T>(this IQueryable<T> query)
        where T : Entity =>
        query.IgnoreQueryFilters([QueryFilterNames.SoftDelete]);
}
