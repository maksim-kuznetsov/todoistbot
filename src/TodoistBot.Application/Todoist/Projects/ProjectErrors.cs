namespace TodoistBot.Application.Todoist.Projects;

using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>
/// Ожидаемые ошибки выбора проекта Todoist. Понятные сообщения на русском, без секретов/техдеталей.
/// Принцип VI. См. contracts/project-selection.md, data-model.md.
/// </summary>
public static class ProjectErrors
{
    /// <summary>Выбранный/выбираемый проект недоступен; задача не создаётся; нет silent Inbox; FR-018.</summary>
    public static readonly Error ProjectUnavailable = new(
        "projects.project_unavailable",
        "Выбранный проект недоступен. Выберите другой проект через /project или сбросьте выбор во «Входящие».");

    /// <summary>Список проектов не загрузился; выбор не теряется; FR-020.</summary>
    public static readonly Error ProjectListUnavailable = new(
        "projects.list_unavailable",
        "Не удалось загрузить проекты. Попробуйте позже через /project.");

    /// <summary>Не удалось сохранить выбор; состояние не повреждается.</summary>
    public static readonly Error ProjectSaveFailed = new(
        "projects.save_failed",
        "Не удалось сохранить выбор. Попробуйте ещё раз.");

    /// <summary>Некорректные/устаревшие данные кнопки; без изменения состояния.</summary>
    public static readonly Error ProjectCallbackInvalid = new(
        "projects.callback_invalid",
        "Кнопка устарела. Откройте /project заново.");

    /// <summary>
    /// Единое понятное пользователю сообщение для ожидаемой ошибки сценария выбора проекта.
    /// Используется обработчиками /project и callback-выбора, чтобы тексты не расходились.
    /// </summary>
    public static string ToUserMessage(Error error)
    {
        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return ProjectMessages.NotLinked;
        }

        if (error.Code == TodoistErrors.RelinkRequired.Code || error.Code == TodoistErrors.UnauthorizedCode)
        {
            return ProjectMessages.RelinkRequired;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == TaskErrors.InsufficientScope.Code)
        {
            return TaskErrors.InsufficientScope.Message;
        }

        if (error.Code == ProjectUnavailable.Code)
        {
            return ProjectUnavailable.Message;
        }

        if (error.Code == ProjectSaveFailed.Code)
        {
            return ProjectSaveFailed.Message;
        }

        if (error.Code == ProjectCallbackInvalid.Code)
        {
            return ProjectCallbackInvalid.Message;
        }

        return ProjectListUnavailable.Message;
    }
}
