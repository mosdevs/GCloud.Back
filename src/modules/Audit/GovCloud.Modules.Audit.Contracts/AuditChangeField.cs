namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// One field inside an audit change summary. Names are stable codes, not display labels.
/// </summary>
public sealed class AuditChangeField
{
    private AuditChangeField(
        string name,
        AuditChangeKind kind,
        string? before,
        string? after,
        bool? financialPermissionGranted)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Kind = kind;
        Before = before;
        After = after;
        FinancialPermissionGranted = financialPermissionGranted;
    }

    public string Name { get; }

    public AuditChangeKind Kind { get; }

    public string? Before { get; }

    public string? After { get; }

    /// <summary>
    /// Set only for <see cref="AuditChangeKind.Financial"/>.
    /// True when the actor was allowed to see the financial value at the time of the change.
    /// P070 stores the flag the caller supplies. P071 must pass the real authorization decision.
    /// </summary>
    public bool? FinancialPermissionGranted { get; }

    /// <summary>
    /// Non-financial field whose previous and next values may be stored.
    /// Passwords, tokens, and document bodies are rejected by the writer.
    /// </summary>
    public static AuditChangeField Value(string name, string? before, string? after) =>
        new(name, AuditChangeKind.Value, before, after, null);

    /// <summary>
    /// Financial field. The summary records that it changed and whether the actor had permission.
    /// The amount itself is not stored.
    /// </summary>
    public static AuditChangeField Financial(string name, bool permissionGranted) =>
        new(name, AuditChangeKind.Financial, null, null, permissionGranted);

    /// <summary>
    /// Confidential field. The summary records that it changed and omits both values.
    /// </summary>
    public static AuditChangeField Confidential(string name) =>
        new(name, AuditChangeKind.Confidential, null, null, null);
}
