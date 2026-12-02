namespace GovCloud.Modules.Coding.Application;

public sealed record RaciRoles(
    IReadOnlyList<string>? ResponsibleRoleCodes,
    IReadOnlyList<string>? AccountableRoleCodes,
    IReadOnlyList<string>? ConsultedRoleCodes,
    IReadOnlyList<string>? InformedRoleCodes);
