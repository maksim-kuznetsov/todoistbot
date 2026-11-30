namespace TodoistBot.Infrastructure.Configuration;

/// <summary>
/// Настройки доступа к данным. Провайдер выбирается значением <see cref="Provider"/>
/// (<c>Sqlite</c> или <c>Postgres</c>) без изменения прикладной логики (FR-012).
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Провайдер БД: <c>Sqlite</c> (по умолчанию) или <c>Postgres</c>.</summary>
    public string Provider { get; set; } = "Sqlite";

    /// <summary>Строка подключения.</summary>
    public string ConnectionString { get; set; } = "Data Source=todobot.db";
}
