using System.Text.RegularExpressions;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Catalog entry for an application permission. Grants live on <see cref="RolePermission"/>.
/// </summary>
[EntityDescription("تعریف مجوز")]
public sealed class PermissionDefinition : Entity
{
    private static readonly Regex CodePattern = new(
        @"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(250));

    [ColumnDescription("کد پایدار مجوز")]
    public string Code => BusinessCode;

    [ColumnDescription("نام نمایشی")]
    public string DisplayName { get; private set; } = string.Empty;

    private PermissionDefinition()
    {
    }

    private PermissionDefinition(
        Guid id,
        string code,
        Instant createdAt,
        Guid createdBy,
        string displayName)
        : base(id, code, createdAt, createdBy)
    {
        DisplayName = displayName;
    }

    public static Result<PermissionDefinition> Create(
        IClock clock,
        Guid actorId,
        string code,
        string displayName)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (string.IsNullOrWhiteSpace(code)
            || code.Trim().Length > 100
            || !CodePattern.IsMatch(code.Trim()))
        {
            return Result.Failure<PermissionDefinition>(IdentityErrors.PermissionCodeInvalid());
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return Result.Failure<PermissionDefinition>(CommonErrors.RequiredField(nameof(DisplayName)));
        }

        var identity = NewIdentity(clock, code.Trim());
        if (identity.IsFailure)
        {
            return Result.Failure<PermissionDefinition>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new PermissionDefinition(id, code.Trim(), createdAt, actorId, displayName.Trim()));
    }
}
