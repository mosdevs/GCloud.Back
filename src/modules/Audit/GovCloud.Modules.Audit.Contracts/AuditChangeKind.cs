namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// How one field is stored in the audit change summary.
/// Financial fields keep a permission flag and never the amount.
/// Confidential fields keep neither the previous nor the next value.
/// </summary>
public enum AuditChangeKind
{
    Value = 1,
    Financial = 2,
    Confidential = 3,
}
