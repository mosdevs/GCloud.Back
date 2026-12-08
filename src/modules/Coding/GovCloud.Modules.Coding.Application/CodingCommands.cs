using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Persistence.Rls;

namespace GovCloud.Modules.Coding.Application;

public sealed record CodingActorContext(
    AuthorizationSubject Subject,
    RlsSessionContext RlsSession,
    string? ClientIp,
    string? TraceId);

public sealed record CreateWbsLevelCommand(
    string Code,
    string Title,
    IReadOnlyList<Guid>? AllowedParentLevelIds,
    bool AcceptsActivities);

public sealed record UpdateWbsLevelCommand(
    Guid LevelId,
    string Title,
    IReadOnlyList<Guid>? AllowedParentLevelIds,
    bool AcceptsActivities,
    bool IsActive);

public sealed record CreateWbsNodeCommand(
    string BusinessCode,
    Guid LevelId,
    Guid? ParentId,
    Guid ProgramId,
    Guid SubprojectId,
    string Title,
    decimal Weight,
    int SortOrder,
    string ClassificationCode,
    Guid ResponsibleUnitId,
    string? Description = null,
    string? Objective = null,
    string? ScopeDescription = null,
    string? ProjectType = null,
    string? ExecutionStatus = null);

public sealed record UpdateWbsNodeCommand(
    Guid NodeId,
    string Title,
    decimal Weight,
    int SortOrder,
    string ClassificationCode,
    bool IsActive,
    Guid ResponsibleUnitId,
    string? Description = null,
    string? Objective = null,
    string? ScopeDescription = null,
    string? ProjectType = null,
    string? ExecutionStatus = null);
