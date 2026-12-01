namespace TodoistBot.Application.Commands.Start;

using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;

/// <summary>Тексты команды /start (на русском языке).</summary>
public static class StartMessages
{
    public static string ResolveDisplayName(string? firstName)
        => string.IsNullOrWhiteSpace(firstName) ? "друг" : firstName.Trim();

    public static string BuildWelcome(string displayName, TodoistBinding? binding)
    {
        if (binding is null)
        {
            return $"Привет, {displayName}! Я бот для управления задачами Todoist.\n"
                 + "Аккаунт Todoist не привязан. Отправьте /link, чтобы привязать его.\n"
                 + "/help — список команд.";
        }

        if (binding.Status == TodoistBindingStatus.Active)
        {
            return $"Привет, {displayName}! Аккаунт Todoist привязан: {binding.DisplayName}.\n"
                 + "/add <текст> — создать задачу в выбранном проекте (по умолчанию «Входящие»); сообщение с командой удаляется, а открытый список /tasks обновляется. /tasks — активные задачи текущего проекта (или «Входящих»): порядок «со сроком выше; внутри — новые выше», вложенные задачи — с отступом, срок показан компактно, завершить или вернуть задачу можно чекбоксом ⬜/☑️ в её строке, P1–P2 выделены жирным; список листается кнопками «‹ Назад»/«Показать ещё», обновляется кнопкой «🔄 Обновить», а добавить задачу можно кнопкой «➕ Добавить» (текст — следующим сообщением, /cancel — отмена).\n"
                 + "/project — выбрать проект Todoist для новых задач и фильтрации списка /tasks.\n"
                 + "/status — состояние привязки, /unlink — отвязать.";
        }

        return $"Привет, {displayName}! Привязка Todoist недействительна.\n"
             + "Отправьте /link, чтобы привязать аккаунт заново.";
    }
}