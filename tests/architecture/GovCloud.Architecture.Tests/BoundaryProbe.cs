namespace GovCloud.Architecture.Tests.Domain;

/// <summary>
/// Positive control compiled into the test assembly, not into the host.
/// The host rule must flag a namespace like this and must not see this type.
/// </summary>
internal static class BoundaryProbe
{
    public const string Purpose = "architecture-boundary-probe";
}
