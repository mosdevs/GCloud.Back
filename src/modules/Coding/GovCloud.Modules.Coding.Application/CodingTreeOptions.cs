namespace GovCloud.Modules.Coding.Application;

public sealed class CodingTreeOptions
{
    public const string SectionName = "Coding:Tree";
    public const int DefaultMaxTreeDepth = 10;
    public const int DefaultMaxChildrenPerNode = 200;

    public int MaxTreeDepth { get; set; } = DefaultMaxTreeDepth;

    public int MaxChildrenPerNode { get; set; } = DefaultMaxChildrenPerNode;
}
