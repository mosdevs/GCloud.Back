using System.Security.Cryptography;
using System.Text;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditHashChainTests
{
    private static readonly Guid EventId = Guid.Parse("019a0700-0000-7000-8000-000000000001");
    private static readonly Instant OccurredAt = Instant.FromUtc(new DateTime(2026, 11, 28, 23, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Canonical_text_is_versioned_utf8_and_sha256()
    {
        var body = AuditEventBody.Create(
            Draft(OccurredAt, [AuditChangeField.Value("title", "a", "b")]),
            OccurredAt,
            EventId).Value;
        // ADR 0005: lines are LF-separated with no trailing newline. Normalize the
        // raw literal so Windows CRLF checkout does not change the digest bytes.
        var expected = """
            GC-AUDIT-HASH-V1
            019a0700000070008000000000000001
            2026-11-28T23:00:00.0000000Z
            1
            019a07000000700080000000000000aa
            auditor
            record.update
            lab.note
            019a07000000700080000000000000b1
            -
            internal
            203.0.113.10
            -
            {"v":1,"fields":[{"name":"title","kind":"value","before":"a","after":"b"}]}
            0000000000000000000000000000000000000000000000000000000000000000
            """.Replace("\r\n", "\n", StringComparison.Ordinal);

        var canonical = AuditHashChain.Canonical(body, 1, AuditHash.CopyGenesis());

        Assert.Equal(expected, canonical);
        Assert.Equal(15, canonical.Split('\n').Length);
        Assert.Equal(Encoding.UTF8.GetBytes(expected), AuditHashChain.CanonicalBytes(body, 1, AuditHash.CopyGenesis()));
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), AuditHashChain.Compute(body, 1, AuditHash.CopyGenesis()));
        Assert.Equal(AuditHash.GenesisHex, AuditHash.ToHex(AuditHash.CopyGenesis()));
    }

    [Fact]
    public void Previous_hash_changes_the_record_hash()
    {
        var body = AuditEventBody.Create(Draft(OccurredAt), OccurredAt, EventId).Value;
        var genesis = AuditHashChain.Compute(body, 1, AuditHash.CopyGenesis());
        var otherPrevious = AuditHash.CopyGenesis();
        otherPrevious[31] = 1;
        var moved = AuditHashChain.Compute(body, 1, otherPrevious);

        Assert.False(genesis.AsSpan().SequenceEqual(moved));
    }

    [Fact]
    public void Change_summary_round_trips_through_canonical_json()
    {
        var fields = new AuditChangeField[]
        {
            AuditChangeField.Value("title", "a\\b", "ج\"د"),
            AuditChangeField.Financial("payment.amount", true),
            AuditChangeField.Confidential("narrative"),
        };
        var body = AuditEventBody.Create(Draft(OccurredAt, fields), OccurredAt, EventId).Value;
        var parsed = AuditChangeSummaryJson.Parse(body.ChangeSummaryJson);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(body.ChangeSummaryJson, AuditChangeSummaryJson.Write(parsed.Value));
        Assert.Contains("ج\\\"د", body.ChangeSummaryJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", body.ChangeSummaryJson, StringComparison.Ordinal);
    }

    private static AuditEventDraft Draft(Instant occurredAt, IReadOnlyList<AuditChangeField>? changes = null) =>
        new(
            Guid.Parse("019a0700-0000-7000-8000-0000000000aa"),
            "auditor",
            "record.update",
            "lab.note",
            Guid.Parse("019a0700-0000-7000-8000-0000000000b1"),
            null,
            "internal",
            "203.0.113.10",
            null,
            changes ?? [],
            occurredAt);
}
