using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;

namespace GovCloud.Modules.Coding.Application;

internal static class CodingMappers
{
    public static WbsLevelView ToView(WbsLevelDefinition level) =>
        new(
            level.Id,
            level.BusinessCode,
            level.Title,
            level.AllowedParentLevelIds.ToArray(),
            level.AcceptsActivities,
            level.IsSystemDefault,
            level.IsActive);

    public static WbsNodeView ToView(WbsNode node) =>
        new(
            node.Id,
            node.BusinessCode,
            node.ProgramId,
            node.SubprojectId,
            node.ParentId,
            node.LevelId,
            node.Title,
            node.Weight,
            node.SortOrder,
            node.ClassificationCode,
            node.IsActive,
            node.ResponsibleUnitId,
            node.Description,
            node.Objective,
            node.ScopeDescription,
            node.ProjectType,
            node.ExecutionStatus);
}
