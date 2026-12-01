using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class EntityDescriptionRulesTests
{
    [EntityDescription("موجودیت نمونه")]
    public sealed class ValidSampleEntity : Entity
    {
        [ColumnDescription("نام")]
        public string Name { get; private set; } = string.Empty;
    }

    public sealed class MissingEntityDescriptionSample : Entity
    {
        [ColumnDescription("نام")]
        public string Name { get; private set; } = string.Empty;
    }

    [EntityDescription("english only")]
    public sealed class MissingPersianEntityDescriptionSample : Entity
    {
        [ColumnDescription("نام")]
        public string Name { get; private set; } = string.Empty;
    }

    [Fact]
    public void MissingPersianDescriptions_fails_for_invalid_entities()
    {
        var violations = EntityDescriptionRules.MissingPersianDescriptions(typeof(EntityDescriptionRulesTests).Assembly);

        Assert.Contains(violations, v => v.Contains(nameof(MissingEntityDescriptionSample), StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains(nameof(MissingPersianEntityDescriptionSample), StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.Contains(nameof(ValidSampleEntity), StringComparison.Ordinal));
    }
}
