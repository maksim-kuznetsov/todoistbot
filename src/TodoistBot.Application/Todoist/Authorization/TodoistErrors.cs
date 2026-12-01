namespace TodoistBot.Application.Todoist.Authorization;

using TodoistBot.Domain.Results;

/// <summary>Коды и понятные пользователю сообщения об ошибках интеграции с Todoist.</summary>
public static class TodoistErrors
{
    public const string UnauthorizedCode = "todoist.unauthorized";

    public static readonly Error AccessDenied = new(
        "todoist.access_denied",
        "Доступ не предоставлен. Привязка не выполнена. Отправьте /link, чтобы попробовать снова.");

    public static readonly Error StateInvalid = new(
        "todoist.state_invalid",
        "Ссылка устарела или уже использована. Отправьте /link, чтобы получить новую.");

    public static readonly Error ExchangeFailed = new(
        "todoist.exchange_failed",
        "Не удалось завершить привязку. Попробуйте ещё раз через /link.");

    public static readonly Error RelinkRequired = new(
        "todoist.relink_required",
        "Доступ к Todoist истёк. Привяжите аккаунт заново через /link.");

    public static readonly Error Unavailable = new(
        "todoist.unavailable",
        "Todoist временно недоступен. Попробуйте позже: /link.");

    public static readonly Error RateLimited = new(
        "todoist.rate_limited",
        "Слишком много запросов к Todoist. Попробуйте через несколько минут.");

    public static readonly Error StatusUnavailable = new(
        "todoist.status_unavailable",
        "Не удалось проверить актуальность привязки. Показано последнее известное состояние.");

    public static readonly Error RevokeFailed = new(
        "todoist.revoke_failed",
        "Аккаунт отвязан, данные бота удалены. Не удалось отозвать доступ в Todoist автоматически. "
        + "Удалите доступ приложения вручную: https://app.todoist.com/app/settings/integrations");

    public static readonly Error NotLinked = new(
        "todoist.not_linked",
        "Аккаунт Todoist не привязан. Отправьте /link, чтобы привязать его.");

    public static readonly Error AlreadyLinked = new(
        "todoist.already_linked",
        "Аккаунт Todoist уже привязан. Чтобы привязать другой аккаунт, сначала отвяжите текущий: /unlink.");

    public static readonly Error StartFailed = new(
        "todoist.start_failed",
        "Не удалось начать привязку. Попробуйте ещё раз через /link.");

    public static readonly Error StorageFailed = new(
        "todoist.storage_failed",
        "Не удалось сохранить привязку. Попробуйте /link.");

    public static readonly Error Unauthorized = new(
        UnauthorizedCode,
        RelinkRequired.Message);
}