using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Common;

public class Result
{
    protected Result(bool isSuccess, ApiError? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public ApiError? Error { get; }

    public static Result Success() => new(true, null);

    public static Result Failure(string code, string message, ErrorType type, IReadOnlyDictionary<string, string[]>? validationErrors = null) =>
        new(false, new ApiError(code, message, type, ValidationErrors: validationErrors));

    public static Result Failure(ApiError error) => new(false, error);
}

public sealed class Result<T> : Result
{
    private Result(T value) : base(true, null) => Value = value;
    private Result(ApiError error) : base(false, error) => Value = default;

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value);

    public new static Result<T> Failure(string code, string message, ErrorType type, IReadOnlyDictionary<string, string[]>? validationErrors = null) =>
        new(new ApiError(code, message, type, ValidationErrors: validationErrors));

    public new static Result<T> Failure(ApiError error) => new(error);
}
