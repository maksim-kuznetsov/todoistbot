namespace TodoistBot.Application.Routing;

/// <summary>Тексты перехвата ожидающих состояний диалога.</summary>
public static class DialogStateGuardMessages
{
    public const string AuthorizationReminder =
        "Завершите привязку по ссылке из сообщения выше.\n"
        + "/cancel — отменить привязку.";

    public const string AuthorizationCancelledByCommand =
        "Привязка отменена: получена другая команда.";

    public const string AuthorizationCancelled =
        "Привязка отменена. Ссылка больше не действует.\n"
        + "/link — начать заново.";

    public const string UnlinkReminder =
        "Нажмите «Да, отвязать» или «Отмена» в сообщении выше.\n"
        + "/cancel — отменить.";

    public const string UnlinkCancelled =
        "Отвязка отменена. Привязка не изменена.";

    public const string NothingToCancel =
        "Нечего отменять. /help — список команд.";

    public const string UnexpectedStateReset =
        "Состояние диалога было неожиданным и сброшено.\n"
        + "/help — список команд.";
}