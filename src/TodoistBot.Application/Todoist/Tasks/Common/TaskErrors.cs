namespace TodoistBot.Application.Todoist.Tasks.Common;

using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;

/// <summary>Коды и русские сообщения ожидаемых ошибок управления задачами.</summary>
public static class TaskErrors
{
    public const string ContentTooLongCode = "tasks.content_too_long";
    public const string OperationTimeoutCode = "tasks.operation_timeout";

    public static readonly Error EmptyContent = new(
        "tasks.empty_content",
        "Добавьте текст задачи: /add Купить молоко.");

    public static readonly Error ListUnavailable = new(
        "tasks.list_unavailable",
        "Не удалось загрузить задачи. Проверьте подключение и попробуйте /tasks ещё раз.");

    public static readonly Error CreationUncertain = new(
        "tasks.creation_uncertain",
        "Не удалось подтвердить создание задачи. Откройте /tasks: возможно, задача уже создана. "
        + "Повторно отправлять /add не нужно.");

    public static readonly Error CreationRejected = new(
        "tasks.rejected",
        "Todoist не принял задачу. Проверьте текст и попробуйте ещё раз.");

    public static readonly Error CompletionUncertain = new(
        "tasks.completion_uncertain",
        "Не удалось подтвердить выполнение. Откройте /tasks и проверьте задачу.");

    public static readonly Error CompletionFailed = new(
        "tasks.completion_failed",
        "Не удалось выполнить задачу. Попробуйте ещё раз или откройте /tasks.");

    public static readonly Error ReopenUncertain = new(
        "tasks.reopen_uncertain",
        "Не удалось подтвердить возврат задачи. Откройте /tasks и проверьте.");

    public static readonly Error ReopenFailed = new(
        "tasks.reopen_failed",
        "Не удалось вернуть задачу. Попробуйте ещё раз или откройте /tasks.");

    public static readonly Error TaskNotFound = new(
        "tasks.not_found",
        "Задача уже выполнена или удалена. Откройте /tasks, чтобы обновить список.");

    public static readonly Error InsufficientScope = new(
        "todoist.insufficient_scope",
        "Боту не хватает прав для работы с задачами. Привяжите аккаунт заново через /link "
        + "и разрешите доступ к задачам.");

    public static readonly Error ViewExpired = new(
        "tasks.view_expired",
        "Список устарел. Отправьте /tasks, чтобы обновить.");

    public static readonly Error NotInView = new(
        "tasks.not_in_view",
        "Задача не найдена в этом списке. Откройте /tasks и попробуйте снова.");

    public static readonly Error OperationTimeout = new(
        OperationTimeoutCode,
        "Не удалось выполнить действие вовремя. Попробуйте ещё раз позже.");

    public static Error ContentTooLong(int actual, int maximum)
        => new(
            ContentTooLongCode,
            $"Слишком длинное название: {actual} из {maximum} символов. "
            + "Сократите текст и отправьте /add заново.");

    public static Error FromRefresh(Error error)
        => error.Code == TodoistErrors.UnauthorizedCode || error.Code == TodoistErrors.RelinkRequired.Code
            ? TodoistErrors.RelinkRequired
            : error;

    /// <summary>
    /// Единое понятное сообщение для ошибки создания задачи (используется и <c>/add</c>, и
    /// «добавить из списка»), чтобы тексты не расходились.
    /// </summary>
    public static string ToCreateUserMessage(Error error)
    {
        if (error.Code == ContentTooLongCode)
        {
            return error.Message;
        }

        if (error.Code == CreationRejected.Code)
        {
            return CreationRejected.Message;
        }

        if (error.Code == CreationUncertain.Code || error.Code == OperationTimeoutCode)
        {
            return CreationUncertain.Message;
        }

        if (error.Code == InsufficientScope.Code)
        {
            return InsufficientScope.Message;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return TodoistErrors.NotLinked.Message;
        }

        if (error.Code == TodoistErrors.UnauthorizedCode || error.Code == TodoistErrors.RelinkRequired.Code)
        {
            return TodoistErrors.RelinkRequired.Message;
        }

        if (error.Code == ProjectErrors.ProjectUnavailable.Code)
        {
            return ProjectErrors.ProjectUnavailable.Message;
        }

        if (error.Code == ProjectErrors.ProjectListUnavailable.Code)
        {
            return ProjectErrors.ProjectListUnavailable.Message;
        }

        if (error.Code == ProjectErrors.ProjectSaveFailed.Code)
        {
            return ProjectErrors.ProjectSaveFailed.Message;
        }

        return error.Message;
    }

    /// <summary>
    /// Единое пользовательское RU-сообщение для ошибок сценариев списка задач (фичи 009):
    /// отображает ожидаемые ошибки доступа/доступности Todoist на понятный текст.
    /// </summary>
    public static string ToUserMessage(Error error)
    {
        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return TodoistErrors.NotLinked.Message;
        }

        if (error.Code == TodoistErrors.UnauthorizedCode
            || error.Code == TodoistErrors.RelinkRequired.Code)
        {
            return TodoistErrors.RelinkRequired.Message;
        }

        if (error.Code == InsufficientScope.Code)
        {
            return InsufficientScope.Message;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == ProjectErrors.ProjectUnavailable.Code)
        {
            return ProjectErrors.ProjectUnavailable.Message;
        }

        if (error.Code == ListUnavailable.Code
            || error.Code == OperationTimeoutCode)
        {
            return ListUnavailable.Message;
        }

        return error.Message;
    }
}
