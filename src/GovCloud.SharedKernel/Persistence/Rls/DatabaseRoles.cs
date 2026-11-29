namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// PostgreSQL login roles for deploy versus request traffic.
/// The cluster bootstrap user (<c>POSTGRES_USER</c>, Development default <c>app</c>) is a superuser and bypasses row level security.
/// Host and Worker must not use it.
/// </summary>
public static class DatabaseRoles
{
    /// <summary>Deploy-only table owner. May bypass row level security. Not used for request traffic.</summary>
    public const string Migrator = "govcloud_migrator";

    /// <summary>Runtime login. <c>NOBYPASSRLS</c>, not the owner of project tables.</summary>
    public const string App = "govcloud_app";
}
