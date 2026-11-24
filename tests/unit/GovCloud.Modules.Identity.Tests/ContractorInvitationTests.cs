using System.Reflection;
using System.Security.Cryptography;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ContractorInvitationTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000d1");
    private static readonly Guid ContractId = Guid.Parse("019a0000-0000-7000-8000-0000000000c1");
    private static readonly Guid OtherContractId = Guid.Parse("019a0000-0000-7000-8000-0000000000c2");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void USR02_issue_with_grace_zero_snapshots_expiry_at_contract_end()
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = IssueValid(contractEnds, graceDays: 0);

        Assert.Equal(contractEnds, issued.Invitation.ExpiresAt);
        Assert.Equal(0, issued.Invitation.GraceDaysApplied);
        Assert.Equal(InvitationStatus.Pending, issued.Invitation.Status);
        Assert.Null(issued.Invitation.UserAccountId);
    }

    [Fact]
    public void Issue_with_grace_two_adds_utc_days()
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = IssueValid(contractEnds, graceDays: 2);

        Assert.Equal(
            Instant.FromUtc(new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)),
            issued.Invitation.ExpiresAt);
        Assert.Equal(2, issued.Invitation.GraceDaysApplied);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(91)]
    public void Issue_rejects_invalid_grace(int graceDays)
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var result = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            contractEnds,
            "نامه-۱",
            "پیمانکار",
            "kc-contractor-1",
            graceDays);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.InvitationGraceInvalidCode, result.Error.Code);
    }

    [Fact]
    public void Issue_rejects_when_effective_expiry_is_now_or_past()
    {
        var atNow = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            _clock.UtcNow,
            "نامه-اکنون",
            "پیمانکار",
            "kc-now",
            postContractGraceDays: 0);
        Assert.Equal(IdentityErrors.InvitationAlreadyExpiredCode, atNow.Error.Code);

        var past = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            Instant.FromUtc(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
            "نامه-گذشته",
            "پیمانکار",
            "kc-past",
            postContractGraceDays: 0);
        Assert.Equal(IdentityErrors.InvitationAlreadyExpiredCode, past.Error.Code);
    }

    [Fact]
    public void Issue_rejects_expiry_overflow()
    {
        var result = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            new Instant(DateTimeOffset.MaxValue),
            "نامه-سرریز",
            "پیمانکار",
            "kc-overflow",
            postContractGraceDays: 1);

        Assert.Equal(IdentityErrors.InvitationExpiryInvalidCode, result.Error.Code);
    }

    [Fact]
    public void Issue_requires_core_fields()
    {
        var ends = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(
            CommonErrors.RequiredFieldCode,
            ContractorInvitation.Issue(_clock, Guid.Empty, ContractId, ends, "ل", "ن", "s", 0).Error.Code);
        Assert.Equal(
            CommonErrors.RequiredFieldCode,
            ContractorInvitation.Issue(_clock, ActorId, Guid.Empty, ends, "ل", "ن", "s", 0).Error.Code);
        Assert.Equal(
            CommonErrors.RequiredFieldCode,
            ContractorInvitation.Issue(_clock, ActorId, ContractId, ends, "  ", "ن", "s", 0).Error.Code);
        Assert.Equal(
            CommonErrors.RequiredFieldCode,
            ContractorInvitation.Issue(_clock, ActorId, ContractId, ends, "ل", " ", "s", 0).Error.Code);
        Assert.Equal(
            CommonErrors.RequiredFieldCode,
            ContractorInvitation.Issue(_clock, ActorId, ContractId, ends, "ل", "ن", " ", 0).Error.Code);
    }

    [Fact]
    public void Issue_rejects_invalid_subject_and_overlong_letter()
    {
        var ends = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(
            IdentityErrors.InvitationFieldInvalidCode,
            ContractorInvitation.Issue(_clock, ActorId, ContractId, ends, "ل", "ن", "bad subject", 0).Error.Code);
        Assert.Equal(
            IdentityErrors.InvitationFieldInvalidCode,
            ContractorInvitation.Issue(_clock, ActorId, ContractId, ends, "ل", "ن", new string('x', 201), 0).Error.Code);
        Assert.Equal(
            IdentityErrors.InvitationFieldInvalidCode,
            ContractorInvitation.Issue(
                _clock,
                ActorId,
                ContractId,
                ends,
                new string('ل', 129),
                "ن",
                "kc-ok",
                0).Error.Code);
    }

    [Fact]
    public void Token_hash_is_sha256_of_raw_bytes_not_utf8_plaintext()
    {
        Span<byte> raw = stackalloc byte[32];
        raw.Fill(0x01);
        var plaintext = "AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE";
        Assert.True(InvitationToken.TryHash(plaintext, out var hash));
        Assert.Equal(32, hash.Length);
        Assert.Equal(
            Convert.FromHexString("72cd6e8422c407fb6d098690f1130b7ded7ec2f7f5e1d30bd9d521f015363793"),
            hash);

        var utf8Hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plaintext));
        Assert.False(InvitationToken.FixedTimeEquals(hash, utf8Hash));
    }

    [Fact]
    public void Issue_returns_base64url_token_and_matching_hash()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        Assert.Equal(InvitationToken.PlaintextLength, issued.PlaintextToken.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", issued.PlaintextToken);
        Assert.DoesNotContain('+', issued.PlaintextToken);
        Assert.DoesNotContain('/', issued.PlaintextToken);
        Assert.DoesNotContain('=', issued.PlaintextToken);

        Assert.True(InvitationToken.TryHash(issued.PlaintextToken, out var hash));
        Assert.True(InvitationToken.FixedTimeEquals(issued.Invitation.TokenHash, hash));

        var second = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0, "نامه-۲", "kc-2");
        Assert.NotEqual(issued.PlaintextToken, second.PlaintextToken);
        Assert.False(InvitationToken.FixedTimeEquals(issued.Invitation.TokenHash, second.Invitation.TokenHash));
    }

    [Fact]
    public void Invitation_type_has_no_plaintext_secret_properties()
    {
        var names = typeof(ContractorInvitation).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain(names, name => name.Contains("Plain", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, name => name.Contains("Password", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, name => name.Contains("UserName", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, name => name.Contains("Email", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("TokenHash", names);
        Assert.Equal(typeof(byte[]), typeof(ContractorInvitation).GetProperty("TokenHash")!.PropertyType);
        Assert.DoesNotContain(names, name => name is "Token" or "PlaintextToken");
    }

    [Fact]
    public void Command_shapes_forbid_grace_username_password_and_accept_only_token()
    {
        var issueNames = typeof(IssueContractorInvitation).GetProperties().Select(p => p.Name).ToArray();
        Assert.DoesNotContain("PostContractGraceDays", issueNames);
        Assert.DoesNotContain("GraceDays", issueNames);
        Assert.DoesNotContain("UserName", issueNames);
        Assert.DoesNotContain("Password", issueNames);
        Assert.DoesNotContain("Email", issueNames);

        var acceptNames = typeof(AcceptContractorInvitation).GetProperties().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(["Token", "TraceId"], acceptNames);
    }

    [Fact]
    public void USR02_accept_before_expiry_creates_contractor_login()
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = IssueValid(contractEnds, 0);
        var role = ContractorRole();
        var acceptClock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc)));

        var accepted = issued.Invitation.Accept(acceptClock, role);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(InvitationStatus.Accepted, issued.Invitation.Status);
        Assert.Equal(accepted.Value.Id, issued.Invitation.UserAccountId);
        Assert.Equal(AccountStatus.Active, accepted.Value.Status);
        Assert.Equal(AccountKind.Human, accepted.Value.Kind);
        Assert.Equal("kc-contractor-1", accepted.Value.KeycloakSubjectId);
        Assert.Equal("پیمانکار نمونه", accepted.Value.DisplayName);
        Assert.Equal("contractor:kc-contractor-1", accepted.Value.BusinessCode);
        Assert.Equal(ActorId, accepted.Value.CreatedBy);

        var assignment = Assert.Single(accepted.Value.Assignments);
        Assert.Equal(WellKnownRoleCodes.ContractorUser, assignment.RoleCode);
        Assert.Equal(ScopeKind.Contract, assignment.ScopeKind);
        Assert.Equal([ContractId], assignment.ScopeIds);
        Assert.True(accepted.Value.CanAccessDetailedData(ScopeKind.Contract, ContractId));
        Assert.False(accepted.Value.CanAccessDetailedData(ScopeKind.Contract, OtherContractId));
    }

    [Fact]
    public void USR02_accept_at_or_after_expiry_does_not_create_login()
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = IssueValid(contractEnds, 0);
        var role = ContractorRole();

        var atExpiry = new FixedClock(contractEnds);
        var expiredAt = issued.Invitation.Accept(atExpiry, role);
        Assert.Equal(IdentityErrors.InvitationExpiredCode, expiredAt.Error.Code);
        Assert.Equal(InvitationStatus.Pending, issued.Invitation.Status);
        Assert.Null(issued.Invitation.UserAccountId);

        var after = new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 1, DateTimeKind.Utc)));
        var expiredAfter = issued.Invitation.Accept(after, role);
        Assert.Equal(IdentityErrors.InvitationExpiredCode, expiredAfter.Error.Code);
        Assert.Equal(InvitationStatus.Pending, issued.Invitation.Status);
        Assert.Null(issued.Invitation.UserAccountId);
    }

    [Fact]
    public void Accept_uses_snapshotted_grace_not_a_caller_override()
    {
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = IssueValid(contractEnds, graceDays: 0);
        Assert.Equal(0, issued.Invitation.GraceDaysApplied);

        var method = typeof(ContractorInvitation).GetMethod(nameof(ContractorInvitation.Accept));
        Assert.NotNull(method);
        Assert.Equal(2, method!.GetParameters().Length);
        Assert.DoesNotContain(method.GetParameters(), p => p.Name!.Contains("grace", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Second_accept_is_already_used()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        var role = ContractorRole();
        var first = issued.Invitation.Accept(_clock, role);
        Assert.True(first.IsSuccess);

        var second = issued.Invitation.Accept(_clock, role);
        Assert.Equal(IdentityErrors.InvitationAlreadyUsedCode, second.Error.Code);
        Assert.Equal(first.Value.Id, issued.Invitation.UserAccountId);
    }

    [Fact]
    public void Revoke_then_accept_creates_no_login()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        Assert.True(issued.Invitation.Revoke(_clock, ActorId).IsSuccess);

        var accepted = issued.Invitation.Accept(_clock, ContractorRole());
        Assert.Equal(IdentityErrors.InvitationRevokedCode, accepted.Error.Code);
        Assert.Null(issued.Invitation.UserAccountId);
    }

    [Fact]
    public void Accept_then_revoke_leaves_account_active()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        var account = issued.Invitation.Accept(_clock, ContractorRole()).Value;
        Assert.Equal(IdentityErrors.InvitationNotPendingCode, issued.Invitation.Revoke(_clock, ActorId).Error.Code);
        Assert.Equal(AccountStatus.Active, account.Status);
    }

    [Fact]
    public void Soft_deleted_accept_fails()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        Assert.True(issued.Invitation.SoftDelete(_clock.UtcNow, ActorId).IsSuccess);
        Assert.Equal(
            CommonErrors.AlreadyDeletedCode,
            issued.Invitation.Accept(_clock, ContractorRole()).Error.Code);
        Assert.Null(issued.Invitation.UserAccountId);
    }

    [Fact]
    public void Accept_rejects_non_contractor_role()
    {
        var issued = IssueValid(Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), 0);
        var manager = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;

        var accepted = issued.Invitation.Accept(_clock, manager);
        Assert.Equal(IdentityErrors.InvitationRoleInvalidCode, accepted.Error.Code);
        Assert.Equal(InvitationStatus.Pending, issued.Invitation.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE=")]
    [InlineData("AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQ+")]
    [InlineData("AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQ/")]
    public void TryHash_rejects_malformed_tokens(string? token)
    {
        Assert.False(InvitationToken.TryHash(token, out _));
    }

    private (ContractorInvitation Invitation, string PlaintextToken) IssueValid(
        Instant contractEnds,
        int graceDays,
        string letter = "نامه-۱",
        string subject = "kc-contractor-1")
    {
        var result = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            contractEnds,
            letter,
            "پیمانکار نمونه",
            subject,
            graceDays);
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private RoleDefinition ContractorRole() =>
        RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.ContractorUser,
            "کاربر پیمانکار",
            requiresExplicitScope: true,
            [ScopeKind.Contract]).Value;
}
