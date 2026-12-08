using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

[EntityDescription("سیاست اجرایی مجوز نقش و منبع و کنش")]
public sealed class AuthorizationPolicyRule : Entity
{
    [ColumnDescription("شناسه نقش")]
    public Guid RoleDefinitionId { get; private set; }

    [ColumnDescription("کد نوع منبع")]
    public int ResourceType { get; private set; }

    [ColumnDescription("کد کنش")]
    public int Action { get; private set; }

    [ColumnDescription("محدودیت مشاهده نتیجه خود")]
    public bool RequiresOwnResult { get; private set; }

    private AuthorizationPolicyRule() { }

    private AuthorizationPolicyRule(Guid id, string code, Instant now, Guid actor, Guid roleId, int resource, int action, bool own)
        : base(id, code, now, actor)
    {
        RoleDefinitionId = roleId;
        ResourceType = resource;
        Action = action;
        RequiresOwnResult = own;
    }

    public static Result<AuthorizationPolicyRule> Create(IClock clock, Guid actor, Guid roleId, int resource, int action, bool own = false)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (actor == Guid.Empty || roleId == Guid.Empty || resource is < 1 or > 10 || action is < 1 or > 7
            || (own && (resource != 7 || action != 1)))
        {
            return Result.Failure<AuthorizationPolicyRule>(new Error("identity.policy_invalid", "سیاست مجوز معتبر نیست."));
        }

        var code = $"{roleId:N}:{resource}:{action}";
        var identity = NewIdentity(clock, code).Value;
        return Result.Success(new AuthorizationPolicyRule(identity.Id, code, identity.CreatedAt, actor, roleId, resource, action, own));
    }
}
