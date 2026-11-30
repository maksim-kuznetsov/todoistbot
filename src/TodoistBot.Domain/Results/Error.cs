namespace TodoistBot.Domain.Results;

/// <summary>
/// Ошибка предметной области: код и понятное пользователю сообщение на русском языке.
/// </summary>
public sealed record Error(string Code, string Message)
{
    /// <summary>Отсутствие ошибки (для успешного результата).</summary>
    public static readonly Error None = new(string.Empty, string.Empty);
}
