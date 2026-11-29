using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class LoginAuditTests
{
    private static readonly Instant Now = Instant.FromUtc(new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc));
    private static readonly Guid UserId = Guid.Parse("019a0713-0000-7000-8000-000000000001");

    [Fact]
    public async Task Success_and_failure_use_independent_append_and_stable_actions()
    {
        var writer = new CapturingWriter();
        var audit = new LoginAudit(writer);
        var account = new AuthenticatedAccount(
            UserId,
            "subject-1",
            "کاربر",
            AccountKindDto.Human,
            [
                new RoleAssignmentView(
                    Guid.Parse("019a0713-0000-7000-8000-000000000011"),
                    Guid.Parse("019a0713-0000-7000-8000-000000000012"),
                    "program_manager",
                    false,
                    ScopeKindDto.Program,
                    [Guid.Parse("019a0713-0000-7000-8000-000000000013")],
                    true),
            ]);

        var success = await audit.RecordSuccessAsync(account, "192.0.2.10", "trace-ok");
        var failure = await audit.RecordFailureAsync(null, null, "trace-fail");

        Assert.True(success.IsSuccess);
        Assert.True(failure.IsSuccess);
        Assert.Equal(2, writer.Drafts.Count);
        Assert.Equal(AuditActions.LoginSuccess, writer.Drafts[0].Action);
        Assert.Equal("program_manager", writer.Drafts[0].ActiveRole);
        Assert.Equal(AuditActions.LoginFailure, writer.Drafts[1].Action);
        Assert.Equal(LoginAuditActors.Unknown, writer.Drafts[1].ActorId);
        Assert.All(writer.Drafts, draft => Assert.Equal(DataClassification.Normal.Code, draft.ClassificationCode));
        Assert.Equal(0, writer.EnlistedCalls);
    }

    private sealed class CapturingWriter : IAuditEventWriter
    {
        public List<AuditEventDraft> Drafts { get; } = [];

        public int EnlistedCalls { get; private set; }

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default)
        {
            Drafts.Add(draft);
            return Task.FromResult(Result.Success(new AuditEventReceipt(
                Guid.NewGuid(),
                Now,
                Drafts.Count,
                new string('0', 64),
                new string('a', 64))));
        }

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            System.Data.Common.DbTransaction transaction,
            CancellationToken cancellationToken = default)
        {
            EnlistedCalls++;
            throw new InvalidOperationException("Login audit must not enlist.");
        }
    }
}
