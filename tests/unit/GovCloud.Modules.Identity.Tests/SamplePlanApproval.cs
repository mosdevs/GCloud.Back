using GovCloud.Modules.Identity.Contracts;

namespace GovCloud.Modules.Identity.Tests;

/// <summary>
/// Stand-in for a controller or handler. It asks <see cref="IAuthorizationDecision"/> and does not branch on role codes.
/// Token role hints are not an input.
/// </summary>
internal static class SamplePlanApproval
{
    public static AuthorizationDecision Approve(
        IAuthorizationDecision decisions,
        ICurrentUser currentUser,
        AuthorizationResource plan)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(plan);

        var subject = currentUser.IsAuthenticated && currentUser.Account is not null
            ? AuthorizationSubject.FromAccount(currentUser.Account)
            : null;
        return decisions.Authorize(subject, AuthorizationAction.Approve, plan);
    }
}
