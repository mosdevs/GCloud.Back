using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditChainVerifierTests
{
    private static readonly Instant DayOne = Instant.FromUtc(new DateTime(2026, 11, 30, 22, 0, 0, DateTimeKind.Utc));
    private static readonly Instant EarlierSameDay = Instant.FromUtc(new DateTime(2026, 11, 30, 21, 0, 0, DateTimeKind.Utc));
    private static readonly Instant DayTwo = Instant.FromUtc(new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Empty_chain_is_valid()
    {
        Assert.True(AuditChainVerifier.Verify([]).IsSuccess);
    }

    [Fact]
    public void Healthy_cross_day_chain_verifies_and_a_broken_link_does_not()
    {
        var first = Link(DayOne, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0700-0000-7000-8000-000000000011"));
        var second = Link(EarlierSameDay, 2, first.RecordHash, Guid.Parse("019a0700-0000-7000-8000-000000000012"));
        var third = Link(DayTwo, 3, second.RecordHash, Guid.Parse("019a0700-0000-7000-8000-000000000013"));

        Assert.True(AuditChainVerifier.Verify([third, first, second]).IsSuccess);

        var tampered = new AuditChainLink(second.Body, second.ChainSequence, second.PreviousHash, Flip(second.RecordHash));
        Assert.Equal(AuditErrors.HashMismatchCode, AuditChainVerifier.Verify([first, tampered]).Error.Code);

        var broken = Link(DayTwo, 3, first.RecordHash, Guid.Parse("019a0700-0000-7000-8000-000000000014"));
        Assert.Equal(AuditErrors.ChainBrokenCode, AuditChainVerifier.Verify([first, second, broken]).Error.Code);
    }

    [Fact]
    public void Day_regression_is_rejected_even_when_the_hash_links()
    {
        var later = Link(DayTwo, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0700-0000-7000-8000-000000000021"));
        var earlier = Link(DayOne, 2, later.RecordHash, Guid.Parse("019a0700-0000-7000-8000-000000000022"));

        Assert.Equal(AuditErrors.DayRegressionCode, AuditChainVerifier.Verify([later, earlier]).Error.Code);
    }

    [Fact]
    public void First_link_must_use_the_genesis_hash()
    {
        var previous = AuditHash.CopyGenesis();
        previous[0] = 4;
        var link = Link(DayOne, 1, previous, Guid.Parse("019a0700-0000-7000-8000-000000000031"));

        Assert.Equal(AuditErrors.GenesisMissingCode, AuditChainVerifier.Verify([link]).Error.Code);
    }

    private static AuditChainLink Link(Instant occurredAt, long sequence, byte[] previousHash, Guid id)
    {
        var body = AuditEventBody.Create(Draft(occurredAt), occurredAt, id).Value;
        var record = AuditHashChain.Compute(body, sequence, previousHash);
        return new AuditChainLink(body, sequence, previousHash, record);
    }

    private static AuditEventDraft Draft(Instant occurredAt) =>
        new(
            Guid.Parse("019a0700-0000-7000-8000-0000000000aa"),
            "auditor",
            "record.update",
            "lab.note",
            null,
            null,
            "internal",
            null,
            null,
            [],
            occurredAt);

    private static byte[] Flip(byte[] hash)
    {
        var copy = hash.ToArray();
        copy[0] ^= 0x01;
        return copy;
    }
}
