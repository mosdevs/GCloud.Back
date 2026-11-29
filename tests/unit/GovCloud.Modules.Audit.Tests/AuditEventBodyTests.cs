using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditEventBodyTests
{
    private static readonly Instant OccurredAt = Instant.FromUtc(new DateTime(2026, 11, 28, 23, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Persian_classification_is_stored_as_the_stable_code()
    {
        var body = AuditEventBody.Create(Draft(classification: "داخلی"), OccurredAt);

        Assert.True(body.IsSuccess);
        Assert.Equal("internal", body.Value.ClassificationCode);
    }

    [Fact]
    public void Microseconds_are_the_stored_precision()
    {
        var raw = Instant.FromUtc(new DateTime(2026, 11, 28, 23, 0, 0, DateTimeKind.Utc).AddTicks(1));
        var body = AuditEventBody.Create(Draft(occurredAt: raw), raw);

        Assert.True(body.IsSuccess);
        Assert.Equal("2026-11-28T23:00:00.0000000Z", AuditEventTime.Format(body.Value.OccurredAt));
    }

    [Theory]
    [InlineData(2019)]
    [InlineData(2100)]
    public void Year_outside_the_partition_window_is_rejected(int year)
    {
        var instant = Instant.FromUtc(new DateTime(year, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var body = AuditEventBody.Create(Draft(occurredAt: instant), instant);

        Assert.Equal(AuditErrors.OccurredAtOutOfRangeCode, body.Error.Code);
    }

    [Fact]
    public void Password_token_and_document_fields_are_rejected()
    {
        Assert.Equal(AuditErrors.SensitiveSummaryCode, Reject(AuditChangeField.Value("password", null, "x")));
        Assert.Equal(AuditErrors.SensitiveSummaryCode, Reject(AuditChangeField.Value("access_token", null, null)));
        Assert.Equal(AuditErrors.SensitiveSummaryCode, Reject(AuditChangeField.Confidential("document_body")));
        Assert.Equal(
            AuditErrors.SensitiveSummaryCode,
            Reject(AuditChangeField.Value("title", null, "eyJhbGciOiJIUzI1NiJ9.payload.signature")));
    }

    [Fact]
    public void Known_financial_field_cannot_carry_a_value()
    {
        var rejected = AuditEventBody.Create(
            Draft(changes: [AuditChangeField.Value("contract.amount", "1", "2")]),
            OccurredAt);
        var accepted = AuditEventBody.Create(
            Draft(changes: [AuditChangeField.Financial("Contract.Amount", true)]),
            OccurredAt);

        Assert.Equal(AuditErrors.FinancialSummaryCode, rejected.Error.Code);
        Assert.True(accepted.IsSuccess);
        Assert.Contains("\"permission\":true", accepted.Value.ChangeSummaryJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"before\"", accepted.Value.ChangeSummaryJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_summary_uppercase_role_and_bad_ip_follow_the_field_rules()
    {
        Assert.True(AuditEventBody.Create(Draft(), OccurredAt).IsSuccess);
        Assert.Equal(AuditErrors.InvalidFieldCode, AuditEventBody.Create(Draft(role: "Auditor"), OccurredAt).Error.Code);
        Assert.Equal(AuditErrors.InvalidFieldCode, AuditEventBody.Create(Draft(ip: "999.1.1.1"), OccurredAt).Error.Code);
        Assert.Equal(
            AuditErrors.InvalidFieldCode,
            AuditEventBody.Create(
                Draft(changes: [AuditChangeField.Value("title", "a", "b"), AuditChangeField.Value("title", "b", "c")]),
                OccurredAt).Error.Code);
    }

    [Fact]
    public async Task Unconfigured_store_does_not_report_success()
    {
        var writer = new AuditEventWriter(new UnconfiguredAuditEventStore(), new FixedClock(OccurredAt));
        var result = await writer.AppendAsync(Draft());

        Assert.Equal(AuditErrors.NotConfiguredCode, result.Error.Code);
    }

    private static string Reject(AuditChangeField field) =>
        AuditEventBody.Create(Draft(changes: [field]), OccurredAt).Error.Code;

    private static AuditEventDraft Draft(
        string role = "auditor",
        string classification = "internal",
        string? ip = "203.0.113.10",
        Instant? occurredAt = null,
        IReadOnlyList<AuditChangeField>? changes = null) =>
        new(
            Guid.Parse("019a0700-0000-7000-8000-0000000000aa"),
            role,
            "record.update",
            "lab.note",
            null,
            null,
            classification,
            ip,
            null,
            changes ?? [],
            occurredAt ?? OccurredAt);
}
