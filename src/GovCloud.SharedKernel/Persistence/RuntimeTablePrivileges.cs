namespace GovCloud.SharedKernel.Persistence;

/// <summary>
/// DML the runtime role receives after a module migration.
/// Append-only schemas keep SELECT and INSERT and revoke UPDATE and DELETE.
/// </summary>
public enum RuntimeTablePrivileges
{
    ReadWrite = 0,
    AppendOnly = 1,
}
