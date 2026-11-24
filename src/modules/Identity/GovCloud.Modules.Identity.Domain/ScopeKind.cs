namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Kind of data scope attached to a local role assignment (USR-01 / ACC-06).
/// </summary>
public enum ScopeKind
{
    Subproject = 1,
    Contract = 2,
    Program = 3,
}
