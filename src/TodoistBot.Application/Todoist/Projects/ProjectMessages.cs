namespace TodoistBot.Application.Todoist.Projects;

/// <summary>Тексты сценария выбора проекта на русском языке. Без секретов. FR-026.</summary>
public static class ProjectMessages
{
    public const string InboxName = "Входящие";
    public const string Title = "Выбор проекта Todoist.";
    public const string SelectedMark = "✓";
    public const string PrevButton = "‹ Назад";
    public const string NextButton = "Вперёд ›";
    public const string ResetButton = "Сбросить выбор → Входящие";
    public const string InboxButton = "Входящие";
    public const string CloseButton = "Закрыть";

    /// <summary>Максимум кнопок в строке Telegram.</summary>
    public const int MaxButtonsPerRow = 10;

    /// <summary>Размер страницы списка проектов (contracts/project-selection.md).</summary>
    public const int PageSize = 8;

    /// <summary>Лимит длины сообщения Telegram.</summary>
    public const int MaxMessageLength = 4096;

    /// <summary>Усечение длинных названий для отображения; выбор по id.</summary>
    public const int MaxNameLength = 64;

    public const string NotLinked =
        "Аккаунт Todoist не привязан. Отправьте /link, чтобы привязать его.";

    public const string RelinkRequired =
        "Доступ к Todoist потерян. Привяжите аккаунт заново через /link.";

    public const string UnknownCallback = "Кнопка не поддерживается.";

    public static string CurrentLine(string projectName, bool unavailable)
        => unavailable
            ? "Текущий выбор недоступен. Выберите другой проект или сбросьте выбор во «Входящие»."
            : $"Текущий: «{Escape(projectName)}»";

    public static string PageLine(int page, int totalPages, int totalProjects)
        => $"Страница {page}/{totalPages}. Всего проектов: {totalProjects}.";

    public static string SelectedConfirmation(string projectName)
        => $"Выбран проект «{Escape(projectName)}». Новые задачи будут добавляться в него.";

    public const string ResetConfirmation =
        "Выбор сброшен. Новые задачи будут добавляться во «Входящие».";

    public static string TruncateName(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length <= MaxNameLength)
        {
            return trimmed;
        }

        // Оставляем место под «…», чтобы уложиться в MaxNameLength, и не разрываем суррогатную пару.
        var cut = MaxNameLength - 1;
        if (cut > 0 && char.IsHighSurrogate(trimmed[cut - 1]))
        {
            cut--;
        }

        return string.Concat(trimmed.AsSpan(0, cut), "…");
    }

    /// <summary>Экранирование не требуется (plain text); убираем переводы строк для безопасности отображения.</summary>
    public static string Escape(string text)
        => (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
}
