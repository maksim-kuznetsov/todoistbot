namespace TodoistBot.Application.Todoist.Authorization;

/// <summary>Тексты завершения авторизации Todoist.</summary>
public static class AuthorizationMessages
{
    public static string BuildSuccess(string displayName)
        => $"Аккаунт Todoist привязан: {displayName}.\n"
         + "/status — состояние привязки, /unlink — отвязать.";
}