using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Seed catalog for initial roles from plan.md stage 5 + matrix §7 (plan wins on specialist starring).
/// </summary>
public static class RoleCatalog
{
    private static readonly ScopeKind[] ProgramOnly = [ScopeKind.Program];
    private static readonly ScopeKind[] SubprojectOnly = [ScopeKind.Subproject];
    private static readonly ScopeKind[] ContractOnly = [ScopeKind.Contract];
    private static readonly ScopeKind[] SubprojectOrContract = [ScopeKind.Subproject, ScopeKind.Contract];

    public static IReadOnlyList<(string Code, string DisplayName, bool RequiresExplicitScope, IReadOnlyList<ScopeKind> Allowed)> Defaults { get; } =
    [
        (WellKnownRoleCodes.SteeringCommitteeMember, "عضو کمیته راهبری", false, ProgramOnly),
        (WellKnownRoleCodes.ProgramManager, "مدیر پروژه ابر دولت", false, ProgramOnly),
        (WellKnownRoleCodes.SubprojectManager, "مدیر زیرپروژه", true, SubprojectOnly),
        (WellKnownRoleCodes.ContractOwner, "مسئول قرارداد", true, ContractOnly),
        (WellKnownRoleCodes.Supervisor, "ناظر", false, ProgramOnly),
        (WellKnownRoleCodes.ProjectControlPlanning, "کارشناس کنترل پروژه — برنامه‌ریزی", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlCost, "کارشناس کنترل پروژه — هزینه", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlRisk, "کارشناس کنترل پروژه — ریسک", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlContract, "کارشناس کنترل پروژه — قرارداد", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlQuality, "کارشناس کنترل پروژه — کیفیت", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlDocuments, "کارشناس کنترل پروژه — اسناد", true, SubprojectOrContract),
        (WellKnownRoleCodes.ProjectControlSecurity, "کارشناس کنترل پروژه — امنیت", true, SubprojectOrContract),
        (WellKnownRoleCodes.ContractorUser, "کاربر پیمانکار", true, ContractOnly),
        (WellKnownRoleCodes.BeneficiaryRepresentative, "نماینده دستگاه بهره‌بردار", true, SubprojectOrContract),
        (WellKnownRoleCodes.SystemAdministrator, "مدیر سامانه", false, ProgramOnly),
        (WellKnownRoleCodes.Auditor, "ممیز", false, ProgramOnly),
        (WellKnownRoleCodes.MachineAccount, "حساب سامانه‌ای", true, SubprojectOrContract),
    ];

    public static Result<IReadOnlyList<RoleDefinition>> CreateDefaults(IClock clock, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var roles = new List<RoleDefinition>(Defaults.Count);
        foreach (var (code, displayName, requiresExplicitScope, allowed) in Defaults)
        {
            var created = RoleDefinition.Create(clock, actorId, code, displayName, requiresExplicitScope, allowed);
            if (created.IsFailure)
            {
                return Result.Failure<IReadOnlyList<RoleDefinition>>(created.Error);
            }

            roles.Add(created.Value);
        }

        return Result.Success<IReadOnlyList<RoleDefinition>>(roles);
    }
}
