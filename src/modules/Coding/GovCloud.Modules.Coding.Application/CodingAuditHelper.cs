using System.Globalization;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;

namespace GovCloud.Modules.Coding.Application;

internal static class CodingAuditHelper
{
    public const string LevelEntityType = "wbs_level_definition";
    public const string NodeEntityType = "wbs_node";
    public const string UnspecifiedRole = "unspecified";

    public static string ResolveActiveRole(AuthorizationSubject subject)
    {
        var assignments = subject.Assignments;
        if (assignments is null || assignments.Count != 1 || string.IsNullOrWhiteSpace(assignments[0].RoleCode))
        {
            return UnspecifiedRole;
        }

        return assignments[0].RoleCode;
    }

    public static AuditEventDraft CreateLevelChangeDraft(
        CodingActorContext actor,
        Guid entityId,
        IReadOnlyList<AuditChangeField> changes) =>
        new(
            actor.Subject.UserAccountId,
            ResolveActiveRole(actor.Subject),
            AuditActions.Change,
            LevelEntityType,
            entityId,
            SubprojectId: null,
            DataClassification.Normal.Code,
            actor.ClientIp,
            actor.TraceId,
            changes);

    public static AuditEventDraft CreateNodeChangeDraft(
        CodingActorContext actor,
        WbsNode node,
        IReadOnlyList<AuditChangeField> changes) =>
        new(
            actor.Subject.UserAccountId,
            ResolveActiveRole(actor.Subject),
            AuditActions.Change,
            NodeEntityType,
            node.Id,
            node.SubprojectId,
            node.ClassificationCode,
            actor.ClientIp,
            actor.TraceId,
            changes);

    public static AuditEventDraft CreateNodeConfidentialViewDraft(
        CodingActorContext actor,
        WbsNode node) =>
        new(
            actor.Subject.UserAccountId,
            ResolveActiveRole(actor.Subject),
            AuditActions.ConfidentialView,
            NodeEntityType,
            node.Id,
            node.SubprojectId,
            DataClassification.Confidential.Code,
            actor.ClientIp,
            actor.TraceId,
            []);

    public static AuditChangeField Field(string name, string? before, string? after, bool isConfidential) =>
        isConfidential
            ? AuditChangeField.Confidential(name)
            : AuditChangeField.Value(name, before, after);

    public static string FormatDecimal(decimal value) =>
        value.ToString(CultureInfo.InvariantCulture);

    public static string FormatInt(int value) =>
        value.ToString(CultureInfo.InvariantCulture);

    public static string FormatBool(bool value) =>
        value ? "true" : "false";
}
