namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Integration event published when a contract ends or is terminated (stage 17).
/// Identity consumes it in stage 5 to revoke invitations and disable contractor accounts.
/// </summary>
public sealed record ContractEnded
{
    public Guid ContractId { get; init; }

    public DateTimeOffset? OccurredAt { get; init; }

    public Guid? ActorId { get; init; }

    public string? Reason { get; init; }
}
