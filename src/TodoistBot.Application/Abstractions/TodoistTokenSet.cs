namespace TodoistBot.Application.Abstractions;

/// <summary>Выданные Todoist данные авторизации.</summary>
public sealed record TodoistTokenSet(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAtUtc,
    string Scope)
{
    /// <summary>
    /// Маскирует секреты: автогенерируемый <c>ToString()</c> у record печатал бы токены,
    /// поэтому любое случайное логирование объекта не должно раскрывать access/refresh token.
    /// </summary>
    public override string ToString()
        => $"{nameof(TodoistTokenSet)} {{ {nameof(ExpiresAtUtc)} = {ExpiresAtUtc:O}, "
            + $"{nameof(Scope)} = {Scope}, {nameof(AccessToken)} = ***, {nameof(RefreshToken)} = *** }}";
}