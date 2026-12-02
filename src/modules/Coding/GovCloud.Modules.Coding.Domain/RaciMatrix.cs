using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Domain;

[EntityDescription("ماتریس مسئولیت فعالیت و نوع تصمیم")]
public sealed class RaciMatrix : Entity
{
    public const int MaxDecisionTypeLength = 64;
    public const int MaxRoleCodeLength = 100;
    public const int MaxRolesPerKind = 32;

    private readonly List<string> _responsibleRoleCodes = [];
    private readonly List<string> _accountableRoleCodes = [];
    private readonly List<string> _consultedRoleCodes = [];
    private readonly List<string> _informedRoleCodes = [];

    [ColumnDescription("شناسه گره ساختار شکست کار")]
    public Guid WbsNodeId { get; private set; }

    [ColumnDescription("کد نوع تصمیم؛ خالی برای خود فعالیت")]
    public string DecisionType { get; private set; } = string.Empty;

    [ColumnDescription("کد نقش‌های مسئول اجرا")]
    public IReadOnlyList<string> ResponsibleRoleCodes => _responsibleRoleCodes.AsReadOnly();

    [ColumnDescription("کد نقش پاسخگو؛ حداکثر یک نقش")]
    public IReadOnlyList<string> AccountableRoleCodes => _accountableRoleCodes.AsReadOnly();

    [ColumnDescription("کد نقش‌های مشورت‌شونده")]
    public IReadOnlyList<string> ConsultedRoleCodes => _consultedRoleCodes.AsReadOnly();

    [ColumnDescription("کد نقش‌های مطلع")]
    public IReadOnlyList<string> InformedRoleCodes => _informedRoleCodes.AsReadOnly();

    private RaciMatrix()
    {
    }

    private RaciMatrix(Guid id, Instant createdAt, Guid createdBy, Guid wbsNodeId, string decisionType)
        : base(id, $"{wbsNodeId:D}:{decisionType}", createdAt, createdBy)
    {
        WbsNodeId = wbsNodeId;
        DecisionType = decisionType;
    }

    public static Result<RaciMatrix> Create(
        IClock clock,
        Guid actorId,
        Guid wbsNodeId,
        string? decisionType,
        IReadOnlyList<string>? responsibleRoleCodes,
        IReadOnlyList<string>? accountableRoleCodes,
        IReadOnlyList<string>? consultedRoleCodes,
        IReadOnlyList<string>? informedRoleCodes)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (actorId == Guid.Empty || wbsNodeId == Guid.Empty)
        {
            return Result.Failure<RaciMatrix>(CodingErrors.NodeNotFound());
        }

        var decision = NormalizeDecisionType(decisionType);
        if (decision.IsFailure)
        {
            return Result.Failure<RaciMatrix>(decision.Error);
        }

        var identity = NewIdentity(clock, $"{wbsNodeId:D}:{decision.Value}");
        if (identity.IsFailure)
        {
            return Result.Failure<RaciMatrix>(identity.Error);
        }

        var matrix = new RaciMatrix(identity.Value.Id, identity.Value.CreatedAt, actorId, wbsNodeId, decision.Value);
        var updated = matrix.ReplaceRoles(responsibleRoleCodes, accountableRoleCodes, consultedRoleCodes, informedRoleCodes);
        return updated.IsSuccess ? Result.Success(matrix) : Result.Failure<RaciMatrix>(updated.Error);
    }

    public Result ReplaceRoles(
        IReadOnlyList<string>? responsibleRoleCodes,
        IReadOnlyList<string>? accountableRoleCodes,
        IReadOnlyList<string>? consultedRoleCodes,
        IReadOnlyList<string>? informedRoleCodes)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        var responsible = CopyRoles(responsibleRoleCodes, 1, MaxRolesPerKind);
        var accountable = CopyRoles(accountableRoleCodes, 0, 1);
        var consulted = CopyRoles(consultedRoleCodes, 0, MaxRolesPerKind);
        var informed = CopyRoles(informedRoleCodes, 0, MaxRolesPerKind);
        if (responsible is null || accountable is null || consulted is null || informed is null)
        {
            return Result.Failure(RaciErrors.RolesInvalid());
        }

        Replace(_responsibleRoleCodes, responsible);
        Replace(_accountableRoleCodes, accountable);
        Replace(_consultedRoleCodes, consulted);
        Replace(_informedRoleCodes, informed);
        return Result.Success();
    }

    public static Result<string> NormalizeDecisionType(string? decisionType)
    {
        var normalized = decisionType?.Trim() ?? string.Empty;
        return normalized.Length <= MaxDecisionTypeLength
            && (normalized.Length == 0 || IsCode(normalized))
            ? Result.Success(normalized)
            : Result.Failure<string>(RaciErrors.DecisionTypeInvalid());
    }

    private static string[]? CopyRoles(IReadOnlyList<string>? source, int minimum, int maximum)
    {
        var count = source?.Count ?? 0;
        if (count < minimum || count > maximum)
        {
            return null;
        }

        var copy = new string[count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var role = source?[index]?.Trim();
            if (string.IsNullOrEmpty(role) || role.Length > MaxRoleCodeLength || !IsCode(role) || !seen.Add(role))
            {
                return null;
            }

            copy[index] = role;
        }

        Array.Sort(copy, StringComparer.Ordinal);
        return copy;
    }

    private static bool IsCode(string code) =>
        code[0] is >= 'a' and <= 'z'
        && code.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.');

    private static void Replace(List<string> target, IEnumerable<string> values)
    {
        target.Clear();
        target.AddRange(values);
    }
}
