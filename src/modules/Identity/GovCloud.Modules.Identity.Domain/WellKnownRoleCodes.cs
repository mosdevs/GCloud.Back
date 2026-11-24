namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Stable role codes. Display names are data and may be renamed without changing code.
/// </summary>
public static class WellKnownRoleCodes
{
    public const string SteeringCommitteeMember = "steering_committee_member";
    public const string ProgramManager = "program_manager";
    public const string SubprojectManager = "subproject_manager";
    public const string ContractOwner = "contract_owner";
    public const string Supervisor = "supervisor";
    public const string ProjectControlPlanning = "project_control.planning";
    public const string ProjectControlCost = "project_control.cost";
    public const string ProjectControlRisk = "project_control.risk";
    public const string ProjectControlContract = "project_control.contract";
    public const string ProjectControlQuality = "project_control.quality";
    public const string ProjectControlDocuments = "project_control.documents";
    public const string ProjectControlSecurity = "project_control.security";
    public const string ContractorUser = "contractor_user";
    public const string BeneficiaryRepresentative = "beneficiary_representative";
    public const string SystemAdministrator = "system_administrator";
    public const string Auditor = "auditor";
    public const string MachineAccount = "machine_account";
}
