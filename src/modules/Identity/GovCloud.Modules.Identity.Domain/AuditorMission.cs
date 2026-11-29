using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Time range during which an auditor account may use the view-only matrix grants.
/// Active on the half-open window <see cref="StartsAt"/> inclusive through <see cref="EndsAt"/> exclusive.
/// </summary>
[EntityDescription("بازه مأموریت ممیز")]
public sealed class AuditorMission : Entity
{
    public const int MaxReasonLength = 500;

    [ColumnDescription("حساب ممیز")]
    public Guid UserAccountId { get; private set; }

    [ColumnDescription("شروع مأموریت")]
    public Instant StartsAt { get; private set; }

    [ColumnDescription("پایان مأموریت")]
    public Instant EndsAt { get; private set; }

    [ColumnDescription("دلیل مأموریت")]
    public string Reason { get; private set; } = string.Empty;

    private AuditorMission()
    {
    }

    private AuditorMission(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid userAccountId,
        Instant startsAt,
        Instant endsAt,
        string reason)
        : base(id, businessCode, createdAt, createdBy)
    {
        UserAccountId = userAccountId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Reason = reason;
    }

    /// <summary>
    /// True while the row is not deleted and <paramref name="now"/> is inside [StartsAt, EndsAt).
    /// </summary>
    public bool IsActiveAt(Instant now) =>
        !IsDeleted && StartsAt <= now && now < EndsAt;

    public static Result<AuditorMission> Create(
        IClock clock,
        Guid actorId,
        Guid userAccountId,
        Instant startsAt,
        Instant endsAt,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (actorId == Guid.Empty)
        {
            return Result.Failure<AuditorMission>(CommonErrors.RequiredField(nameof(actorId)));
        }

        if (userAccountId == Guid.Empty)
        {
            return Result.Failure<AuditorMission>(CommonErrors.RequiredField(nameof(userAccountId)));
        }

        if (endsAt <= startsAt)
        {
            return Result.Failure<AuditorMission>(CommonErrors.InvertedDateRange());
        }

        var reasonCheck = NormalizeReason(reason);
        if (reasonCheck.IsFailure)
        {
            return Result.Failure<AuditorMission>(reasonCheck.Error);
        }

        var businessCode =
            $"mission:{userAccountId:N}:{startsAt.UtcDateTimeOffset:yyyyMMddHHmmss}:{endsAt.UtcDateTimeOffset:yyyyMMddHHmmss}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<AuditorMission>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new AuditorMission(
                id,
                businessCode,
                createdAt,
                actorId,
                userAccountId,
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
            return Result.Failure<string>(IdentityErrors.AuditorMissionReasonInvalid());
        }

        return Result.Success(trimmed);
    }
}
