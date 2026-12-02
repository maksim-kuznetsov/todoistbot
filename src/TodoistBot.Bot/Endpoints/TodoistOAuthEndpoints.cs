namespace TodoistBot.Bot.Endpoints;

using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using TodoistBot.Application.Todoist.Authorization;

/// <summary>Публичный OAuth callback Todoist.</summary>
public static class TodoistOAuthEndpoints
{
    private const string ContentType = "text/html; charset=utf-8";

    public static IEndpointRouteBuilder MapTodoistOAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/todoist/oauth/callback", HandleAsync);
        return endpoints;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        CompleteAuthorizationService service,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";
        httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";

        var state = httpContext.Request.Query["state"].ToString();
        var code = httpContext.Request.Query["code"].ToString();
        var error = httpContext.Request.Query["error"].ToString();

        try
        {
            var result = await service
                .CompleteAsync(state, code, error, cancellationToken)
                .ConfigureAwait(false);

            if (result.IsSuccess)
            {
                return Page(SuccessPage, StatusCodes.Status200OK);
            }

            if (result.Error.Code == TodoistErrors.AccessDenied.Code)
            {
                return Page(DeniedPage, StatusCodes.Status200OK);
            }

            var logger = loggerFactory.CreateLogger(typeof(TodoistOAuthEndpoints));
            switch (result.Error.Code)
            {
                case TodoistErrors.StateInvalidCode:
                    return Page(InvalidLinkPage, StatusCodes.Status400BadRequest);
                case TodoistErrors.ExchangeFailedCode:
                case TodoistErrors.RelinkRequiredCode:
                case TodoistErrors.UnauthorizedCode:
                    return Page(ExchangeFailedPage, StatusCodes.Status502BadGateway);
                case TodoistErrors.AlreadyLinkedCode:
                    return Page(AlreadyLinkedPage, StatusCodes.Status200OK);
                case TodoistErrors.UnavailableCode:
                case TodoistErrors.RateLimitedCode:
                    return Page(UnavailablePage, StatusCodes.Status503ServiceUnavailable);
                default:
                    logger.LogWarning(
                        "Неизвестный код ошибки OAuth callback Todoist: {ErrorCode}",
                        result.Error.Code);
                    return Page(StorageFailedPage, StatusCodes.Status500InternalServerError);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Клиент отключился/таймаут: не логируем как сбой и не пишем в закрытый ответ.
            return Results.Empty;
        }
        catch (Exception exception)
        {
            loggerFactory
                .CreateLogger(typeof(TodoistOAuthEndpoints))
                .LogError(exception, "Ошибка обработки OAuth callback Todoist");

            return Page(StorageFailedPage, StatusCodes.Status500InternalServerError);
        }
    }

    private static IResult Page(string html, int statusCode)
        => Results.Content(html, ContentType, Encoding.UTF8, statusCode);

    private const string SuccessPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Todoist привязан</title></head><body>"
        + "<h1>Готово</h1>"
        + "<p>Аккаунт Todoist привязан. Вернитесь в Telegram — бот уже отправил подтверждение.</p>"
        + "</body></html>";

    private const string DeniedPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Доступ не предоставлен</title></head><body>"
        + "<h1>Доступ не предоставлен</h1>"
        + "<p>Привязка не выполнена. Вернитесь в Telegram и отправьте /link, чтобы попробовать снова.</p>"
        + "</body></html>";

    private const string InvalidLinkPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Ссылка недействительна</title></head><body>"
        + "<h1>Ссылка недействительна</h1>"
        + "<p>Ссылка устарела или уже использована. Вернитесь в Telegram и отправьте /link, чтобы получить новую.</p>"
        + "</body></html>";

    private const string ExchangeFailedPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Не удалось завершить привязку</title></head><body>"
        + "<h1>Не удалось завершить привязку</h1>"
        + "<p>Вернитесь в Telegram и попробуйте ещё раз через /link.</p>"
        + "</body></html>";

    private const string AlreadyLinkedPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Аккаунт уже привязан</title></head><body>"
        + "<h1>Аккаунт уже привязан</h1>"
        + "<p>Вернитесь в Telegram. Чтобы привязать другой аккаунт, сначала отвяжите текущий через /unlink.</p>"
        + "</body></html>";

    private const string UnavailablePage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Todoist временно недоступен</title></head><body>"
        + "<h1>Todoist временно недоступен</h1>"
        + "<p>Вернитесь в Telegram и попробуйте позже: /link.</p>"
        + "</body></html>";

    private const string StorageFailedPage =
        "<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">"
        + "<title>Не удалось сохранить привязку</title></head><body>"
        + "<h1>Не удалось сохранить привязку</h1>"
        + "<p>Вернитесь в Telegram и попробуйте ещё раз через /link.</p>"
        + "</body></html>";
}