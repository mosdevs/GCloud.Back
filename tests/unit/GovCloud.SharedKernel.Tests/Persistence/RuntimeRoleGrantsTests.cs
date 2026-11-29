using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.Rls;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class RuntimeRoleGrantsTests
{
    [Fact]
    public void Append_only_grant_revokes_update_and_delete()
    {
        var sql = RuntimeRoleGrants.BuildSql("audit", RuntimeTablePrivileges.AppendOnly);

        Assert.Contains("GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA \"audit\" TO \"govcloud_app\"", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON ALL TABLES IN SCHEMA \"audit\" FROM \"govcloud_app\"", sql, StringComparison.Ordinal);
        Assert.Contains("GRANT USAGE, SELECT ON ALL SEQUENCES", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT SELECT, INSERT, UPDATE, DELETE", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE CREATE ON SCHEMA \"audit\" FROM \"govcloud_app\"", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_write_grant_keeps_update_and_delete()
    {
        var sql = RuntimeRoleGrants.BuildSql("identity", RuntimeTablePrivileges.ReadWrite);

        Assert.Contains(
            "GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA \"identity\" TO \"govcloud_app\"",
            sql,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Unsafe_schema_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => RuntimeRoleGrants.BuildSql("audit;drop", RuntimeTablePrivileges.AppendOnly));
    }
}
