using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GovCloud.Host.IntegrationTests.Authentication;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GovCloud.Host.IntegrationTests;

public sealed class AuditEndpointsTests
{
    [Fact]
    public async Task Oversized_export_is_rejected_without_partial_csv_and_secondary_audit_failure_is_closed()
    {
        using var setup = new Setup();
        setup.Login(export: true);
        setup.Reader.Count = 5001;
        using var oversized = await setup.Client.GetAsync(setup.ExportUrl);
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
        Assert.Equal("limit_rejected", Assert.Single(setup.Writer.Drafts).Changes[0].After);
        setup.Writer.Throw = true;
        setup.Reader.Fail = true;
        using var failure = await setup.Client.GetAsync(setup.ExportUrl);
        Assert.Equal(HttpStatusCode.InternalServerError, failure.StatusCode);
        Assert.NotEqual("text/csv", failure.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Confidential_lookahead_is_not_reported_as_viewed_and_export_rejects_page_limit()
    {
        using var setup = new Setup();
        setup.Login(export: true);
        setup.Reader.ConfidentialLookahead = true;
        setup.Writer.Fail = true;
        using var page = await setup.Client.GetAsync(setup.Url);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Empty(setup.Writer.Drafts);
        using var invalid = await setup.Client.GetAsync(setup.Url.Replace("events?", "events/export?", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Empty(setup.Writer.Drafts);
    }

    [Fact]
    public async Task Global_audit_requires_protected_capability_and_mfa_beyond_program_administration()
    {
        using var setup = new Setup();
        var url = setup.Url.Replace($"&subprojectId={setup.Subproject}", "", StringComparison.Ordinal) + "&global=true";
        setup.LoginAdministrator(globalCapability: false, mfa: true);
        using var scopedAdmin = await setup.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, scopedAdmin.StatusCode);
        Assert.Null(setup.Reader.Access);
        setup.LoginAdministrator(globalCapability: true, mfa: false);
        using var noMfa = await setup.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, noMfa.StatusCode);
        Assert.Null(setup.Reader.Access);
        setup.LoginAdministrator(globalCapability: true, mfa: true);
        using var globalAdmin = await setup.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, globalAdmin.StatusCode);
        Assert.True(setup.Reader.Access!.Global);
        Assert.Null(setup.Reader.Access.SubprojectId);
    }

    [Fact]
    public async Task Read_enforces_scope_view_only_export_and_stable_next_page()
    {
        using var setup = new Setup();
        setup.Login();
        using var response = await setup.Client.GetAsync(setup.Url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<AuditLogPage>();
        Assert.Single(page!.Items);
        Assert.Equal(1, page.NextSequence);
        Assert.Equal(setup.Subproject, setup.Reader.Access!.SubprojectId);
        Assert.Equal(["normal"], setup.Reader.Access.Classifications);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        using var export = await setup.Client.GetAsync(setup.ExportUrl);
        Assert.Equal(HttpStatusCode.Forbidden, export.StatusCode);
        setup.Ownership.Allowed = false;
        using var unrelated = await setup.Client.GetAsync(setup.Url);
        Assert.Equal(HttpStatusCode.Forbidden, unrelated.StatusCode);
        using var globals = await setup.Client.GetAsync(setup.Url + "&global=true");
        Assert.Equal(HttpStatusCode.BadRequest, globals.StatusCode);
    }

    [Fact]
    public async Task Export_requires_grant_records_preparation_and_fails_closed_when_audit_fails()
    {
        using var setup = new Setup();
        setup.Login(export: true);
        var url = setup.ExportUrl;
        using var response = await setup.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(AuditActions.Export, Assert.Single(setup.Writer.Drafts).Action);
        Assert.Equal("prepared", setup.Writer.Drafts[0].Changes[0].After);
        setup.Writer.Fail = true;
        using var failed = await setup.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_and_invalid_time_are_rejected_and_unknown_failure_is_not_exported()
    {
        using var setup = new Setup();
        using var anonymous = await setup.Client.GetAsync(setup.Url);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        setup.Login(export: true);
        using var invalid = await setup.Client.GetAsync(setup.Url.Replace("2026-12-02", "2027-12-02", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Null(setup.Reader.Access);
        setup.Reader.Fail = true;
        using var failed = await setup.Client.GetAsync(setup.ExportUrl);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal("failed", Assert.Single(setup.Writer.Drafts).Changes[0].After);
    }

    private sealed class Setup : IDisposable
    {
        private readonly AuthenticationApiFactory _base = new();
        private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> _factory;
        public Guid Program { get; } = Guid.NewGuid();
        public Guid Subproject { get; } = Guid.NewGuid();
        public Reader Reader { get; } = new();
        public Writer Writer { get; } = new();
        public Ownership Ownership { get; } = new();
        public HttpClient Client { get; }
        public string Url => $"/api/v1/audit/events?programId={Program}&subprojectId={Subproject}&from=2026-12-01T00:00:00Z&to=2026-12-02T00:00:00Z&limit=1";
        public string ExportUrl => Url.Replace("events?", "events/export?", StringComparison.Ordinal).Replace("&limit=1", "", StringComparison.Ordinal);
        public Setup()
        {
            _factory = _base.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuditLogReader>(); services.AddSingleton<IAuditLogReader>(Reader);
                services.RemoveAll<IAuditEventWriter>(); services.AddSingleton<IAuditEventWriter>(Writer);
                services.RemoveAll<IIdentityScopeOwnershipQuery>(); services.AddSingleton<IIdentityScopeOwnershipQuery>(Ownership);
            }));
            Client = _factory.CreateClient();
        }

        public void Login(bool export = false)
        {
            var grants = new List<AuthorizationPolicyGrant> { new("audit_reader", AuthorizationResourceType.AuditLog, AuthorizationAction.View, true, false, Program) };
            if (export) { grants.Add(new("audit_reader", AuthorizationResourceType.AuditLog, AuthorizationAction.Export, true, false, Program)); }
            _base.Accounts.Set("reader", LocalAccountLookup.Active(new AuthenticatedAccount(Guid.NewGuid(), "reader", "reader", AccountKindDto.Human,
                [new(Guid.NewGuid(), Guid.NewGuid(), "audit_reader", true, ScopeKindDto.Subproject, [Subproject], true)])
            { PolicyGrants = grants, MfaSatisfied = true }));
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _base.Keys.Mint("reader",
                extraClaims: [new System.Security.Claims.Claim("amr", "pwd"), new System.Security.Claims.Claim("amr", "otp")]));
        }

        public void LoginAdministrator(bool globalCapability, bool mfa)
        {
            _base.Accounts.Set("reader", LocalAccountLookup.Active(new AuthenticatedAccount(Guid.NewGuid(), "reader", "reader", AccountKindDto.Human,
                [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator, false, ScopeKindDto.Program, [Program], true)])
            {
                PolicyGrants = [
                    new(WellKnownRoleCodes.SystemAdministrator, AuthorizationResourceType.AuditLog, AuthorizationAction.View, false, false),
                    new(WellKnownRoleCodes.SystemAdministrator, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.ManageAccounts, false, false)],
                MfaSatisfied = mfa,
                CanReadGlobalAudit = globalCapability
            }));
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _base.Keys.Mint("reader",
                extraClaims: mfa ? [new System.Security.Claims.Claim("amr", "pwd"), new System.Security.Claims.Claim("amr", "otp")] : []));
        }

        public void Dispose() { Client.Dispose(); _factory.Dispose(); _base.Dispose(); }
    }

    private sealed class Reader : IAuditLogReader
    {
        public AuditLogAccess? Access { get; private set; }
        public bool Fail { get; set; }
        public bool ConfidentialLookahead { get; set; }
        public int Count { get; set; } = 2;
        public Task<IReadOnlyList<AuditLogEntry>> ReadAsync(AuditLogQuery query, AuditLogAccess access, CancellationToken cancellationToken = default)
        {
            Access = access;
            if (Fail) { throw new InvalidOperationException("test provider failure"); }
            if (Count > 2)
            {
                return Task.FromResult<IReadOnlyList<AuditLogEntry>>(Enumerable.Range(1, Count).Select(i =>
                    new AuditLogEntry(Guid.NewGuid(), i, query.From, Guid.NewGuid(), "view", "x", null, access.SubprojectId, "normal")).ToArray());
            }
            return Task.FromResult<IReadOnlyList<AuditLogEntry>>([new(Guid.NewGuid(), 1, query.From, Guid.NewGuid(), "view", "x", null, access.SubprojectId, "normal"),
                new(Guid.NewGuid(), 2, query.From, Guid.NewGuid(), "view", "x", null, access.SubprojectId, ConfidentialLookahead ? "confidential" : "normal")]);
        }
    }

    private sealed class Ownership : IIdentityScopeOwnershipQuery
    {
        public bool Allowed { get; set; } = true;
        public Task<bool> BelongsToProgramAsync(Guid programId, ScopeKindDto kind, Guid scopeId, CancellationToken cancellationToken = default) => Task.FromResult(Allowed);
    }

    private sealed class Writer : IAuditEventWriter
    {
        public List<AuditEventDraft> Drafts { get; } = [];
        public bool Fail { get; set; }
        public bool Throw { get; set; }
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default)
        {
            if (Throw) { throw new InvalidOperationException("test audit outage"); }
            Drafts.Add(draft);
            return Task.FromResult(Fail ? Result.Failure<AuditEventReceipt>(new Error("test.failed", "test")) : Result.Success(new AuditEventReceipt(Guid.NewGuid(), default, 1, "", "")));
        }
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) => AppendAsync(draft, cancellationToken);
    }
}
