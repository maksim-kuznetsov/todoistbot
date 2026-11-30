namespace TodoistBot.Application.Commands.Start;

/// <summary>Тексты приветствия и вспомогательная логика (на русском языке).</summary>
public static class StartMessages
{
    /// <summary>Замещающее обращение, если имя пользователя недоступно.</summary>
    public const string DefaultDisplayName = "друг";

    public static string ResolveDisplayName(string? firstName)
        => string.IsNullOrWhiteSpace(firstName) ? DefaultDisplayName : firstName.Trim();

    public static string BuildWelcome(string displayName)
        => $"Привет, {displayName}! Я бот для управления задачами Todoist.\n"
         + "Аккаунт Todoist пока не привязан — привязка появится в следующих обновлениях.\n"
         + "Введите /help, чтобы увидеть доступные команды.";
}
