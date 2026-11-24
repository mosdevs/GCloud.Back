using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Formal contractor invitation with a one-time token. Login is created only on successful accept (USR-02).
/// </summary>
[EntityDescription("دعوت پیمانکار")]
public sealed class ContractorInvitation : Entity
{
    [ColumnDescription("شناسه قرارداد")]
    public Guid ContractId { get; private set; }

    [ColumnDescription("شماره نامه رسمی")]
    public string LetterReference { get; private set; } = string.Empty;

    [ColumnDescription("شماره نامه نرمال‌شده")]
    public string LetterReferenceNormalized { get; private set; } = string.Empty;

    [ColumnDescription("نام پیمانکار در نامه")]
    public string DisplayName { get; private set; } = string.Empty;

    [ColumnDescription("شناسه موضوع Keycloak")]
    public string KeycloakSubjectId { get; private set; } = string.Empty;

    [ColumnDescription("درهم توکن یک‌بارمصرف")]
    public byte[] TokenHash { get; private set; } = [];

    [ColumnDescription("وضعیت دعوت")]
    public InvitationStatus Status { get; private set; }

    [ColumnDescription("پایان قرارداد")]
    public Instant ContractEndsAt { get; private set; }

    [ColumnDescription("انقضای مؤثر دعوت")]
    public Instant ExpiresAt { get; private set; }

    [ColumnDescription("مهلت پس از قرارداد در زمان صدور")]
    public int GraceDaysApplied { get; private set; }

    [ColumnDescription("زمان پذیرش")]
    public Instant? AcceptedAt { get; private set; }

    [ColumnDescription("زمان ابطال")]
    public Instant? RevokedAt { get; private set; }

    [ColumnDescription("ابطال‌کننده")]
    public Guid? RevokedBy { get; private set; }

    [ColumnDescription("شناسه حساب ساخته‌شده")]
    public Guid? UserAccountId { get; private set; }

    private ContractorInvitation()
    {
    }

    private ContractorInvitation(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid contractId,
        string letterReference,
        string letterReferenceNormalized,
        string displayName,
        string keycloakSubjectId,
        byte[] tokenHash,
        Instant contractEndsAt,
        Instant expiresAt,
        int graceDaysApplied)
        : base(id, businessCode, createdAt, createdBy)
    {
        ContractId = contractId;
        LetterReference = letterReference;
        LetterReferenceNormalized = letterReferenceNormalized;
        DisplayName = displayName;
        KeycloakSubjectId = keycloakSubjectId;
        TokenHash = tokenHash;
        Status = InvitationStatus.Pending;
        ContractEndsAt = contractEndsAt;
        ExpiresAt = expiresAt;
        GraceDaysApplied = graceDaysApplied;
    }

    public static Result<(ContractorInvitation Invitation, string PlaintextToken)> Issue(
        IClock clock,
        Guid actorId,
        Guid contractId,
        Instant contractEndsAt,
        string letterReference,
        string displayName,
        string keycloakSubjectId,
        int postContractGraceDays)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (actorId == Guid.Empty)
        {
            return Result.Failure<(ContractorInvitation, string)>(CommonErrors.RequiredField(nameof(actorId)));
        }

        if (contractId == Guid.Empty)
        {
            return Result.Failure<(ContractorInvitation, string)>(CommonErrors.RequiredField(nameof(contractId)));
        }

        var letterCheck = ValidateRequiredText(letterReference, nameof(LetterReference), ContractorInvitationRules.LetterReferenceMaxLength);
        if (letterCheck.IsFailure)
        {
            return Result.Failure<(ContractorInvitation, string)>(letterCheck.Error);
        }

        var displayCheck = ValidateRequiredText(displayName, nameof(DisplayName), ContractorInvitationRules.DisplayNameMaxLength);
        if (displayCheck.IsFailure)
        {
            return Result.Failure<(ContractorInvitation, string)>(displayCheck.Error);
        }

        var subjectCheck = ValidateKeycloakSubject(keycloakSubjectId);
        if (subjectCheck.IsFailure)
        {
            return Result.Failure<(ContractorInvitation, string)>(subjectCheck.Error);
        }

        var expiry = ContractorInvitationRules.EffectiveExpiry(contractEndsAt, postContractGraceDays);
        if (expiry.IsFailure)
        {
            return Result.Failure<(ContractorInvitation, string)>(expiry.Error);
        }

        if (expiry.Value <= clock.UtcNow)
        {
            return Result.Failure<(ContractorInvitation, string)>(IdentityErrors.InvitationAlreadyExpired());
        }

        var trimmedLetter = letterReference.Trim();
        var normalizedLetter = PersianTextNormalization.Normalize(trimmedLetter);
        if (string.IsNullOrWhiteSpace(normalizedLetter))
        {
            return Result.Failure<(ContractorInvitation, string)>(CommonErrors.RequiredField(nameof(LetterReference)));
        }

        var trimmedDisplay = displayName.Trim();
        var trimmedSubject = keycloakSubjectId.Trim();
        var businessCode = $"ci:{contractId:N}:{normalizedLetter}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<(ContractorInvitation, string)>(identity.Error);
        }

        var plaintext = InvitationToken.GeneratePlaintext(out var tokenHash);
        var (id, createdAt) = identity.Value;
        var invitation = new ContractorInvitation(
            id,
            businessCode,
            createdAt,
            actorId,
            contractId,
            trimmedLetter,
            normalizedLetter,
            trimmedDisplay,
            trimmedSubject,
            tokenHash,
            contractEndsAt,
            expiry.Value,
            postContractGraceDays);

        return Result.Success((invitation, plaintext));
    }

    public bool IsExpired(Instant now) => now >= ExpiresAt;

    public Result<UserAccount> Accept(IClock clock, RoleDefinition contractorRole)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(contractorRole);

        if (IsDeleted)
        {
            return Result.Failure<UserAccount>(CommonErrors.AlreadyDeleted());
        }

        if (Status == InvitationStatus.Accepted)
        {
            return Result.Failure<UserAccount>(IdentityErrors.InvitationAlreadyUsed());
        }

        if (Status == InvitationStatus.Revoked)
        {
            return Result.Failure<UserAccount>(IdentityErrors.InvitationRevoked());
        }

        if (IsExpired(clock.UtcNow))
        {
            return Result.Failure<UserAccount>(IdentityErrors.InvitationExpired());
        }

        if (contractorRole.Code != WellKnownRoleCodes.ContractorUser
            || !contractorRole.RequiresExplicitScope
            || !contractorRole.Allows(ScopeKind.Contract))
        {
            return Result.Failure<UserAccount>(IdentityErrors.InvitationRoleInvalid());
        }

        var register = UserAccount.Register(
            clock,
            CreatedBy,
            $"contractor:{KeycloakSubjectId}",
            KeycloakSubjectId,
            DisplayName,
            AccountKind.Human);
        if (register.IsFailure)
        {
            return Result.Failure<UserAccount>(register.Error);
        }

        var account = register.Value;
        var assign = account.AssignRole(
            clock,
            CreatedBy,
            contractorRole,
            ScopeKind.Contract,
            [ContractId]);
        if (assign.IsFailure)
        {
            return Result.Failure<UserAccount>(assign.Error);
        }

        Status = InvitationStatus.Accepted;
        AcceptedAt = clock.UtcNow;
        UserAccountId = account.Id;
        return Result.Success(account);
    }

    public Result Revoke(IClock clock, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (actorId == Guid.Empty)
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(actorId)));
        }

        if (Status != InvitationStatus.Pending)
        {
            return Result.Failure(IdentityErrors.InvitationNotPending());
        }

        Status = InvitationStatus.Revoked;
        RevokedAt = clock.UtcNow;
        RevokedBy = actorId;
        return Result.Success();
    }

    private static Result ValidateRequiredText(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Result.Failure(CommonErrors.RequiredField(fieldName));
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength || trimmed.Any(char.IsControl))
        {
            return Result.Failure(IdentityErrors.InvitationFieldInvalid(fieldName));
        }

        return Result.Success();
    }

    private static Result ValidateKeycloakSubject(string? keycloakSubjectId)
    {
        if (string.IsNullOrWhiteSpace(keycloakSubjectId))
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(KeycloakSubjectId)));
        }

        var trimmed = keycloakSubjectId.Trim();
        if (trimmed.Length > ContractorInvitationRules.KeycloakSubjectIdMaxLength
            || trimmed.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
        {
            return Result.Failure(IdentityErrors.InvitationFieldInvalid(nameof(KeycloakSubjectId)));
        }

        return Result.Success();
    }
}
