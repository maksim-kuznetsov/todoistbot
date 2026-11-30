---

description: "Task list for feature implementation"
---

# Tasks: Каркас многопользовательского Telegram-бота (MVP 1)

**Input**: Design documents from `/specs/001-telegram-bot-scaffold/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md

**Tests**: Включены — конституция проекта (принцип VII, NON-NEGOTIABLE) требует юнит-тесты (`xUnit` + `NSubstitute` + `FluentAssertions`) для команд, переходов FSM, парсинга команд и изоляции данных между `TelegramUserId`.

**Organization**: Задачи сгруппированы по пользовательским историям для независимой реализации и проверки каждой.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Можно выполнять параллельно (разные файлы, нет зависимостей)
- **[Story]**: К какой истории относится задача (US1, US2, US3, US4)
- Все пути — относительно корня репозитория

## Path Conventions

Структура из plan.md: решение `TodoistBot.sln`, исходники в `src/TodoistBot.{Domain,Application,Infrastructure,Bot}`, тесты в `tests/TodoistBot.UnitTests`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Инициализация решения и проектной структуры

- [X] T001 Создать решение `TodoistBot.sln` и пять проектов по plan.md: `src/TodoistBot.Domain`, `src/TodoistBot.Application`, `src/TodoistBot.Infrastructure`, `src/TodoistBot.Bot`, `tests/TodoistBot.UnitTests`; добавить ссылки на проекты: Application → Domain, Infrastructure → Application, Bot → Infrastructure + Application, UnitTests → все три + Application
- [X] T002 [P] Создать `Directory.Build.props` в корне: `TargetFramework` net10.0, `LangVersion` latest, `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `ImplicitUsings` enable
- [X] T003 [P] Добавить NuGet-пакеты: `Telegram.Bot` → TodoistBot.Bot; `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`, `Npgsql.EntityFrameworkCore.PostgreSQL` → TodoistBot.Infrastructure; `Serilog.AspNetCore`, `Serilog.Sinks.Console`, `Serilog.Sinks.File` → TodoistBot.Bot; `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `NSubstitute`, `FluentAssertions` → TodoistBot.UnitTests
- [X] T004 [P] Настроить `.gitignore` для .NET (bin/obj/*.db/*.user) и выполнить `dotnet user-secrets init` в `src/TodoistBot.Bot`
- [X] T005 Проверить сборку: `dotnet build -warnaserror` проходит без предупреждений (принцип VII)

**Checkpoint**: Solution собирается, структура слоёв и зависимости соответствуют plan.md

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Ядро (домен, БД, конфигурация, транспорт, роутинг), без которого не работает ни одна история

**⚠️ CRITICAL**: Ни одна пользовательская история не может начаться до завершения этой фазы

- [X] T006 [P] Создать сущность `User` в `src/TodoistBot.Domain/Entities/User.cs` со всеми полями из `data-model.md` (`User.Id`, `User.TelegramUserId` — unique/required, `User.Username` — nullable, `User.FirstName` — nullable, `User.CreatedAtUtc` — required, `User.State` — required, default `None`)
- [X] T007 [P] Создать enum `DialogState` в `src/TodoistBot.Domain/Enums/DialogState.cs` (`None`, `AwaitingTodoistToken`, `AwaitingTaskText`) per `data-model.md`
- [X] T008 [P] Создать `Result`/`Result<T>` в `src/TodoistBot.Domain/Results/Result.cs` (успех/ошибка + код + сообщение на русском; принцип VI)
- [X] T009 [P] Создать абстракцию `IUserRepository` в `src/TodoistBot.Domain/Abstractions/IUserRepository.cs` — все методы принимают `TelegramUserId` и `CancellationToken` (фильтр по владельцу; принцип II)
- [X] T010 [P] Создать value object `TelegramUserId` в `src/TodoistBot.Domain/ValueObjects/TelegramUserId.cs` (обёртка над `long`)
- [X] T011 [P] Создать прикладные абстракции в `src/TodoistBot.Application/Abstractions/`: `IBotUpdateRouter`, `ITelegramMessageSender`, `ITelegramUserLock` по `contracts/update-router.md`
- [X] T012 Создать `AppDbContext` в `src/TodoistBot.Infrastructure/Persistence/AppDbContext.cs` и `UserConfiguration` в `src/TodoistBot.Infrastructure/Persistence/Configurations/UserConfiguration.cs`: таблица `Users`, PK `User.Id`, уникальный индекс `User.TelegramUserId`, конвертация `User.State` → строка, `User.CreatedAtUtc` в UTC (`data-model.md`)
- [X] T013 [P] Реализовать `UserRepository` в `src/TodoistBot.Infrastructure/Persistence/Repositories/UserRepository.cs` (EF Core, асинхронно, все выборки фильтруются по `User.TelegramUserId`)
- [X] T014 [P] Реализовать `TelegramUserLock` в `src/TodoistBot.Infrastructure/Concurrency/TelegramUserLock.cs` (`ConcurrentDictionary<long, SemaphoreSlim>` с подсчётом ссылок; `AcquireAsync(TelegramUserId, CancellationToken)`)
- [X] T015 Создать `DependencyInjection.AddInfrastructure` в `src/TodoistBot.Infrastructure/DependencyInjection.cs`: выбор провайдера (`UseSqlite`/`UseNpgsql`) по `DatabaseOptions` (R-005) и `Database.Migrate()` при старте в Development
- [X] T016 [P] Создать опции в `src/TodoistBot.Bot/Configuration/`: `TelegramBotOptions` (`Token`) и `DatabaseOptions` (`Provider`, `ConnectionString`) с привязкой через `IOptions` (FR-010, принцип V)
- [X] T017 [P] Создать `src/TodoistBot.Bot/appsettings.json` и `appsettings.Development.json` — только плейсхолдеры/структура, без секретов (FR-010)
- [X] T018 Настроить `src/TodoistBot.Bot/Program.cs`: Minimal API (health-эндпоинт), Generic Host, регистрация опций и `ITelegramBotClient` (singleton), Serilog с консольным/файловым sink и политикой маскировки чувствительных полей (FR-009, R-008)
- [X] T019 Создать `LongPollingService : IHostedService` в `src/TodoistBot.Bot/Polling/LongPollingService.cs`: запуск приёма через `StartReceiving`/`ReceiveAsync`, обработчик обновлений + обработчик ошибок, остановка по `CancellationToken` (R-001)
- [X] T020 [P] Реализовать `TelegramMessageSender : ITelegramMessageSender` в `src/TodoistBot.Bot/Telegram/TelegramMessageSender.cs` (асинхронная отправка, `CancellationToken`)
- [X] T021 Создать `UpdateRouter` и `CommandDispatcher` в `src/TodoistBot.Application/Routing/`: извлечение `TelegramUserId`, взятие per-user lock, вызов регистрации, маршрутизация Message/Callback; порядок строго по `contracts/update-router.md` (FR-001, FR-002, FR-008)
- [X] T022 Создать первую EF Core миграцию `InitialCreate` в `src/TodoistBot.Infrastructure/Persistence/Migrations/` и применить (`dotnet ef database update`) — таблица `Users` с уникальным индексом (FR-012, принцип VII)

**Checkpoint**: Бот поднимается, принимает апдейты, БД готова; истории можно реализовывать параллельно

---

## Phase 3: User Story 1 - Первое знакомство и авторегистрация (Priority: P1) 🎯 MVP

**Goal**: `/start` приветствует по имени, создаёт/обновляет запись пользователя, сообщает о непривязанном аккаунте Todoist

**Independent Test**: Отправить `/start` новым аккаунтом → приходит приветствие с именем, в БД появилась запись, в ответе сказано про непривязанный Todoist; повторный `/start` не создаёт дубликат

### Tests for User Story 1

- [X] T023 [P] [US1] Юнит-тесты `StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/StartCommandHandlerTests.cs` (приветствие по имени, вызов регистрации, сообщение о непривязанном аккаунте; `IUserRepository`/`ITelegramMessageSender` — NSubstitute)
- [X] T024 [P] [US1] Юнит-тесты `UserRegistrationServiceTests` в `tests/TodoistBot.UnitTests/Users/UserRegistrationServiceTests.cs` (создание без дубликатов при повторном обращении, обновление `User.Username`/`User.FirstName`, `User.CreatedAtUtc` не перезаписывается — cite `data-model.md`)
- [X] T025 [P] [US1] Юнит-тесты `DialogStateTransitionTests` в `tests/TodoistBot.UnitTests/Fsm/DialogStateTransitionTests.cs` (начальное `DialogState.None`, обработка/сброс состояния после команды)

### Implementation for User Story 1

- [X] T026 [US1] Реализовать срез `StartCommandHandler` в `src/TodoistBot.Application/Commands/Start/StartCommandHandler.cs`
- [X] T027 [US1] Реализовать построитель приветственного текста (русский, с замещающим обращением при отсутствии `User.FirstName`) в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`
- [X] T028 [US1] Реализовать `UserRegistrationService.GetOrCreateOrUpdateAsync` в `src/TodoistBot.Application/Users/UserRegistrationService.cs` (cite `data-model.md`: `User.TelegramUserId`, `User.Username`, `User.FirstName`, `User.CreatedAtUtc`, `User.State`)
- [X] T029 [US1] Связать маршрутизацию `/start` → `StartCommandHandler` в `CommandDispatcher` (`src/TodoistBot.Application/Routing/CommandDispatcher.cs`) и залогировать команду с `TelegramUserId` (FR-009)

**Checkpoint**: US1 полностью работает и проверяется независимо — это MVP

---

## Phase 4: User Story 2 - Получение справки (Priority: P2)

**Goal**: `/help` выводит список команд и краткую справку на русском

**Independent Test**: Отправить `/help` → ответ содержит `/start` и `/help` с понятными описаниями

### Tests for User Story 2

- [X] T030 [P] [US2] Юнит-тесты `HelpCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/HelpCommandHandlerTests.cs` (наличие обеих команд в ответе, отправка сообщения)

### Implementation for User Story 2

- [X] T031 [US2] Реализовать срез `HelpCommandHandler` в `src/TodoistBot.Application/Commands/Help/HelpCommandHandler.cs` со списком команд и описаний на русском (FR-006)
- [X] T032 [US2] Связать маршрутизацию `/help` → `HelpCommandHandler` в `src/TodoistBot.Application/Routing/CommandDispatcher.cs`

**Checkpoint**: US1 и US2 работают независимо

---

## Phase 5: User Story 4 - Предсказуемая обработка одновременных действий (Priority: P2)

**Goal**: Действия одного `TelegramUserId` обрабатываются последовательно, разных — параллельно и независимо

**Independent Test**: 10 быстрых сообщений от одного пользователя обрабатываются сериализованно с консистентным состоянием; запросы двух разных пользователей не блокируют друг друга

### Tests for User Story 4

- [X] T033 [P] [US4] Юнит-тесты `TelegramUserLockTests` в `tests/TodoistBot.UnitTests/Concurrency/TelegramUserLockTests.cs` (взаимное исключение по одному `TelegramUserId`, параллельность разных, освобождение/очистка по `CancellationToken`)
- [X] T034 [P] [US4] Юнит-тесты `UserIsolationTests` в `tests/TodoistBot.UnitTests/Tenancy/UserIsolationTests.cs` (данные одного `TelegramUserId` недоступны другому — принцип II, SC-004)
- [X] T035 [P] [US4] Юнит-тесты `UpdateRouterTests` в `tests/TodoistBot.UnitTests/Routing/UpdateRouterTests.cs` (маршрутизация Message vs CallbackQuery, проброс `CancellationToken`, взятие блокировки — `contracts/update-router.md`)

### Implementation for User Story 4

- [X] T036 [US4] Довести `TelegramUserLock` до требований: корректная очистка словаря при освобождении, проброс `CancellationToken` в `SemaphoreSlim.WaitAsync` (`src/TodoistBot.Infrastructure/Concurrency/TelegramUserLock.cs`)
- [X] T037 [US4] Гарантировать в `UpdateRouter` оборачивание всей обработки пользователя в `ITelegramUserLock.AcquireAsync` согласно `contracts/update-router.md` (FR-008, SC-003)

**Checkpoint**: Гонки по `TelegramUserId` исключены, межпользовательский параллелизм сохранён

---

## Phase 6: User Story 3 - Понятный ответ на неподдерживаемый ввод (Priority: P3)

**Goal**: Неизвестный текст, неизвестная команда, вложение без текста и callback-запросы получают понятный ответ на русском без ошибок

**Independent Test**: Отправить произвольный текст, `/foo` и фото → каждый раз приходит вежливый ответ с подсказкой доступных команд

### Tests for User Story 3

- [X] T038 [P] [US3] Юнит-тесты `UnknownMessageHandlerTests` в `tests/TodoistBot.UnitTests/Commands/UnknownMessageHandlerTests.cs` (неизвестный текст, неизвестная команда, сообщение без текста, callback — все дают понятный ответ, без исключений — FR-007, SC-005)

### Implementation for User Story 3

- [X] T039 [US3] Реализовать срез `UnknownMessageHandler` в `src/TodoistBot.Application/Commands/Unknown/UnknownMessageHandler.cs` (отдельные тексты для неизвестного текста, неизвестной команды и вложения; подсказка `/start`, `/help`)
- [X] T040 [US3] Реализовать обработку callback-запросов без сценария (вежливая подсказка) в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`
- [X] T041 [US3] Связать дефолтную маршрутизацию (неизвестный текст/команда/вложение/callback) в `src/TodoistBot.Application/Routing/CommandDispatcher.cs` и `UpdateRouter`

**Checkpoint**: Любой неподдерживаемый ввод обрабатывается понятно; все истории функциональны

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Документация и сквозная проверка

- [X] T042 [P] Написать `README.md` на русском: назначение, структура слоёв, запуск (Long Polling), настройка секретов, миграции
- [X] T043 [P] Ревью маскировки Serilog: убедиться, что токены/строка подключения/персональные данные не попадают в логи, `TelegramUserId` логируется как структурное свойство (FR-009, SC-006)
- [X] T044 Пройти `quickstart.md` end-to-end (сценарии 1–7) и зафиксировать отклонения
- [X] T045 Финальная проверка: `dotnet build -warnaserror` и `dotnet test` — всё зелёное (принцип VII)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — можно начинать сразу
- **Foundational (Phase 2)**: зависит от Setup — БЛОКИРУЕТ все истории
- **User Stories (Phase 3+)**: зависят от Foundational
  - US1 (P1) → MVP
  - US2 (P2), US4 (P2) → после Foundational, независимо
  - US3 (P3) → после Foundational/совместимо с US1–US2
- **Polish (Phase 7)**: после завершения выбранных историй

### User Story Dependencies

- **US1 (P1)**: после Foundational — зависимостей нет
- **US2 (P2)**: после Foundational — независима (может использовать `TelegramMessageSender` из Foundational)
- **US4 (P2)**: после Foundational — независима (проверяет инфраструктуру блокировок/изоляции)
- **US3 (P3)**: после Foundational — независима; пересекается с US1/US2 только в `CommandDispatcher` (дефолтная ветка)

### Within Each User Story

- Тесты пишутся и ПАДАЮТ до реализации (TDD, принцип VII)
- Обработчик до маршрутизации
- Срез до связывания в диспетчере

### Parallel Opportunities

- Все задачи Setup с [P] — параллельно
- Все задачи Foundational с [P] — параллельно (внутри фазы)
- Тесты историй с [P] — параллельно
- Тесты разных историй (US1, US2, US3, US4) могут писаться параллельно после Foundational

---

## Parallel Example: User Story 1

```bash
# Тесты US1 пишутся параллельно:
Task: "T023 [US1] StartCommandHandlerTests в tests/TodoistBot.UnitTests/Commands/StartCommandHandlerTests.cs"
Task: "T024 [US1] UserRegistrationServiceTests в tests/TodoistBot.UnitTests/Users/UserRegistrationServiceTests.cs"
Task: "T025 [US1] DialogStateTransitionTests в tests/TodoistBot.UnitTests/Fsm/DialogStateTransitionTests.cs"
```

```bash
# Foundational доменные типы параллельно:
Task: "T006 [P] User entity в src/TodoistBot.Domain/Entities/User.cs"
Task: "T007 [P] DialogState enum в src/TodoistBot.Domain/Enums/DialogState.cs"
Task: "T008 [P] Result/Result<T> в src/TodoistBot.Domain/Results/Result.cs"
Task: "T010 [P] TelegramUserId в src/TodoistBot.Domain/ValueObjects/TelegramUserId.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1: Setup
2. Phase 2: Foundational (критично — блокирует истории)
3. Phase 3: US1 (`/start` + авторегистрация)
4. STOP → проверить US1 независимо (quickstart шаги 1–2)
5. Демонстрация MVP

### Incremental Delivery

1. Setup + Foundational → каркас готов
2. US1 → тест → демо (MVP)
3. US2 (`/help`) → тест → демо
4. US4 (защита от гонок) → тест → демо
5. US3 (неизвестный ввод) → тест → демо
6. Polish → README, ревью логов, quickstart

### Parallel Team Strategy

1. Команда совместно: Setup + Foundational
2. После Foundational:
   - Разработчик A: US1
   - Разработчик B: US2
   - Разработчик C: US4
   - Разработчик D: US3
3. Истории завершаются и интегрируются независимо (US3 пересекается только в дефолтной ветке `CommandDispatcher`)

---

## Notes

- [P] — разные файлы, без зависимостей
- [Story] — трассировка задачи к истории
- Тесты обязательны (конституция, принцип VII): сначала красные, затем реализация
- `TelegramUserId` и `CancellationToken` — в каждом I/O-вызове (принципы II, III)
- Коммит после каждой задачи или логической группы
- Останавливаться на checkpoint'ах для независимой проверки историй
