namespace TodoistBot.Domain.Results;

/// <summary>
/// Результат операции без значения. Используется для ожидаемых исходов вместо исключений
/// (принцип VI конституции).
/// </summary>
public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (isSuccess && error != Error.None)
        {
            throw new InvalidOperationException("Успешный результат не может содержать ошибку.");
        }

        if (!isSuccess && error == Error.None)
        {
            throw new InvalidOperationException("Неуспешный результат должен содержать ошибку.");
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public Error Error { get; }

    public static Result Success() => new(true, Error.None);

    public static Result Failure(Error error) => new(false, error);

    public static Result<TValue> Success<TValue>(TValue value) => new(value, true, Error.None);

    public static Result<TValue> Failure<TValue>(Error error) => new(default, false, error);
}
