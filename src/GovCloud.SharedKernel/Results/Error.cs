namespace GovCloud.SharedKernel.Results;

/// <summary>
/// Expected business failure. <see cref="Code"/> is stable for logs; <see cref="Message"/> is Persian for users (UX-07).
/// </summary>
public readonly record struct Error
{
    public Error(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Code = code;
        Message = message;
    }

    public string Code { get; }

    public string Message { get; }

    public override string ToString() => $"{Code}: {Message}";
}
