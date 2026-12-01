namespace GovCloud.SharedKernel.Persistence;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EntityDescriptionAttribute(string persianText) : Attribute
{
    public string PersianText { get; } = persianText;
}
