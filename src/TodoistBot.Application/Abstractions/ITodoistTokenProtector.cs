namespace TodoistBot.Application.Abstractions;

/// <summary>Защита (шифрование) данных авторизации Todoist.</summary>
public interface ITodoistTokenProtector
{
    string ProtectAccess(string accessToken);

    /// <exception cref="System.Security.Cryptography.CryptographicException">
    /// Защищённое значение повреждено или создано с другим purpose.
    /// </exception>
    string UnprotectAccess(string protectedToken);

    string ProtectRefresh(string refreshToken);

    /// <exception cref="System.Security.Cryptography.CryptographicException">
    /// Защищённое значение повреждено или создано с другим purpose.
    /// </exception>
    string UnprotectRefresh(string protectedToken);
}