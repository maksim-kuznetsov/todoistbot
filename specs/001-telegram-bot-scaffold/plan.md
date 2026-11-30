# Implementation Plan: Каркас многопользовательского Telegram-бота (MVP 1)

**Branch**: `001-telegram-bot-scaffold` | **Date**: 2026-11-30 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/001-telegram-bot-scaffold/spec.md`

## Summary

Первый инкремент многопользовательского Telegram-бота для Todoist: рабочий каркас без интеграции с Todoist. Технический подход: решение Clean Architecture с вертикальными срезами (`Domain`, `Application`, `Infrastructure`, `Bot`) и отдельным проектом юнит-тестов; точка входа — Minimal API на .NET 10; приём обновлений через `Telegram.Bot` в режиме Long Polling (hosted service); EF Core Code First с SQLite по умолчанию и переключением на PostgreSQL через строку подключения; персистентный FSM-столбец `State` в сущности `User`; маршрутизация апдейтов (сообщения и callback) с передачей `TelegramUserId` и `CancellationToken`; сериализация обработки по `TelegramUserId` через keyed-lock; структурированное логирование Serilog с маскировкой чувствительных данных; конфигурация через Options Pattern + User Secrets/переменные окружения.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`)

**Primary Dependencies**: `Telegram.Bot` (актуальная стабильная, v22+), Entity Framework Core 10 (`Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`, `Npgsql.EntityFrameworkCore.PostgreSQL`), `Serilog.AspNetCore` (+ `Serilog.Sinks.Console`/`File`), `Microsoft.Extensions.Options`, `Microsoft.Extensions.Http.Resilience` (резерв на будущее, для MVP не обязателен)

**Storage**: EF Core Code First. Локально — SQLite (файл); в проде — PostgreSQL через строку подключения. Провайдер выбирается по конфигурации `Database:Provider` / наличию строки подключения.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`; для MVP — юнит-тесты. Интеграционные (Testcontainers + WireMock.Net) — в последующих инкрементах.

**Target Platform**: Кроссплатформенный серверный процесс (.NET 10), запуск локально и в Docker.

**Project Type**: Web-service / long-running сервис (Minimal API + фоновый Long Polling consumer).

**Performance Goals**: Ответ на команду `/start` < 3 c (SC-001); отсутствие mежпользовательской блокировки — при 10+ пользователях накладные расходы на ожидание < 50% (SC-004).

**Constraints**: Асинхронность всех I/O (`async/await`, без `.Result`/`.Wait()`); каждый I/O-метод принимает `CancellationToken`; `<Nullable>enable</Nullable>` и `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` во всех проектах; секреты — только через конфигурацию.

**Scale/Scope**: Многопользовательский (неограниченное число пользователей Telegram), MVP-1: 2 команды (`/start`, `/help`), авторегистрация, роутинг, per-user locking, логирование.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь, сценарии как вертикальные срезы | Проекты `TodoistBot.{Domain,Application,Infrastructure,Bot}`; обработчики команд сгруппированы в срезы в `Application`; Domain без внешних зависимостей | PASS |
| II. Мультитенантность и изоляция | Каждый запрос Application несёт `TelegramUserId`; выборки фильтруются по владельцу | Командный контекст (`CommandContext`) содержит `TelegramUserId`; репозиторий `UserRepository` фильтрует по `TelegramUserId` | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken` сквозь вызовы, сериализация по `TelegramUserId` | `LongPollingService` передаёт `CancellationToken`; `ITelegramUserLock` (keyed `SemaphoreSlim`) сериализует обработку по пользователю | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше, явные переходы | Столбец `User.State` (enum `DialogState`), явные переходы, покрыты тестами | PASS |
| V. Безопасность секретов | Нет хардкода, Options Pattern, User Secrets/env, маскировка логов | `TelegramBotOptions`, `DatabaseOptions` читаются через `IOptions`; Serilog с политикой маскировки; токенов Todoist в MVP нет | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | `Result`/`Result<T>` в Domain; обработчики возвращают Result, ошибки → понятное сообщение на русском | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, xUnit/NSubstitute/FluentAssertions на команды и FSM | `Directory.Build.props` включает флаги; `TodoistBot.UnitTests` покрывает команды, FSM и изоляцию | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. Complexity Tracking не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Сгенерированные артефакты ([research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)) подтверждают соответствие: слои и зависимости — принцип I; `TelegramUserId` в контрактах роутера — принцип II; `CancellationToken` и `ITelegramUserLock` — принцип III; персистентный `DialogState` — принцип IV; токены только через Options/User Secrets — принцип V; `Result` для ожидаемых исходов — принцип VI; юнит-тесты и ворота сборки — принцип VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/001-telegram-bot-scaffold/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/           # Phase 1 output
│   ├── bot-commands.md
│   └── update-router.md
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit.tasks — НЕ создаётся здесь)
```

### Source Code (repository root)

```text
TodoistBot.sln
Directory.Build.props            # Nullable=enable, TreatWarningsAsErrors=true, LangVersion
src/
├── TodoistBot.Domain/           # Сущности, enum-состояния, Result<T>, абстракции (без внешних зависимостей)
│   ├── Entities/User.cs
│   ├── Enums/DialogState.cs
│   ├── Results/Result.cs
│   └── Abstractions/IUserRepository.cs
├── TodoistBot.Application/      # Вертикальные срезы: команды, FSM, use-case'ы
│   ├── Abstractions/            # ITelegramUserLock, ITelegramMessageSender, IBotUpdateRouter
│   ├── Commands/Start/          # StartCommandHandler (срез)
│   ├── Commands/Help/           # HelpCommandHandler (срез)
│   ├── Commands/Unknown/        # UnknownMessageHandler (срез)
│   ├── Users/                   # UserRegistrationService, UserProfileUpdater
│   └── Routing/                 # UpdateRouter, CommandDispatcher, CommandContext
├── TodoistBot.Infrastructure/   # EF Core, репозитории, keyed-lock, выбор провайдера БД
│   ├── Configuration/DatabaseOptions.cs
│   ├── Persistence/AppDbContext.cs
│   ├── Persistence/Configurations/UserConfiguration.cs
│   ├── Persistence/Repositories/UserRepository.cs
│   ├── Persistence/Migrations/  # Первая миграция (InitialCreate)
│   ├── Concurrency/TelegramUserLock.cs
│   └── DependencyInjection.cs   # AddInfrastructure(...)
└── TodoistBot.Bot/              # Minimal API, точка входа, Long Polling
    ├── Program.cs
    ├── Configuration/TelegramBotOptions.cs
    ├── Polling/LongPollingService.cs   # BackgroundService (Long Polling)
    ├── Messaging/TelegramMessageSender.cs
    ├── Logging/SensitiveDataDestructuringPolicy.cs
    ├── appsettings.json
    └── appsettings.Development.json
tests/
└── TodoistBot.UnitTests/
    ├── Commands/StartCommandHandlerTests.cs
    ├── Commands/HelpCommandHandlerTests.cs
    ├── Commands/UnknownMessageHandlerTests.cs
    ├── Routing/UpdateRouterTests.cs
    ├── Fsm/DialogStateTransitionTests.cs
    └── Tenancy/UserIsolationTests.cs
```

**Structure Decision**: Выбрана слоистая структура Clean Architecture (соответствует принципу I конституции). Логика сгруппирована по срезам внутри `TodoistBot.Application` (`Commands/<Command>/`), а `Infrastructure` и `Bot` содержат только технические адаптеры. Проекты `src/`/`tests/` — стандартная раскладка .NET-решения.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
