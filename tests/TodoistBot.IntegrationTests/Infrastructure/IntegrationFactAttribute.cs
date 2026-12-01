namespace TodoistBot.IntegrationTests.Infrastructure;

/// <summary>Факт, который выполняется только при явно включённых интеграционных тестах (нужен Docker).</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_INTEGRATION_TESTS") != "1")
        {
            Skip = "Интеграционные тесты требуют Docker. Задайте RUN_INTEGRATION_TESTS=1.";
        }
    }
}