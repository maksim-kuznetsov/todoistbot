# TodoistBot

Многопользовательский Telegram-бот для управления задачами Todoist.

Текущий инкремент — **MVP 2**: безопасная привязка аккаунта Todoist через **OAuth2**. Бот не запрашивает персональный API-токен в чате: пользователь проходит авторизацию на официальной странице Todoist, а бот хранит выданные токены только в зашифрованном виде.

## Возможности MVP 2

- Привязка аккаунта Todoist через OAuth2 authorization code flow.
- Одноразовая ссылка авторизации (TTL 10 минут), привязанная к `TelegramUserId`.
- Публичный callback `GET /todoist/oauth/callback` с проверкой state и русскими HTML-страницами.
- Шифрование access/refresh токенов через ASP.NET Core Data Protection.
- Автоматическое продление доступа с учётом ротации refresh token.
- Команды `/link`, `/status`, `/unlink`, `/cancel`, а также обновлённые `/start` и `/help`.
- Отвязка с подтверждением inline-кнопками и отзывом доступа на стороне Todoist.
- Изоляция данных по `TelegramUserId`, сериализация действий пользователя, защита от повторного использования state.
- Структурированное логирование Serilog с маскировкой токенов, кодов и секретов.
- Хранение данных на EF Core: SQLite по умолчанию, PostgreSQL через строку подключения.

## Команды бота

| Команда | Назначение |
|---------|-----------|
| `/start` | Приветствие и состояние привязки |
| `/help` | Список команд |
| `/link` | Привязать аккаунт Todoist |
| `/status` | Состояние привязки и проверка доступа |
| `/unlink` | Отвязать аккаунт (с подтверждением) |
| `/cancel` | Отменить текущее действие |

Подробные тексты и сценарии — в `specs/002-todoist-account-link/contracts/bot-commands.md`.

## Архитектура

Решение следует Clean Architecture и Vertical Slice Architecture (конституция проекта):

| Проект | Назначение |
|--------|-----------|
| `src/TodoistBot.Domain` | Сущности (`User`, `TodoistBinding`, `TodoistAuthorizationRequest`), enum-состояния FSM, `Result<T>`, абстракции. Без внешних зависимостей. |
| `src/TodoistBot.Application` | Вертикальные срезы: команды, OAuth-привязка, статус, отвязка, token manager, роутинг, абстракции. |
| `src/TodoistBot.Infrastructure` | EF Core, репозитории, Data Protection, HTTP-клиенты Todoist, per-user блокировка. |
| `src/TodoistBot.Bot` | Minimal API, OAuth callback, Long Polling, Telegram-транспорт, конфигурация, Serilog. |
| `tests/TodoistBot.UnitTests` | Юнит-тесты (xUnit + NSubstitute + FluentAssertions). |
| `tests/TodoistBot.IntegrationTests` | Интеграционные тесты (Testcontainers PostgreSQL + WireMock.Net). |

Направление зависимостей — строго внутрь: `Bot`/`Infrastructure` → `Application` → `Domain`.

## Требования

- .NET SDK 10.
- Токен бота от [@BotFather](https://t.me/BotFather).
- Аккаунт Todoist и приложение, зарегистрированное в [App Management Console](https://app.todoist.com/app/settings/integrations/app-management):
  - Client ID и Client Secret;
  - OAuth redirect URL (для разработки — `http://localhost:5264/todoist/oauth/callback`);
  - scopes: `data:read_write`.
- Docker — только для интеграционных тестов.

## Настройка

1. Восстановление и сборка:

   ```powershell
   dotnet build -warnaserror
   ```

2. Секреты (User Secrets проекта `TodoistBot.Bot`):

   ```powershell
   dotnet user-secrets --project src/TodoistBot.Bot set "TelegramBot:Token" "<токен>"
   dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:ClientId" "<client_id>"
   dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:ClientSecret" "<client_secret>"
   dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:RedirectUri" "http://localhost:5264/todoist/oauth/callback"
   dotnet user-secrets --project src/TodoistBot.Bot set "DataProtection:KeysPath" "C:\Projects\todobot\data-protection-keys"
   ```

   Альтернатива — переменные окружения: `TelegramBot__Token`, `Todoist__ClientId`,
   `Todoist__ClientSecret`, `Todoist__RedirectUri`, `DataProtection__KeysPath`.

3. Применение миграций (в Development выполняется автоматически при старте):

   ```powershell
   dotnet ef database update --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot
   ```

4. Запуск:

   ```powershell
   dotnet run --project src/TodoistBot.Bot --launch-profile http
   ```

   Health: `GET http://localhost:5264/health`.
   OAuth callback: `http://localhost:5264/todoist/oauth/callback`.

> Redirect URI должен **точно** совпадать с зарегистрированным в Todoist.
> Если Todoist отклоняет `http://localhost`, используйте HTTPS-туннель (ngrok/Cloudflare Tunnel).

## Тесты

```powershell
dotnet test
```

- Юнит-тесты выполняются всегда.
- Интеграционные тесты по умолчанию пропускаются. Для запуска нужен Docker:

  ```powershell
  $env:RUN_INTEGRATION_TESTS = "1"
  dotnet test tests/TodoistBot.IntegrationTests
  ```

## Docker Compose (бот + PostgreSQL)

В репозитории есть `docker-compose.yml`: контейнер бота и PostgreSQL 16 с постоянными volume для БД и ключей Data Protection.

1. Создайте `.env` из примера и заполните значения:

   ```powershell
   Copy-Item .env.example .env
   ```

   Обязательные переменные: `POSTGRES_PASSWORD`, `TELEGRAM_BOT_TOKEN`, `TODOIST_CLIENT_ID`,
   `TODOIST_CLIENT_SECRET`, `TODOIST_REDIRECT_URI`.

2. В [App Management Console](https://app.todoist.com/app/settings/integrations/app-management)
   укажите redirect URI, совпадающий с `TODOIST_REDIRECT_URI`. Для локального запуска:
   `http://localhost:8080/todoist/oauth/callback`.

3. Запуск:

   ```powershell
   docker compose up -d --build
   docker compose logs -f bot
   ```

   Health: `http://localhost:8080/health`.
   Callback: `http://localhost:8080/todoist/oauth/callback`.

4. Остановка:

   ```powershell
   docker compose down
   ```

   Данные сохраняются в volume `todobot-db`, ключи шифрования — в `todobot-keys`.
   Удалить их можно только осознанно: `docker compose down -v`.

Миграции применяются при старте контейнера (`Database__ApplyMigrationsOnStartup=true`).
Для production нужен HTTPS-адрес callback (reverse proxy), а `TODOIST_REDIRECT_URI`
должен быть изменён на `https://<домен>/todoist/oauth/callback`.

### Только образ бота

```powershell
docker build -t todobot .
```

## Переключение на PostgreSQL

```powershell
dotnet user-secrets --project src/TodoistBot.Bot set "Database:Provider" "Postgres"
dotnet user-secrets --project src/TodoistBot.Bot set "Database:ConnectionString" "Host=localhost;Database=todobot;Username=postgres;Password=postgres"
```

Код прикладного слоя не меняется.

## Безопасность

- Токены и строки подключения не хранятся в коде и `appsettings.json` — только через User Secrets / переменные окружения.
- OAuth client secret и токены не попадают в логи; Serilog маскирует чувствительные поля.
- Access/refresh токены хранятся только в зашифрованном виде (Data Protection).
- Сообщение с токеном в чат не запрашивается; state хранится в БД только как SHA-256.
- При отвязке доступ отзывается на стороне Todoist (best-effort); локальные данные удаляются всегда.
- Ротация refresh token требует одного активного экземпляра бота (Long Polling уже предполагает одного потребителя).

## Документация

- Спецификация — `specs/002-todoist-account-link/spec.md`
- План — `specs/002-todoist-account-link/plan.md`
- Исследования — `specs/002-todoist-account-link/research.md`
- Модель данных — `specs/002-todoist-account-link/data-model.md`
- Контракты — `specs/002-todoist-account-link/contracts/`
- Быстрая проверка — `specs/002-todoist-account-link/quickstart.md`
- Задачи — `specs/002-todoist-account-link/tasks.md`

MVP 1 (каркас без Todoist) — `specs/001-telegram-bot-scaffold/`.