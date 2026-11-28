namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Module row from requirements matrix §7. Names are stable codes for the decision service.
/// </summary>
public enum AuthorizationResourceType
{
    StrategicDashboard = 1,
    PlanProgress = 2,
    CostPayment = 3,
    ContractObligation = 4,
    RiskIssueAction = 5,
    ChangeRequest = 6,
    ContractorEvaluation = 7,
    Document = 8,
    UsersAndConfiguration = 9,
    AuditLog = 10,
}
