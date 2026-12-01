namespace TodoistBot.Application.Configuration;

/// <summary>Настройки управления задачами Todoist (MVP 3).</summary>
public sealed class TaskManagementOptions
{
    public const string SectionName = "Tasks";

    /// <summary>Количество задач на одну страницу списка.</summary>
    public int PageSize { get; set; } = 20;

    /// <summary>Количество неразрывных пробелов отступа на уровень вложенности задачи.</summary>
    public int TreeIndentSize { get; set; } = 2;

    /// <summary>Максимальная видимая глубина отступа (задача и её действие сохраняются).</summary>
    public int MaxIndentDepth { get; set; } = 5;

    /// <summary>Время жизни снимка списка в памяти, минуты.</summary>
    public int ViewLifetimeMinutes { get; set; } = 15;

    /// <summary>Максимальная длина названия задачи, видимых символов.</summary>
    public int MaxContentLength { get; set; } = 500;

    /// <summary>Максимальная длина названия задачи при отображении в списке.</summary>
    public int MaxTitleLength { get; set; } = 120;

    /// <summary>Общий таймаут операции с задачами, секунды.</summary>
    public int OverallTimeoutSeconds { get; set; } = 15;
}
