using GovCloud.SharedKernel.Classification;

namespace GovCloud.SharedKernel.Tests.Classification;

public sealed class ClassificationAccessTests
{
    private static readonly Guid NormalId = Guid.Parse("019a0620-0000-7000-8000-000000000011");
    private static readonly Guid InternalId = Guid.Parse("019a0620-0000-7000-8000-000000000022");
    private static readonly Guid ConfidentialId = Guid.Parse("019a0620-0000-7000-8000-000000000033");
    private static readonly Guid UndefinedId = Guid.Parse("019a0620-0000-7000-8000-000000000044");

    [Fact]
    public void Ordinary_ceiling_hides_confidential_and_internal_rows_in_list_and_get()
    {
        var rows = Sample();
        var ceiling = DataClassification.ForSessionCeiling(null);

        Assert.Equal(DataClassification.Normal, ceiling);
        Assert.Equal(DataClassification.Normal, DataClassification.ForSessionCeiling("   "));
        Assert.Equal(DataClassification.Normal, DataClassification.ForSessionCeiling("not-a-level"));

        var listed = ClassifiedRecordAccess.List(rows, ceiling, row => row.Classification);
        Assert.Equal([NormalId], listed.Select(row => row.Id).ToArray());

        Assert.Equal(NormalId, ClassifiedRecordAccess.GetById(rows, NormalId, ceiling, row => row.Id, row => row.Classification)!.Id);
        Assert.Null(ClassifiedRecordAccess.GetById(rows, InternalId, ceiling, row => row.Id, row => row.Classification));
        Assert.Null(ClassifiedRecordAccess.GetById(rows, ConfidentialId, ceiling, row => row.Id, row => row.Classification));
        Assert.Null(ClassifiedRecordAccess.GetById(rows, Guid.NewGuid(), ceiling, row => row.Id, row => row.Classification));
        Assert.Null(ClassifiedRecordAccess.GetById(rows, Guid.Empty, ceiling, row => row.Id, row => row.Classification));
    }

    [Fact]
    public void Sufficient_ceiling_sees_rows_at_or_below_that_rank()
    {
        var rows = Sample();

        Assert.Equal(DataClassification.Internal, DataClassification.ForSessionCeiling(" داخلی "));
        Assert.Equal(DataClassification.Confidential, DataClassification.ForSessionCeiling("محرمانه"));
        Assert.Equal(DataClassification.Confidential, DataClassification.ForSessionCeiling("CONFIDENTIAL"));

        var internalCeiling = DataClassification.ForSessionCeiling("internal");
        var internalList = ClassifiedRecordAccess.List(rows, internalCeiling, row => row.Classification);
        Assert.Equal([NormalId, InternalId], internalList.Select(row => row.Id).ToArray());
        Assert.Null(ClassifiedRecordAccess.GetById(rows, ConfidentialId, internalCeiling, row => row.Id, row => row.Classification));
        Assert.Equal(InternalId, ClassifiedRecordAccess.GetById(rows, InternalId, internalCeiling, row => row.Id, row => row.Classification)!.Id);

        var confidentialCeiling = DataClassification.Confidential;
        var confidentialList = ClassifiedRecordAccess.List(rows, confidentialCeiling, row => row.Classification);
        Assert.Equal([NormalId, InternalId, ConfidentialId], confidentialList.Select(row => row.Id).ToArray());
        Assert.Equal(
            ConfidentialId,
            ClassifiedRecordAccess.GetById(rows, ConfidentialId, confidentialCeiling, row => row.Id, row => row.Classification)!.Id);
        Assert.Null(ClassifiedRecordAccess.GetById(rows, UndefinedId, confidentialCeiling, row => row.Id, row => row.Classification));
    }

    [Fact]
    public void Codes_are_stable_and_ordered()
    {
        Assert.Equal(["confidential", "internal", "normal"], DataClassification.All.Select(level => level.Code).OrderBy(code => code, StringComparer.Ordinal).ToArray());
        Assert.Equal("عادی", DataClassification.Normal.PersianName);
        Assert.Equal("داخلی", DataClassification.Internal.PersianName);
        Assert.Equal("محرمانه", DataClassification.Confidential.PersianName);
        Assert.True(DataClassification.Normal.CompareTo(DataClassification.Internal) < 0);
        Assert.True(DataClassification.Internal.CompareTo(DataClassification.Confidential) < 0);
        Assert.True(DataClassification.Confidential.Allows(DataClassification.Normal));
        Assert.False(DataClassification.Normal.Allows(DataClassification.Confidential));
        Assert.False(DataClassification.Confidential.Allows(default));
        Assert.False(default(DataClassification).Allows(DataClassification.Normal));
    }

    private static Row[] Sample() =>
    [
        new Row(NormalId, DataClassification.Normal),
        new Row(InternalId, DataClassification.Internal),
        new Row(ConfidentialId, DataClassification.Confidential),
        new Row(UndefinedId, default),
    ];

    private sealed record Row(Guid Id, DataClassification Classification);
}
