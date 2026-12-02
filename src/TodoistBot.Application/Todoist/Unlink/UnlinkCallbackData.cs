namespace TodoistBot.Application.Todoist.Unlink;

/// <summary>
/// Разбор и сборка callback-данных отвязки. Префикс <c>td:unlink:</c>; формат
/// <c>td:unlink:(ok|no):&lt;token&gt;</c>. Telegram callback ≤64 байт; без секретов.
/// </summary>
public static class UnlinkCallbackData
{
    public const string Prefix = "td:unlink:";

    private const string ConfirmAction = "ok";
    private const string CancelAction = "no";

    /// <summary>Callback относится к отвязке.</summary>
    public static bool IsUnlink(string? data)
        => !string.IsNullOrEmpty(data) && data.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Подтверждение отвязки: <c>td:unlink:ok:&lt;token&gt;</c>.</summary>
    public static string BuildConfirm(string token) => $"{Prefix}{ConfirmAction}:{token}";

    /// <summary>Отмена отвязки: <c>td:unlink:no:&lt;token&gt;</c>.</summary>
    public static string BuildCancel(string token) => $"{Prefix}{CancelAction}:{token}";

    /// <summary>Разобрать callback: <paramref name="isConfirm"/> = подтверждение/отмена, <paramref name="token"/> — одноразовый токен.</summary>
    public static bool TryParse(string? data, out bool isConfirm, out string token)
    {
        isConfirm = false;
        token = string.Empty;

        if (!IsUnlink(data))
        {
            return false;
        }

        var parts = data!.Split(':', 4);
        if (parts.Length != 4
            || parts[0] != "td"
            || parts[1] != "unlink"
            || (parts[2] != ConfirmAction && parts[2] != CancelAction)
            || string.IsNullOrWhiteSpace(parts[3]))
        {
            return false;
        }

        isConfirm = parts[2] == ConfirmAction;
        token = parts[3];
        return true;
    }
}
