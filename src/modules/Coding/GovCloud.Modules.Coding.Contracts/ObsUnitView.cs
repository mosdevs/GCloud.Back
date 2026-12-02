namespace GovCloud.Modules.Coding.Contracts;

public sealed record ObsUnitView(Guid Id, string Code, string Title, Guid? ParentId, bool IsActive);
