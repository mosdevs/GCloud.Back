using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public enum AcceptanceDecisionKind
{
    Succeed = 1,
    Reject = 2,
    Fail = 3,
}

public sealed class AcceptanceDecision
{
    private AcceptanceDecision(AcceptanceDecisionKind kind, Error error, UserAccount? account, OutboxMessage? message)
    {
        Kind = kind;
        Error = error;
        Account = account;
        Message = message;
    }

    public AcceptanceDecisionKind Kind { get; }

    public Error Error { get; }

    public UserAccount? Account { get; }

    public OutboxMessage? Message { get; }

    public static AcceptanceDecision Succeed(UserAccount account, OutboxMessage accepted) =>
        new(AcceptanceDecisionKind.Succeed, default, account, accepted);

    public static AcceptanceDecision Reject(Error error, OutboxMessage rejected) =>
        new(AcceptanceDecisionKind.Reject, error, account: null, rejected);

    public static AcceptanceDecision Fail(Error error) =>
        new(AcceptanceDecisionKind.Fail, error, account: null, message: null);
}

public sealed class RevocationDecision
{
    private RevocationDecision(bool succeeded, Error error, OutboxMessage? message)
    {
        Succeeded = succeeded;
        Error = error;
        Message = message;
    }

    public bool Succeeded { get; }

    public Error Error { get; }

    public OutboxMessage? Message { get; }

    public static RevocationDecision Succeed(OutboxMessage revoked) =>
        new(succeeded: true, default, revoked);

    public static RevocationDecision Fail(Error error) =>
        new(succeeded: false, error, message: null);
}
