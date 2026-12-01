using Microsoft.Extensions.Options;

namespace GovCloud.Modules.Coding.Application;

public sealed class CodingTreeOptionsValidator : IValidateOptions<CodingTreeOptions>
{
    public const int MinDepth = 1;
    public const int MaxDepth = 50;
    public const int MinChildren = 1;
    public const int MaxChildren = 10_000;

    public ValidateOptionsResult Validate(string? name, CodingTreeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxTreeDepth < MinDepth || options.MaxTreeDepth > MaxDepth)
        {
            return ValidateOptionsResult.Fail(
                $"Coding:Tree:MaxTreeDepth must be between {MinDepth} and {MaxDepth}.");
        }

        if (options.MaxChildrenPerNode < MinChildren || options.MaxChildrenPerNode > MaxChildren)
        {
            return ValidateOptionsResult.Fail(
                $"Coding:Tree:MaxChildrenPerNode must be between {MinChildren} and {MaxChildren}.");
        }

        return ValidateOptionsResult.Success;
    }
}
