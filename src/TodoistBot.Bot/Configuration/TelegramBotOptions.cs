namespace TodoistBot.Bot.Configuration;

/// <summary>
/// Настройки телеграм-бота. Токен поставляется через User Secrets или переменные окружения
/// (<c>TelegramBot__Token</c>), в коде и appsettings.json не хранится (FR-010, принцип V).
/// </summary>
public sealed class TelegramBotOptions
{
    public const string SectionName = "TelegramBot";

    /// <summary>Токен бота, полученный у @BotFather.</summary>
    public string Token { get; set; } = string.Empty;
}
