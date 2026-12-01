namespace TodoistBot.Infrastructure.Configuration;

/// <summary>Настройки персистентности ключей ASP.NET Core Data Protection.</summary>
public sealed class DataProtectionOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Каталог ключей. Относительный путь разрешается от content root приложения.</summary>
    public string KeysPath { get; set; } = "data-protection-keys";
}