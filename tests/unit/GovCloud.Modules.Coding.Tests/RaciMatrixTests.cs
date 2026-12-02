using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class RaciMatrixTests
{
    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void Complete_matrix_copies_normalizes_and_orders_roles_and_preserves_identity_on_replacement()
    {
        var responsible = new[] { "supervisor", " project_control.planning " };
        var nodeId = Guid.NewGuid();
        var matrix = RaciMatrix.Create(_clock, Guid.NewGuid(), nodeId, " acceptance.final ", responsible,
            ["subproject_manager"], ["supervisor"], ["program_manager"]).Value;
        var id = matrix.Id;
        responsible[0] = "tampered";
        Assert.Equal(nodeId, matrix.WbsNodeId);
        Assert.Equal("acceptance.final", matrix.DecisionType);
        Assert.Equal(["project_control.planning", "supervisor"], matrix.ResponsibleRoleCodes);
        Assert.Equal(["subproject_manager"], matrix.AccountableRoleCodes);
        Assert.True(matrix.ReplaceRoles(["supervisor"], [], [], []).IsSuccess);
        Assert.Equal(id, matrix.Id);
        Assert.Equal(["supervisor"], matrix.ResponsibleRoleCodes);
        Assert.Empty(matrix.AccountableRoleCodes);
        Assert.Empty(matrix.ConsultedRoleCodes);
        Assert.Empty(matrix.InformedRoleCodes);
    }

    [Theory]
    [InlineData("Approval")]
    [InlineData("1approval")]
    [InlineData("approval/type")]
    [InlineData("تأیید")]
    [InlineData("approval\nfinal")]
    [InlineData("approval-final")]
    public void Invalid_decision_code_is_rejected(string code)
    {
        Assert.Equal("coding.raci_decision_type_invalid", Create(decision: code).Error.Code);
    }

    [Fact]
    public void Decision_and_role_code_length_boundaries_are_enforced()
    {
        Assert.True(Create(decision: new string('a', 64)).IsSuccess);
        Assert.True(Create(decision: new string('a', 65)).IsFailure);
        Assert.True(Create(responsible: [new string('a', 100)]).IsSuccess);
        Assert.True(Create(responsible: [new string('a', 101)]).IsFailure);
        Assert.True(Create(decision: "").IsSuccess);
        Assert.True(Create(decision: "  ").IsSuccess);
    }

    [Fact]
    public void Responsible_required_accountable_optional_and_at_most_one_and_lists_are_bounded()
    {
        Assert.True(Create(responsible: []).IsFailure);
        Assert.True(RaciMatrix.Create(_clock, Guid.NewGuid(), Guid.NewGuid(), "", null, null, null, null).IsFailure);
        Assert.True(Create(accountable: []).IsSuccess);
        Assert.True(Create(accountable: ["manager", "supervisor"]).IsFailure);
        var boundary = Enumerable.Range(0, 32).Select(index => "role_" + index).ToArray();
        Assert.True(Create(responsible: boundary, consulted: boundary, informed: boundary).IsSuccess);
        var tooMany = boundary.Append("role_extra").ToArray();
        Assert.True(Create(responsible: tooMany).IsFailure);
        Assert.True(Create(consulted: tooMany).IsFailure);
        Assert.True(Create(informed: tooMany).IsFailure);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("role-code")]
    [InlineData("Role")]
    [InlineData("ناظر")]
    [InlineData("role\nname")]
    public void Invalid_role_codes_are_rejected_without_partial_replacement(string code)
    {
        var matrix = Create().Value;
        Assert.True(matrix.ReplaceRoles(["new_role"], [], [code], []).IsFailure);
        Assert.Equal(["planner"], matrix.ResponsibleRoleCodes);
        Assert.Equal(["manager"], matrix.AccountableRoleCodes);
    }

    [Fact]
    public void Duplicate_roles_in_any_list_are_rejected_after_trimming_but_cross_list_membership_is_valid()
    {
        Assert.True(Create(responsible: ["planner", " planner "]).IsFailure);
        Assert.True(Create(accountable: ["manager", "manager"]).IsFailure);
        Assert.True(Create(consulted: ["planner", "planner"]).IsFailure);
        Assert.True(Create(informed: ["planner", "planner"]).IsFailure);
        Assert.True(Create(responsible: ["manager"], accountable: ["manager"], consulted: ["manager"], informed: ["manager"]).IsSuccess);
    }

    [Fact]
    public void Empty_identity_and_deleted_matrix_fail_safely()
    {
        Assert.True(RaciMatrix.Create(_clock, Guid.Empty, Guid.NewGuid(), "", ["planner"], [], [], []).IsFailure);
        Assert.True(RaciMatrix.Create(_clock, Guid.NewGuid(), Guid.Empty, "", ["planner"], [], [], []).IsFailure);
        var matrix = Create().Value;
        Assert.True(matrix.SoftDelete(_clock.UtcNow, Guid.NewGuid()).IsSuccess);
        Assert.True(matrix.ReplaceRoles(["planner"], [], [], []).IsFailure);
    }

    private GovCloud.SharedKernel.Results.Result<RaciMatrix> Create(
        string decision = "",
        IReadOnlyList<string>? responsible = null,
        IReadOnlyList<string>? accountable = null,
        IReadOnlyList<string>? consulted = null,
        IReadOnlyList<string>? informed = null) =>
        RaciMatrix.Create(_clock, Guid.NewGuid(), Guid.NewGuid(), decision,
            responsible ?? ["planner"], accountable ?? ["manager"], consulted ?? [], informed ?? []);

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant UtcNow => now;
    }
}
