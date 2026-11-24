using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

public static class ContractorInvitationRules
{
    public const int DefaultPostContractGraceDays = 0;
    public const int MaxPostContractGraceDays = 90;
    public const int LetterReferenceMaxLength = 128;
    public const int DisplayNameMaxLength = 200;
    public const int KeycloakSubjectIdMaxLength = 200;

    public static Result ValidateGrace(int postContractGraceDays)
    {
        if (postContractGraceDays is < DefaultPostContractGraceDays or > MaxPostContractGraceDays)
        {
            return Result.Failure(IdentityErrors.InvitationGraceInvalid());
        }

        return Result.Success();
    }

    public static Result<Instant> EffectiveExpiry(Instant contractEndsAt, int postContractGraceDays)
    {
        var grace = ValidateGrace(postContractGraceDays);
        if (grace.IsFailure)
        {
            return Result.Failure<Instant>(grace.Error);
        }

        try
        {
            var expires = contractEndsAt.UtcDateTimeOffset.AddDays(postContractGraceDays);
            return Result.Success(new Instant(expires));
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<Instant>(IdentityErrors.InvitationExpiryInvalid());
        }
    }
}
