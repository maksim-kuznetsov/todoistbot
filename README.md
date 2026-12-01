# TodoistBot

Многопользовательский Telegram-бот для управления задачами Todoist.

Текущий инкремент — **MVP 3**: базовое управление задачами Todoist. Пользователь создаёт задачи в Inbox, просматривает активные задачи и завершает их inline-кнопкой, не выходя из Telegram. Привязка аккаунта по-прежнему выполняется через **OAuth2**, а токены хранятся только в зашифрованном виде.

## Возможности MVP 3

- Создание задачи в Inbox командой `/add <текст>` с подтверждением названием и ссылкой.
- Список активных задач `/tasks`: название, срок, отметка выполнения (чекбокс); высокий приоритет выделяется жирным, срок показан компактно (меньшим шрифтом, не сливается с названием); вложенные задачи (подзадачи) показываются деревом с отступом по уровню; по 20 задач на страницу.
- Чекбокс ⬜ в строке завершает задачу, ☑️ возвращает её в активные; навигация по страницам «‹ Назад»/«Показать ещё» и кнопка «🔄 Обновить» (перезагрузка списка в том же сообщении); повторные нажатия идемпотентны.
- Источник истины — Todoist: задачи не дублируются в БД; для кнопок используется краткоживущий снимок в памяти.
- Понятные русские ответы для отсутствия привязки, 401/403, rate-limit, таймаутов и недоступности Todoist.
- Изоляция по `TelegramUserId` и аккаунту Todoist; содержимое задач и токены не попадают в логи.

## Возможности MVP 2 (привязка)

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
| `/add <текст>` | Создать задачу в Inbox |
| `/tasks` | Показать активные задачи: чекбокс завершения/возврата, навигация по страницам и кнопка «Обновить» |
| `/link` | Привязать аккаунт Todoist |
| `/status` | Состояние привязки и проверка доступа |
| `/unlink` | Отвязать аккаунт (с подтверждением) |
| `/cancel` | Отменить текущее действие |

Сценарии и тексты MVP 3 — в `specs/003-todoist-task-management/contracts/bot-commands.md`, привязка — в `specs/002-todoist-account-link/contracts/bot-commands.md`.

## Задачи (MVP 3)

- Задача создаётся только в Inbox; проект, метки, описание, срок и приоритет не задаются.
- `/tasks` показывает активные задачи, загруженные из Todoist на момент запроса; порция — 20 задач; вложенные задачи (подзадачи) выводятся деревом с отступом по уровню вложенности.
- Снимок списка хранится в памяти 15 минут и нужен только для навигации по страницам, кнопки «🔄 Обновить» и чекбоксов завершения/возврата. В БД задачи не сохраняются.
- Кнопка «🔄 Обновить» заново загружает активные задачи текущего проекта и обновляет то же сообщение (без новых сообщений в чате).
- Завершение задачи идемпотентно: повторное/устаревшее нажатие не закрывает задачу второй раз.
- После перезапуска бота старые кнопки списка считаются устаревшими — отправьте `/tasks` заново.
- Вне области MVP 3: проекты и их создание, метки, комментарии, напоминания, повторяющиеся задачи, редактирование/удаление, естественно-языковые даты и вебхуки.

## Архитектура

Решение следует Clean Architecture и Vertical Slice Architecture (конституция проекта):

| Проект | Назначение |
|--------|-----------|
| `src/TodoistBot.Domain` | Сущности (`User`, `TodoistBinding`, `TodoistAuthorizationRequest`), enum-состояния FSM, `Result<T>`, абстракции. Без внешних зависимостей. |
| `src/TodoistBot.Application` | Вертикальные срезы: команды, OAuth-привязка, статус, отвязка, задачи (`/add`, `/tasks`, завершение), token manager, роутинг, абстракции. |
| `src/TodoistBot.Infrastructure` | EF Core, репозитории, Data Protection, HTTP-клиенты Todoist, per-user блокировка, in-memory снимок списка задач. |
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

   Настройки задач (`Tasks`) необязательны и имеют значения по умолчанию:

   ```json
   {
     "Tasks": {
       "PageSize": 20,
       "ViewLifetimeMinutes": 15,
       "MaxContentLength": 500,
       "MaxTitleLength": 120,
       "OverallTimeoutSeconds": 15,
       "TreeIndentSize": 2,
       "MaxIndentDepth": 5
     }
   }
   ```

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
## Фича 004 - выбор проекта Todoist

- /project - выбрать проект Todoist для новых задач; список актуальный, свой, постраничный, «Входящие»; текущий выбор; сброс во «Входящие»; без привязки - /link.
- /add <текст> создаёт задачу в выбранном проекте; без выбора - во «Входящих» (как раньше); подтверждение называет проект; если выбранный проект недоступен - задача не создаётся и не переносится во «Входящие».
- Выбор сохраняется в профиле пользователя (User.SelectedProjectId, per-user, nullable, не секрет); 
ull = «Входящие»; при успешной отвязке очищается.
- Просмотр задач /tasks, завершение и прочее не ограничиваются выбранным проектом.
- Пользовательские сообщения на русском; без секретов.

## Фича 009 - навигация, приглушённый срок и обновление списка

- `/tasks`: добавлена кнопка «‹ Назад» рядом с «Показать ещё» — список листается в обе стороны; на первой странице «назад» нет, на последней нет «Показать ещё»; переход обновляет то же сообщение.
- Срок задачи (дата/«Без срока») показывается второстепенным стилем (курсив) и не сливается с названием; название остаётся главным акцентом (P1–P2 жирным).
- Кнопка «🔄 Обновить» заново загружает активные задачи текущего проекта из Todoist и обновляет то же сообщение — чат не засоряется копиями списка.
- Навигация идемпотентна (абсолютный номер страницы); устаревшие/краевые нажатия безопасны; ошибки обновления не теряют текущий список. Прежние спецификации не редактируются; новых таблиц/миграций/пакетов нет.

## Фича 010 - UX-полировка списка и очистка чата после /add

- `/tasks`: срок задачи выводится компактно (уменьшенным второстепенным стилем), а не тем же кеглем, что и название; название остаётся главным акцентом (P1–P2 — жирным).
- `/tasks`: кнопки управления — «‹ Назад», «Показать ещё» и «🔄 Обновить» — стоят в одном ряду (на одном уровне); на крайних страницах лишние скрыты, «🔄 Обновить» доступна всегда.
- `/add <текст>`: сообщение с командой удаляется (best-effort), а открытый список задач обновляется в том же сообщении; если список устарел и не обновляется на месте — он удаляется, и показывается свежий. Отдельное подтверждение «Задача создана» публикуется только если открытого списка не было (иначе задачу видно в списке). Чат не засоряется командами, подтверждениями и копиями списка.
- `/tasks`: если снимок списка устарел (истёк или потерян после перезапуска бота), нажатие любой кнопки списка — «🔄 Обновить», «‹ Назад»/«Показать ещё», чекбокс ⬜/☑️ — автоматически перестраивает список в том же сообщении (задачи текущего проекта загружаются заново), без «Список устарел» и без команды `/tasks`. Для чекбокса сначала выполняется завершение/возврат задачи, затем список обновляется.
- Поведение навигации/обновления (фича 009), чекбоксов, дерева и порядка (фичи 006–008), фильтрации по проекту (фича 005) сохраняется. Новых таблиц/миграций/пакетов нет.
