# Phase 0 — Research: Каркас многопользовательского Telegram-бота (MVP 1)

Вход: [plan.md](./plan.md), [spec.md](./spec.md), `.specify/memory/constitution.md`.
Все неизвестные из Technical Context разрешены ниже. Открытых `NEEDS CLARIFICATION` нет.

---

## R-001. Библиотека Telegram и способ получения обновлений (Long Polling)

- **Decision**: Использовать `Telegram.Bot` (актуальная стабильная v22+). Регистрировать `ITelegramBotClient` как singleton с токеном из `IOptions<TelegramBotOptions>`. Приём обновлений реализовать собственным `IHostedService` (`LongPollingService`), который вызывает встроенные расширения `StartReceiving(...)`/`ReceiveAsync(...)` библиотеки с двумя делегатами: обработчик обновлений и обработчик ошибок, передавая `CancellationToken` остановки хоста.
- **Rationale**: Встроенный polling не требует публичного HTTPS-эндпоинта и идеален для локальной разработки (FR-011). `IHostedService` вписывается в жизненный цикл Generic Host и корректно завершается по `CancellationToken` (принцип III). Делегаты обработки — естественная точка передачи `TelegramUserId` и `CancellationToken` в Application.
- **Alternatives considered**: Пакет `Telegram.Bot.Extensions.Polling` — устарел, функциональность вошла в ядро библиотеки. Webhook (Minimal API endpoint) — отклонён для MVP как требующий публичного адреса и TLS; оставлен на будущие инкременты (конституция допускает оба режима).

## R-002. Слой маршрутизации апдейтов и вертикальные срезы

- **Decision**: В `TodoistBot.Application` ввести `IBotUpdateRouter` (или `UpdateRouter`) с методом `HandleMessageAsync(TelegramUserId, text, ct)` и `HandleCallbackAsync(TelegramUserId, callbackData, ct)`. Диспетчер команд (`CommandDispatcher`) определяет тип команды и вызывает соответствующий срез-обработчик (`StartCommandHandler`, `HelpCommandHandler`, `UnknownMessageHandler`). Каждый обработчик — отдельный класс в своём каталоге (`Commands/<Name>/`).
- **Rationale**: Соответствует принципу I (вертикальные срезы): сценарий, его зависимости и тексты сообщений лежат рядом. Роутер изолирует Telegram-специфику (типы `Update`, `Message`, `CallbackQuery`) в слое `Bot`, а Application оперирует примитивами (`TelegramUserId`, строка/`CommandContext`), что упрощает юнит-тесты.
- **Alternatives considered**: Единый switch-обработчик в слое Bot — отклонён (размазывает сценарии по техническому слою, ухудшает тестируемость). MediatR — избыточен для MVP-1 (необоснованное усложнение запрещено конституцией).

## R-003. Персистентный FSM: хранение состояния диалога

- **Decision**: Столбец `State` в сущности `User`, тип — строковое представление enum `DialogState` (`None`, `AwaitingTodoistToken`, `AwaitingTaskText`, ...). Маппинг — конвертер EF Core (`HasConversion<string>()`). Переходы выполняются в Application через явные методы/сервис; недопустимый шаг → `Result` с сообщением пользователю на русском.
- **Rationale**: Принцип IV — состояние персистентно (переживает перезапуск, работает при нескольких репликах). Хранение в БД согласуется с MVP-1 (отдельный distributed cache избыточен).
- **Alternatives considered**: `IDistributedCache` (Redis) — отклонён для MVP как лишняя инфраструктура. Состояние в памяти — прямо запрещено конституцией.

## R-004. Сериализация обработки по TelegramUserId (защита от гонок)

- **Decision**: Абстракция `ITelegramUserLock` в Application; реализация `TelegramUserLock` в Infrastructure на `ConcurrentDictionary<long, SemaphoreSlim>` с подсчётом ссылок и удалением неиспользуемых входов. Обработчик апдейта берёт `await AcquireAsync(telegramUserId, ct)` вокруг всей обработки одного пользователя.
- **Rationale**: Принцип III — обработка одного пользователя сериализуется, разные пользователи не блокируют друг друга. `SemaphoreSlim` асинхронен и совместим с `CancellationToken`. Ограниченный подсчёт ссылок предотвращает утечку словаря.
- **Alternatives considered**: `lock`/`System.Threading.Lock` — блокирует поток (запрещено для I/O). Оптимистичная блокировка на уровне БД (rowversion) — допустима конституцией, но не решает порядок обработки диалоговых апдейтов целиком; оставлена как дополнительный слой в будущем. Библиотеки keyed-lock — избыточны.

## R-005. Выбор провайдера БД (SQLite ↔ PostgreSQL) без изменения бизнес-логики

- **Decision**: В `DatabaseOptions` хранить `Provider` (`Sqlite` | `Postgres`) и `ConnectionString`. `AddInfrastructure` выбирает `UseSqlite` или `UseNpgsql` по значению `Provider`. Миграции — EF Core Code First, отдельные/совместимые (для MVP — миграция под SQLite, при переключении — `Database.Migrate()` и при необходимости пересоздание миграций под Npgsql).
- **Rationale**: FR-012 — переключение сменой строки подключения/конфигурации без правки Application. Провайдеры EF Core взаимозаменяемы на уровне `DbContext`.
- **Alternatives considered**: Только PostgreSQL — отклонено (spec требует локальный старт на SQLite). Dapper/ручной SQL — отклонён (конституция фиксирует EF Core Code First и обязательные миграции).

## R-006. Авторегистрация/обновление пользователя

- **Decision**: Сервис `UserRegistrationService` в Application: `GetOrCreateOrUpdateAsync(TelegramUserId, username, firstName, ct)`. Читает запись с фильтром по `TelegramUserId`; при отсутствии — создаёт с `CreatedAtUtc = DateTimeOffset.UtcNow` и `State = None`; при наличии — обновляет `Username`/`FirstName`. Уникальный индекс по `TelegramUserId` гарантирует отсутствие дубликатов (SC-002).
- **Rationale**: FR-003/FR-004, SC-002. Обновление профиля отражает изменения имени (сценарий 3 US1).
- **Alternatives considered**: Создание только при `/start` — отклонено (spec: авторегистрация при первом обращении любого вида). Insert-on-conflict — деталь реализации; логика остаётся в Application.

## R-007. Конфигурация и секреты

- **Decision**: `TelegramBotOptions { string Token }` и `DatabaseOptions { string Provider; string ConnectionString }` — привязка через `builder.Configuration.GetSection(...)`. Локально токен — в User Secrets (`dotnet user-secrets`) или переменной окружения `TelegramBot__Token`; строка подключения — `Database__ConnectionString`. Хардкод в `appsettings.json` отсутствует (в dev-файле — только плейсхолдеры/пусто).
- **Rationale**: FR-010, принцип V. Options Pattern + env vars = единый механизм для всех сред.
- **Alternatives considered**: Прямое чтение `Environment.GetEnvironmentVariable` — отклонено (не тестируемо, не соответствует Options Pattern).

## R-008. Структурированное логирование и маскировка

- **Decision**: Serilog с консольным (и файловым) sink'ом, конфигурация в `Program.cs`. Логировать: тип апдейта, имя команды, `TelegramUserId` (как структурное свойство), результат обработки. Маскировка: политика `Destructure` + явный запрет логирования полей токена; добавлять `LogContext` со свойствами без чувствительных данных.
- **Rationale**: FR-009, принцип V. `TelegramUserId` — не секрет, но токены/ПД не логируем.
- **Alternatives considered**: `Microsoft.Extensions.Logging` по умолчанию — отклонён (конституция требует Serilog со структурированными логами).

## R-009. Result-паттерн для ожидаемых ошибок

- **Decision**: В Domain — `Result` и `Result<T>` (успех/ошибка + код/сообщение на русском). Обработчики команд и сервисы возвращают `Result`. Неизвестная команда/текст — не исключение, а обычный результат (`UnknownCommand`) → ответ пользователю. Исключения — только для инфраструктурных сбоев (например, недоступность БД), которые логируются и превращаются в вежливое сообщение в Bot-слое.
- **Rationale**: Принцип VI, FR-007.
- **Alternatives considered**: Исключения для потока управления — запрещены конституцией.

## R-010. Тестирование (юнит, MVP-1)

- **Decision**: `xUnit` + `NSubstitute` + `FluentAssertions`. Покрыть: `/start` (создание и обновление, приветствие по имени), `/help` (наличие команд), неизвестный ввод (понятный ответ), роутинг (message vs callback), переходы FSM (некорректный шаг → Result-ошибка), изоляцию данных по `TelegramUserId`. Тесты Application используют подставные `IUserRepository`/`ITelegramMessageSender` (NSubstitute).
- **Rationale**: Принцип VII. Интеграционные тесты (Testcontainers/WireMock) относятся к инкременту с Todoist (в MVP-1 внешнего API нет).
- **Alternatives considered**: Moq — отклонён в пользу NSubstitute (зафиксирован конституцией).

---

## Итог Phase 0

- Открытых `NEEDS CLARIFICATION` — **нет**.
- Все технологические выборы соответствуют конституции проекта (v1.1.0).
- Переход к Phase 1: модель данных, контракты (bot-commands, update-router), quickstart.
