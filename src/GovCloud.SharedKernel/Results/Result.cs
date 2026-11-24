namespace GovCloud.SharedKernel.Results;

/// <summary>
/// Outcome of an expected business operation. Exceptions remain for programmer and infrastructure faults only.
/// </summary>
public readonly struct Result
{
    private readonly Error _error;

    private Result(bool isSuccess, Error error)
    {
        IsSuccess = isSuccess;
        _error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error Error
    {
        get
        {
            if (IsSuccess)
            {
                throw new InvalidOperationException("Successful result has no error.");
            }

            return _error;
        }
    }

    public static Result Success() => new(true, default);

    public static Result Failure(Error error) => new(false, error);

    public static Result<T> Success<T>(T value) => Result<T>.Success(value);

    public static Result<T> Failure<T>(Error error) => Result<T>.Failure(error);
}

/// <summary>
/// Typed successful value or a shared <see cref="Error"/>.
/// </summary>
public readonly struct Result<T>
{
    private readonly T? _value;
    private readonly Error _error;

    private Result(bool isSuccess, T? value, Error error)
    {
        IsSuccess = isSuccess;
        _value = value;
        _error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public T Value
    {
        get
        {
            if (!IsSuccess)
            {
                throw new InvalidOperationException("Failure result has no value.");
            }

            return _value!;
        }
    }

    public Error Error
    {
        get
        {
            if (IsSuccess)
            {
                throw new InvalidOperationException("Successful result has no error.");
            }

            return _error;
        }
    }

    public static Result<T> Success(T value) => new(true, value, default);

    public static Result<T> Failure(Error error) => new(false, default, error);

    public Result ToResult() => IsSuccess ? Result.Success() : Result.Failure(Error);
}
