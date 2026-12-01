namespace GovCloud.SharedKernel.Persistence;

[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class ColumnDescriptionAttribute(string persianText) : Attribute
{
    public string PersianText { get; } = persianText;
}
