using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditChainVerificationCommandTests
{
    private static readonly Instant DayOne = Instant.FromUtc(new DateTime(2026, 11, 30, 22, 0, 0, DateTimeKind.Utc));
    private static readonly Instant DayTwo = Instant.FromUtc(new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc));
    private static readonly DateOnly DayOneDate = new(2026, 11, 30);
    private static readonly DateOnly DayTwoDate = new(2026, 12, 1);

    [Fact]
    public void Healthy_multi_day_window_is_green_with_and_without_the_prior_tip()
    {
        var first = Link(DayOne, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0720-0000-7000-8000-000000000011"));
        var second = Link(DayTwo, 2, first.RecordHash, Guid.Parse("019a0720-0000-7000-8000-000000000012"));

        Assert.True(AuditChainVerificationCommand.VerifyRange([first, second], DayOneDate, DayTwoDate).IsSuccess);
        Assert.True(AuditChainVerificationCommand.VerifyRange([first, second], DayTwoDate, DayTwoDate).IsSuccess);
    }

    [Fact]
    public void One_byte_change_inside_a_day_is_red()
    {
        var first = Link(DayOne, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0720-0000-7000-8000-000000000021"));
        var second = Link(DayTwo, 2, first.RecordHash, Guid.Parse("019a0720-0000-7000-8000-000000000022"));
        var flippedHash = new AuditChainLink(second.Body, second.ChainSequence, second.PreviousHash, Flip(second.RecordHash));
        var flippedAction = WithAction(second, "record.updatf");

        var hashResult = AuditChainVerificationCommand.VerifyRange([first, flippedHash], DayTwoDate, DayTwoDate);
        var actionResult = AuditChainVerificationCommand.VerifyRange([first, flippedAction], DayOneDate, DayTwoDate);

        Assert.Equal(AuditErrors.HashMismatchCode, hashResult.Error.Code);
        Assert.Equal(AuditErrors.HashMismatchCode, actionResult.Error.Code);
    }

    [Fact]
    public void Broken_inter_day_link_is_red()
    {
        var first = Link(DayOne, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0720-0000-7000-8000-000000000031"));
        var second = Link(DayTwo, 2, first.RecordHash, Guid.Parse("019a0720-0000-7000-8000-000000000032"));
        var broken = Link(DayTwo, 2, first.PreviousHash, Guid.Parse("019a0720-0000-7000-8000-000000000033"));

        var insideWindow = AuditChainVerificationCommand.VerifyRange([first, broken], DayOneDate, DayTwoDate);
        var fromNextDay = AuditChainVerificationCommand.VerifyRange([first, broken], DayTwoDate, DayTwoDate);
        var healthy = AuditChainVerificationCommand.VerifyRange([first, second], DayTwoDate, DayTwoDate);

        Assert.True(healthy.IsSuccess);
        Assert.Equal(AuditErrors.ChainBrokenCode, insideWindow.Error.Code);
        Assert.Equal(AuditErrors.ChainBrokenCode, fromNextDay.Error.Code);
    }

    [Fact]
    public void A_later_day_without_its_prior_tip_is_not_treated_as_genesis()
    {
        var first = Link(DayOne, 1, AuditHash.CopyGenesis(), Guid.Parse("019a0720-0000-7000-8000-000000000041"));
        var second = Link(DayTwo, 2, first.RecordHash, Guid.Parse("019a0720-0000-7000-8000-000000000042"));

        var result = AuditChainVerificationCommand.VerifyRange([second], DayTwoDate, DayTwoDate);

        Assert.Equal(AuditErrors.GenesisMissingCode, result.Error.Code);
    }

    [Fact]
    public void Date_arguments_reject_an_inverted_range_and_accept_an_inclusive_pair()
    {
        Assert.True(AuditChainVerificationCommand.TryParseRange(
            ["--from", "2026-11-30", "--to", "2026-12-01"],
            out var from,
            out var to,
            out var error));
        Assert.Null(error);
        Assert.Equal(DayOneDate, from);
        Assert.Equal(DayTwoDate, to);

        Assert.False(AuditChainVerificationCommand.TryParseRange(
            ["--from", "2026-12-02", "--to", "2026-12-01"],
            out _,
            out _,
            out error));
        Assert.Equal("The --to date must be on or after --from.", error);

        Assert.False(AuditChainVerificationCommand.TryParseRange(["--from", "30-11-2026", "--to", "2026-12-01"], out _, out _, out error));
        Assert.Equal("Dates must be UTC calendar days in yyyy-MM-dd form.", error);
    }

    private static AuditChainLink Link(Instant occurredAt, long sequence, byte[] previousHash, Guid id)
    {
        var body = AuditEventBody.Create(Draft(occurredAt), occurredAt, id).Value;
        var record = AuditHashChain.Compute(body, sequence, previousHash);
        return new AuditChainLink(body, sequence, previousHash, record);
    }

    private static AuditChainLink WithAction(AuditChainLink link, string action)
    {
        var draft = Draft(link.Body.OccurredAt) with { Action = action };
        var body = AuditEventBody.Create(draft, link.Body.OccurredAt, link.Body.Id).Value;
        return new AuditChainLink(body, link.ChainSequence, link.PreviousHash, link.RecordHash);
    }

    private static AuditEventDraft Draft(Instant occurredAt) =>
        new(
            Guid.Parse("019a0720-0000-7000-8000-0000000000aa"),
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
