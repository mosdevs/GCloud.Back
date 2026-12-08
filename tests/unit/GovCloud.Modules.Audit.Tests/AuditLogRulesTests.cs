using System.Text;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditLogRulesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly AuditLogAccess Access = new(Guid.NewGuid(), false, ["normal"]);

    [Theory]
    [InlineData(1, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    [InlineData(0, false)]
    public void Page_limit_has_explicit_boundaries(int limit, bool expected) =>
        Assert.Equal(expected, AuditLogRules.IsValid(new(Start, Start.AddDays(1), Limit: limit), Access));

    [Fact]
    public void Time_scope_action_and_export_bounds_are_validated()
    {
        var query = new AuditLogQuery(Start, Start.AddDays(31));
        Assert.True(AuditLogRules.IsValid(query, Access));
        Assert.False(AuditLogRules.IsValid(query with { To = Start.AddDays(31).AddTicks(1) }, Access));
        Assert.False(AuditLogRules.IsValid(query with { To = Start }, Access));
        Assert.False(AuditLogRules.IsValid(query with { From = Start.ToOffset(TimeSpan.FromHours(1)) }, Access));
        Assert.False(AuditLogRules.IsValid(query with { ActorId = Guid.Empty }, Access));
        Assert.False(AuditLogRules.IsValid(query with { Action = "x'; SELECT" }, Access));
        Assert.False(AuditLogRules.IsValid(query with { AfterSequence = -1 }, Access));
        Assert.False(AuditLogRules.IsValid(query, Access with { SubprojectId = null }));
        Assert.False(AuditLogRules.IsValid(query, Access with { Global = true }));
        Assert.False(AuditLogRules.IsValid(query, Access with { Classifications = ["unknown"] }));
        Assert.True(AuditLogRules.IsValid(query, new(null, true, ["internal"])));
        Assert.True(AuditLogRules.IsValid(query with { Limit = 5000 }, Access, export: true));
        Assert.False(AuditLogRules.IsValid(query with { Limit = 5001 }, Access, export: true));
    }

    [Theory]
    [InlineData("=SUM(A1)")]
    [InlineData(" +SUM(A1)")]
    [InlineData("\t@SUM(A1)")]
    [InlineData("-1+2")]
    public void Csv_neutralizes_formula_cells_and_escapes_quotes(string value)
    {
        var entry = new AuditLogEntry(Guid.NewGuid(), 1, Start, Guid.NewGuid(), value, "a,\"b", null, null, "normal");
        var csv = Encoding.UTF8.GetString(AuditLogRules.Csv([entry]));
        Assert.Contains("\"'" + value + "\"", csv, StringComparison.Ordinal);
        Assert.Contains("\"a,\"\"b\"", csv, StringComparison.Ordinal);
        Assert.Equal(3, csv.Split("\r\n", StringSplitOptions.None).Length);
    }

    [Fact]
    public void Csv_supports_empty_result_and_observes_cancellation()
    {
        Assert.Single(Encoding.UTF8.GetString(AuditLogRules.Csv([])).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        var entry = new AuditLogEntry(Guid.NewGuid(), 1, Start, Guid.NewGuid(), "view", "x", null, null, "normal");
        Assert.Throws<OperationCanceledException>(() => AuditLogRules.Csv([entry], new CancellationToken(true)));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditLogRules.Csv(Enumerable.Repeat(entry, 5001).ToArray()));
    }
}
