namespace TodoistBot.Application.Abstractions;

/// <summary>Защита (шифрование) данных авторизации Todoist.</summary>
public interface ITodoistTokenProtector
{
    string ProtectAccess(string accessToken);

    string UnprotectAccess(string protectedToken);

    string ProtectRefresh(string refreshToken);

    string UnprotectRefresh(string protectedToken);
}