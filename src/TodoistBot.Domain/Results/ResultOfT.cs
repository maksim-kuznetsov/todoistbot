namespace TodoistBot.Domain.Results;

/// <summary>
/// Результат операции со значением.
/// </summary>
/// <typeparam name="TValue">Тип возвращаемого значения.</typeparam>
public sealed class Result<TValue> : Result
{
    private readonly TValue? _value;

    internal Result(TValue? value, bool isSuccess, Error error)
        : base(isSuccess, error)
    {
        if (isSuccess && value is null)
        {
            throw new InvalidOperationException("Успешный результат должен содержать значение.");
        }

        _value = value;
    }

    /// <summary>Значение результата. Доступно только при успехе.</summary>
    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Значение недоступно для неуспешного результата.");
}
