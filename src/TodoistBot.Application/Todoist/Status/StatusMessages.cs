namespace TodoistBot.Application.Todoist.Status;

using System.Globalization;
using TodoistBot.Domain.Entities;

/// <summary>Тексты команды /status.</summary>
public static class StatusMessages
{
    public const string NotLinked =
        "Аккаунт Todoist не привязан.\nОтправьте /link, чтобы привязать его.";

    public const string Invalid =
        "Привязка Todoist недействительна: доступ истёк или был отозван.\n"
        + "Отправьте /link, чтобы привязать аккаунт заново.";

    public static string BuildActive(TodoistBinding binding)
    {
        var linkedAt = binding.LinkedAtUtc
            .ToUniversalTime()
            .ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

        return $"Аккаунт Todoist привязан: {binding.DisplayName}.\n"
             + $"Дата привязки: {linkedAt} (UTC).\n"
             + $"Доступ: {DescribeAccess(binding.GrantedScopes)}.\n"
             + "/unlink — отвязать аккаунт.";
    }

    public static string BuildUnavailable(TodoistBinding binding)
        => $"Аккаунт Todoist привязан: {binding.DisplayName}.\n"
         + "Не удалось проверить актуальность доступа: Todoist временно недоступен.\n"
         + "Показано последнее известное состояние.";

    private static string DescribeAccess(string? scopes)
    {
        if (string.IsNullOrWhiteSpace(scopes))
        {
            return "ограниченный доступ";
        }

        if (scopes.Contains("data:read_write", StringComparison.OrdinalIgnoreCase)
            || scopes.Contains("task:add", StringComparison.OrdinalIgnoreCase))
        {
            return "чтение и запись";
        }

        if (scopes.Contains("data:read", StringComparison.OrdinalIgnoreCase))
        {
            return "только чтение";
        }

        return "ограниченный доступ";
    }
}