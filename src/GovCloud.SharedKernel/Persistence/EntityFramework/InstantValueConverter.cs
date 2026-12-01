using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GovCloud.SharedKernel.Persistence.EntityFramework;

public sealed class InstantValueConverter : ValueConverter<Instant, DateTime>
{
    public InstantValueConverter()
        : base(
            instant => instant.UtcDateTime,
            value => Instant.FromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc)))
    {
    }
}
