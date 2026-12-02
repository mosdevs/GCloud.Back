namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Local human business roles eligible for responsibility routing.
/// Membership supplies candidates only and never grants authorization.
/// </summary>
public interface IRaciRoleCatalog
{
    Task<IReadOnlySet<string>> GetKnownCodesAsync(CancellationToken cancellationToken = default);
}
