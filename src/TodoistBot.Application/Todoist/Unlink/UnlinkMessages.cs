namespace TodoistBot.Application.Todoist.Unlink;

/// <summary>Тексты сценария отвязки Todoist.</summary>
public static class UnlinkMessages
{
    public const string ButtonConfirm = "Да, отвязать";
    public const string ButtonCancel = "Отмена";

    public const string NotLinked =
        "Аккаунт Todoist не привязан — отвязывать нечего.\n"
        + "Отправьте /link, чтобы привязать аккаунт.";

    public const string Cancelled =
        "Отвязка отменена. Привязка не изменена.";

    public const string Success =
        "Аккаунт Todoist отвязан. Доступ бота отозван.\n"
        + "/link — привязать снова.";

    public const string StaleButton =
        "Кнопка устарела. Отправьте /status, чтобы увидеть актуальное состояние.";

    public static string BuildConfirm(string displayName)
        => $"Отвязать аккаунт Todoist: {displayName}?\n"
         + "Бот потеряет доступ к задачам. Понадобится повторная привязка.";
}