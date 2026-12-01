namespace TodoistBot.Application.Todoist.Link;

/// <summary>Тексты сценария /link.</summary>
public static class LinkMessages
{
    public const string ButtonText = "Открыть Todoist";

    public static string BuildPrompt(int lifetimeMinutes)
        => "Привязка аккаунта Todoist.\n"
         + "Откройте страницу Todoist и предоставьте боту доступ к задачам.\n"
         + $"Ссылка действует {lifetimeMinutes} мин. Если передумали — отправьте /cancel.";

    public static string BuildAlreadyLinked(string displayName)
        => $"Аккаунт Todoist уже привязан: {displayName}.\n"
         + "Чтобы привязать другой аккаунт, сначала отвяжите текущий: /unlink.";

    public const string StartFailed =
        "Не удалось начать привязку. Попробуйте ещё раз через /link.";
}