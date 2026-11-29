namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Central allow or deny for an action on a resource (plan stage 6, ACC-01, P060).
/// Implementations use the supplied assignments and the requirements matrix.
/// They do not read JWT role claims, and controllers must not branch on role codes.
/// An HTTP boundary should answer every denial with a generic forbidden response; the stable code is for logs, not for clients.
/// Row-level security is P061. List and get hide rows above the caller ceiling before a body is built.
/// Financial amounts are omitted unless <c>record.view_financial</c> is allowed.
/// Export of a confidential resource requires <c>record.export_confidential</c> and does not follow <c>record.export</c>.
/// The base matrix grants neither export permission.
/// Expiring extra access counts only when the supplied assignments already omit expired grants.
/// Auditor assignments grant view only while <see cref="AuthorizationSubject.AuditorMissionActive"/> is true.
/// </summary>
public interface IAuthorizationDecision
{
    /// <summary>
    /// Allow only when one supplied assignment grants the action for the resource attributes.
    /// A null subject, an empty user id, or an inactive subject is denied.
    /// A starred assignment with no scope ids is denied. The default is deny.
    /// </summary>
    AuthorizationDecision Authorize(
        AuthorizationSubject? subject,
        AuthorizationAction action,
        AuthorizationResource resource);
}
