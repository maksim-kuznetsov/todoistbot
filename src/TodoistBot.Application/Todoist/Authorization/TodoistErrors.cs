namespace TodoistBot.Application.Todoist.Authorization;

using TodoistBot.Domain.Results;

/// <summary>Коды и понятные пользователю сообщения об ошибках интеграции с Todoist.</summary>
public static class TodoistErrors
{
    // Коды вынесены в константы: потребители (эндпоинты, обработчики) сравнивают по ним,
    // а не по строковым литералам, чтобы расхождения были видны на компиляции.
    public const string AccessDeniedCode = "todoist.access_denied";
    public const string StateInvalidCode = "todoist.state_invalid";
    public const string ExchangeFailedCode = "todoist.exchange_failed";
    public const string RelinkRequiredCode = "todoist.relink_required";
    public const string UnavailableCode = "todoist.unavailable";
    public const string RateLimitedCode = "todoist.rate_limited";
    public const string StatusUnavailableCode = "todoist.status_unavailable";
    public const string RevokeFailedCode = "todoist.revoke_failed";
    public const string NotLinkedCode = "todoist.not_linked";
    public const string AlreadyLinkedCode = "todoist.already_linked";
    public const string StartFailedCode = "todoist.start_failed";
    public const string StorageFailedCode = "todoist.storage_failed";
    public const string UnauthorizedCode = "todoist.unauthorized";

    private const string RelinkRequiredMessage =
        "Доступ к Todoist истёк. Привяжите аккаунт заново через /link.";

    public static readonly Error AccessDenied = new(
        AccessDeniedCode,
        "Доступ не предоставлен. Привязка не выполнена. Отправьте /link, чтобы попробовать снова.");

    public static readonly Error StateInvalid = new(
        StateInvalidCode,
        "Ссылка устарела или уже использована. Отправьте /link, чтобы получить новую.");

    public static readonly Error ExchangeFailed = new(
        ExchangeFailedCode,
        "Не удалось завершить привязку. Попробуйте ещё раз через /link.");

    public static readonly Error RelinkRequired = new(
        RelinkRequiredCode,
        RelinkRequiredMessage);

    public static readonly Error Unavailable = new(
        UnavailableCode,
        "Todoist временно недоступен. Попробуйте позже: /link.");

    public static readonly Error RateLimited = new(
        RateLimitedCode,
        "Слишком много запросов к Todoist. Попробуйте через несколько минут.");

    public static readonly Error StatusUnavailable = new(
        StatusUnavailableCode,
        "Не удалось проверить актуальность привязки. Показано последнее известное состояние.");

    public static readonly Error RevokeFailed = new(
        RevokeFailedCode,
        "Аккаунт отвязан, данные бота удалены. Не удалось отозвать доступ в Todoist автоматически. "
        + "Удалите доступ приложения вручную: https://app.todoist.com/app/settings/integrations");

    public static readonly Error NotLinked = new(
        NotLinkedCode,
        "Аккаунт Todoist не привязан. Отправьте /link, чтобы привязать его.");

    public static readonly Error AlreadyLinked = new(
        AlreadyLinkedCode,
        "Аккаунт Todoist уже привязан. Чтобы привязать другой аккаунт, сначала отвяжите текущий: /unlink.");

    public static readonly Error StartFailed = new(
        StartFailedCode,
        "Не удалось начать привязку. Попробуйте ещё раз через /link.");

    public static readonly Error StorageFailed = new(
        StorageFailedCode,
        "Не удалось сохранить привязку. Попробуйте /link.");

    // Не использует RelinkRequired.Message, чтобы не зависеть от порядка инициализации статических полей.
    public static readonly Error Unauthorized = new(
        UnauthorizedCode,
        RelinkRequiredMessage);
}