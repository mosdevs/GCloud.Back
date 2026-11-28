using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Inbox/approval succession row (USR-04). Schema and range rules land in stage 5;
/// applying a delegation to workflow steps is deferred to stage 9.
/// </summary>
[EntityDescription("تفویض نقش")]
public sealed class RoleDelegation : Entity
{
    public const int MaxReasonLength = 500;

    [ColumnDescription("تفویض‌دهنده")]
    public Guid DelegatorUserAccountId { get; private set; }

    [ColumnDescription("تفویض‌گیرنده")]
    public Guid DelegateeUserAccountId { get; private set; }

    [ColumnDescription("شناسه تعریف نقش تفویض‌شده")]
    public Guid RoleDefinitionId { get; private set; }

    [ColumnDescription("کد پایدار نقش در زمان تفویض")]
    public string RoleCode { get; private set; } = string.Empty;

    [ColumnDescription("شروع بازه تفویض")]
    public Instant StartsAt { get; private set; }

    [ColumnDescription("پایان بازه تفویض")]
    public Instant EndsAt { get; private set; }

    [ColumnDescription("دلیل تفویض")]
    public string Reason { get; private set; } = string.Empty;

    private RoleDelegation()
    {
    }

    private RoleDelegation(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid delegatorUserAccountId,
        Guid delegateeUserAccountId,
        Guid roleDefinitionId,
        string roleCode,
        Instant startsAt,
        Instant endsAt,
        string reason)
        : base(id, businessCode, createdAt, createdBy)
    {
        DelegatorUserAccountId = delegatorUserAccountId;
        DelegateeUserAccountId = delegateeUserAccountId;
        RoleDefinitionId = roleDefinitionId;
        RoleCode = roleCode;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Reason = reason;
    }

    /// <summary>
    /// Builds a validated row for persistence. Stage 5 does not expose an apply API.
    /// </summary>
    public static Result<RoleDelegation> Create(
        IClock clock,
        Guid actorId,
        Guid delegatorUserAccountId,
        Guid delegateeUserAccountId,
        RoleDefinition role,
        Instant startsAt,
        Instant endsAt,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(role);

        if (actorId == Guid.Empty)
        {
            return Result.Failure<RoleDelegation>(CommonErrors.RequiredField(nameof(actorId)));
        }

        if (delegatorUserAccountId == Guid.Empty)
        {
            return Result.Failure<RoleDelegation>(CommonErrors.RequiredField(nameof(delegatorUserAccountId)));
        }

        if (delegateeUserAccountId == Guid.Empty)
        {
            return Result.Failure<RoleDelegation>(CommonErrors.RequiredField(nameof(delegateeUserAccountId)));
        }

        if (delegatorUserAccountId == delegateeUserAccountId)
        {
            return Result.Failure<RoleDelegation>(IdentityErrors.DelegationSameParty());
        }

        if (endsAt <= startsAt)
        {
            return Result.Failure<RoleDelegation>(CommonErrors.InvertedDateRange());
        }

        var reasonCheck = NormalizeReason(reason);
        if (reasonCheck.IsFailure)
        {
            return Result.Failure<RoleDelegation>(reasonCheck.Error);
        }

        var businessCode =
            $"delegation:{delegatorUserAccountId:N}:{delegateeUserAccountId:N}:{role.Code}:{startsAt.UtcDateTimeOffset:yyyyMMddHHmmss}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<RoleDelegation>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new RoleDelegation(
                id,
                businessCode,
                createdAt,
                actorId,
                delegatorUserAccountId,
                delegateeUserAccountId,
                role.Id,
                role.Code,
                startsAt,
                endsAt,
                reasonCheck.Value));
    }

    private static Result<string> NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure<string>(CommonErrors.RequiredField(nameof(Reason)));
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > MaxReasonLength || trimmed.Any(char.IsControl))
        {
            return Result.Failure<string>(IdentityErrors.DelegationReasonInvalid());
        }

        return Result.Success(trimmed);
    }
}
