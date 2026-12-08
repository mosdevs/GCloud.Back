using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ConfidentialViewAccessTests
{
    private static readonly Guid UserId = Guid.Parse("019a0712-0000-7000-8000-000000000001");
    private static readonly Guid ProgramId = Guid.Parse("019a0712-0000-7000-8000-000000000002");
    private static readonly Guid ResourceId = Guid.Parse("019a0712-0000-7000-8000-000000000003");
    private static readonly Instant Now = Instant.FromUtc(new DateTime(2026, 12, 4, 13, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task Allowed_confidential_view_appends_once()
    {
        var writer = new CapturingWriter();
        var access = new ConfidentialViewAccess(new AuthorizationDecisionService(), writer);
        var subject = Subject(WellKnownRoleCodes.ProgramManager);

        var result = await access.ViewAsync(
            subject,
            Resource(DataClassification.Confidential.Code),
            "203.0.113.50",
            "trace-view");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsAllowed);
        Assert.NotNull(writer.Independent);
        Assert.Equal(AuditActions.ConfidentialView, writer.Independent!.Action);
        Assert.Null(writer.Transaction);
    }

    [Fact]
    public async Task Denied_or_non_confidential_view_does_not_append()
    {
        var writer = new CapturingWriter();
        var access = new ConfidentialViewAccess(new AuthorizationDecisionService(), writer);
        var subject = Subject(WellKnownRoleCodes.ProgramManager);

        var denied = await access.ViewAsync(
            subject,
            Resource(DataClassification.Confidential.Code) with { ProgramId = null },
            null,
            null);
        var normal = await access.ViewAsync(
            subject,
            Resource(DataClassification.Normal.Code),
            null,
            null);

        Assert.True(denied.IsSuccess);
        Assert.False(denied.Value.IsAllowed);
        Assert.True(normal.IsSuccess);
        Assert.True(normal.Value.IsAllowed);
        Assert.Null(writer.Independent);
        Assert.Null(writer.Enlisted);
    }

    [Fact]
    public async Task Append_failure_is_returned_and_decision_is_not_success_payload()
    {
        var writer = new CapturingWriter { Fail = true };
        var access = new ConfidentialViewAccess(new AuthorizationDecisionService(), writer);
        await using var transaction = new FakeTransaction();

        var result = await access.ViewAsync(
            Subject(WellKnownRoleCodes.ProgramManager),
            Resource(DataClassification.Confidential.Code),
            null,
            null,
            transaction);

        Assert.True(result.IsFailure);
        Assert.Same(transaction, writer.Transaction);
    }

    private static AuthorizationSubject Subject(string roleCode) =>
        new(
            UserId,
            AccountKindDto.Human,
            IsActive: true,
            [
                new RoleAssignmentView(
                    Guid.Parse("019a0712-0000-7000-8000-000000000011"),
                    Guid.Parse("019a0712-0000-7000-8000-000000000012"),
                    roleCode,
                    RequiresExplicitScope: false,
                    ScopeKindDto.Program,
                    [ProgramId],
                    GrantsDetailedDataAccess: true),
            ])
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray() };

    private static AuthorizationResource Resource(string classification) =>
        new(
            AuthorizationResourceType.Document,
            ResourceId,
            ProgramId,
            ClassificationCode: classification);

    private sealed class CapturingWriter : IAuditEventWriter
    {
        public bool Fail { get; set; }

        public AuditEventDraft? Independent { get; private set; }

        public AuditEventDraft? Enlisted { get; private set; }

        public DbTransaction? Transaction { get; private set; }

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default)
        {
            Independent = draft;
            return Task.FromResult(Receipt(draft));
        }

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            DbTransaction transaction,
            CancellationToken cancellationToken = default)
        {
            Enlisted = draft;
            Transaction = transaction;
            return Task.FromResult(Receipt(draft));
        }

        private Result<AuditEventReceipt> Receipt(AuditEventDraft draft) =>
            Fail
                ? Result.Failure<AuditEventReceipt>(new Error("audit.test", "شکست تستی."))
                : Result.Success(new AuditEventReceipt(
                    Guid.Parse("019a0712-0000-7000-8000-0000000000aa"),
                    Now,
                    1,
                    new string('0', 64),
                    new string('a', 64)));
    }

    private sealed class FakeTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;

        protected override DbConnection? DbConnection => null;

        public override void Commit()
        {
        }

        public override void Rollback()
        {
        }
    }
}
