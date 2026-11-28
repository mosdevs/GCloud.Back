using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Grant of one permission to one role. Absence of a row means the role does not have that permission.
/// </summary>
[EntityDescription("اعطای مجوز به نقش")]
public sealed class RolePermission : Entity
{
    [ColumnDescription("شناسه تعریف نقش")]
    public Guid RoleDefinitionId { get; private set; }

    [ColumnDescription("شناسه تعریف مجوز")]
    public Guid PermissionDefinitionId { get; private set; }

    [ColumnDescription("کد پایدار نقش در زمان اعطا")]
    public string RoleCode { get; private set; } = string.Empty;

    [ColumnDescription("کد پایدار مجوز در زمان اعطا")]
    public string PermissionCode { get; private set; } = string.Empty;

    private RolePermission()
    {
    }

    private RolePermission(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid roleDefinitionId,
        Guid permissionDefinitionId,
        string roleCode,
        string permissionCode)
        : base(id, businessCode, createdAt, createdBy)
    {
        RoleDefinitionId = roleDefinitionId;
        PermissionDefinitionId = permissionDefinitionId;
        RoleCode = roleCode;
        PermissionCode = permissionCode;
    }

    public static Result<RolePermission> Create(
        IClock clock,
        Guid actorId,
        RoleDefinition role,
        PermissionDefinition permission)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(permission);

        var businessCode = $"{role.Code}:{permission.Code}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<RolePermission>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new RolePermission(
                id,
                businessCode,
                createdAt,
                actorId,
                role.Id,
                permission.Id,
                role.Code,
                permission.Code));
    }
}
