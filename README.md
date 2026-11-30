# TodoistBot

Многопользовательский Telegram-бот для управления задачами Todoist.
Текущий инкремент — **MVP 1**: базовый каркас бота **без** интеграции с Todoist.

## Возможности MVP 1

- Приём обновлений Telegram в режиме Long Polling (удобно для локальной разработки).
- Автоматическая регистрация и обновление профиля пользователя при первом обращении.
- Команды `/start` (приветствие по имени, регистрация, сообщение о непривязанном аккаунте)
  и `/help` (список команд и краткая справка).
- Понятный ответ на неизвестный текст, неизвестные команды и вложения.
- Защита от гонок: действия одного пользователя обрабатываются последовательно,
  разных — параллельно.
- Структурированное логирование (Serilog) с маскировкой чувствительных данных.
- Хранение данных на EF Core: SQLite по умолчанию, переключение на PostgreSQL строкой подключения.

## Архитектура

Решение следует Clean Architecture (по конституции проекта):

| Проект | Назначение |
|--------|-----------|
| `src/TodoistBot.Domain` | Сущности, enum-состояния FSM, `Result<T>`, абстракции. Без внешних зависимостей. |
| `src/TodoistBot.Application` | Вертикальные срезы: команды, регистрация пользователя, роутинг, абстракции транспорта. |
| `src/TodoistBot.Infrastructure` | EF Core, репозитории, per-user блокировка, выбор провайдера БД. |
| `src/TodoistBot.Bot` | Точка входа (Minimal API), Long Polling, отправка сообщений, конфигурация, Serilog. |
| `tests/TodoistBot.UnitTests` | Юнит-тесты (xUnit + NSubstitute + FluentAssertions). |

Направление зависимостей — строго внутрь: `Bot`/`Infrastructure` → `Application` → `Domain`.

## Требования

- .NET SDK 10.
- Токен бота от [@BotFather](https://t.me/BotFather).

## Запуск

1. Восстановление и сборка:

   ```powershell
   dotnet build -warnaserror
   ```

2. Настройка секретов (User Secrets проекта `TodoistBot.Bot`):

   ```powershell
   dotnet user-secrets --project src/TodoistBot.Bot set "TelegramBot:Token" "<токен>"
   dotnet user-secrets --project src/TodoistBot.Bot set "Database:Provider" "Sqlite"
   dotnet user-secrets --project src/TodoistBot.Bot set "Database:ConnectionString" "Data Source=todobot.db"
   ```

   Альтернатива — переменные окружения: `TelegramBot__Token`, `Database__Provider`, `Database__ConnectionString`.

3. Применение миграций (в Development выполняется автоматически при старте):

   ```powershell
   dotnet ef database update --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot
   ```

4. Запуск:

   ```powershell
   dotnet run --project src/TodoistBot.Bot
   ```

   Health-эндпоинт: `GET /health`.

## Тесты

```powershell
dotnet test
```

## Переключение на PostgreSQL

```powershell
dotnet user-secrets --project src/TodoistBot.Bot set "Database:Provider" "Postgres"
dotnet user-secrets --project src/TodoistBot.Bot set "Database:ConnectionString" "Host=localhost;Database=todobot;Username=postgres;Password=postgres"
```

Код прикладного слоя при этом не меняется.

## Безопасность

- Токены и строки подключения не хранятся в коде и `appsettings.json` — только через User Secrets / переменные окружения.
- Serilog маскирует свойства с чувствительными именами (`Token`, `ConnectionString`, `Password` и др.).
- Логи содержат команду и `TelegramUserId`, но не содержимое личных сообщений и не секреты.

## Документация

Спецификация, план и задачи — в `specs/001-telegram-bot-scaffold/`.
