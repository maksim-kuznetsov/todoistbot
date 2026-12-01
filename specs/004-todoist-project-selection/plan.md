# Implementation Plan: Выбор проекта Todoist

**Branch**: `004-todoist-project-selection` | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/004-todoist-project-selection/spec.md`

**Note**: This template is filled in by the `/speckit.plan` command; its definition describes the execution workflow.

## Summary

Сейчас `/add` создаёт задачу во «Входящих» Todoist без `project_id`. Фича добавляет вертикальный срез `/project`: пользователь выбирает один свой проект Todoist (список актуальный из `GET /api/v1/projects`, постранично, inline-кнопки, «Входящие» и сброс), выбор сохраняется per-user в профиле (`User.SelectedProjectId`, nullable, по стабильному идентификатору; отсутствие = «Входящие»). `/add` передаёт выбранный `project_id` в `POST /api/v1/tasks`; без выбора — как раньше (Inbox); если выбранный проект недоступен/удалён/нет доступа — задача НЕ создаётся и НЕ молча переносится во «Входящие». Технический подход: Clean Architecture + Vertical Slice, `ITodoistApiClient`, `TodoistTaskAccess`, `Result<T>`, per-user lock, EF Core миграция, переиспользование существующей `GetProjectsAsync`, `Telegram` inline keyboard, persisted-FSM без изменений. Детали и обоснования — [research.md](research.md); модель данных — [data-model.md](data-model.md); контракты — [contracts/](contracts/); проверка — [quickstart.md](quickstart.md).

## Technical Context

**Language/Version**: C# / .NET 10 (`net10.0`); Minimal API; Docker. Без новых внешних зависимостей.

**Primary Dependencies**: существующие — `Telegram.Bot`; Todoist REST API v1 через типизированный `HttpClient` (`IHttpClientFactory`) + `Microsoft.Extensions.Http.Resilience` (Polly retry GET, timeout, 429; **retry POST отключён**); EF Core Code First (`TodoistBot.Migrations.Postgres`; SQLite локально); `IDistributedCache`; ASP.NET Core Data Protection (`IDataProtectionProvider`); `Serilog`; `Result`/`Result<T>`. Переиспользуются `ITodoistApiClient`, `TodoistTaskAccess`, `TodoistTokenManager`, `ITelegramMessageSender`, `ITelegramUserLock`, `IUserRepository`, `CommandDispatcher`, `CallbackDispatcher`, `DialogStateGuard`. Изменения контрактов см. research.md.

**Storage**: существующее хранилище per-user; таблица пользователя (`User`, ключ — `TelegramUserId`) получает `SelectedProjectId` (`string?`, nullable; не секрет; `null` = «Входящие»). Проекты Todoist НЕ сохраняются локально. Добавляется EF Core миграция в `TodoistBot.Migrations.Postgres`. Привязка Todoist остаётся в `TodoistBinding` (секреты зашифрованы Data Protection; фича их не трогает). FSM `DialogState` без изменений.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`; unit-тесты (парсинг/валидация `/project`, формирование `project_id`, `TodoistProject` маппинг, callback-данные, изоляция по `TelegramUserId`, обработка `ProjectUnavailable`, отсутствие silent-fallback во «Входящие», сброс, `/help`/`/start`, отсутствие секретов); интеграционные `Testcontainers` (PostgreSQL) + `WireMock.Net` (Todoist `GET /projects`, `POST /tasks` с `project_id`, 403/404/429/5xx, миграция, сохранение `SelectedProjectId`); принцип VII конституции.

**Target Platform**: Telegram-бот (Minimal API, webhook/long polling), Docker; Windows/Linux.

**Project Type**: web-service (Telegram-бот + Todoist).

**Performance Goals**: по спецификации — ≥95% успешных созданий подтверждаются ≤5 с; выбор/список проектов ≤5 с; понятная ошибка ≤15 с; ошибка выбора/создания не порождает дубликатов. Существующие таймауты Todoist: overall 15 с, attempt 5 с, total request 10 с; rate-limit уважается; события одного пользователя сериализованы; разные пользователи — параллельно.

**Constraints**: строгая мультитенантность — каждый запрос к Application содержит `TelegramUserId`, выбор и Todoist-операции только в его рамках, общий доступ к Todoist запрещён; async/await + `CancellationToken`; защита от гонок per-user; персистентный FSM; `Nullable=enable`, `TreatWarningsAsErrors=true`; Russian UI/messages; `Result` для ожидаемых ошибок; не утекают токены/секреты/содержимое задач/проекты в логи/сообщения; Telegram callback data ≤64 байт; проектизация по существующей `TodoistProject`; POST не ретраится автоматически; `project_id` валидируется перед созданием; учёт Todoist rate-limits.

**Scale/Scope**: множество независимых пользователей; одна фича-срез `/project` + изменение `/add`; один текущий выбор на пользователя; большое число проектов → постраничный вывод; проекты не создаются/не переименовываются/не архивируются этой фичей. Никаких `NEEDS CLARIFICATION` — все неизвестные разрешены в Phase 0 (см. research.md).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Конституция проекта v1.2.0 (`.specify/memory/constitution.md`), принципы I–VII и Governance.

- **I. Чистая архитектура и вертикальные срезы (NON-NEGOTIABLE).** PASS. Новый сценарий `/project` — вертикальный срез `TodoistBot.Application/Todoist/Projects/...` (обработчик команды + callback + messages + контракты вместе). Зависимости строго внутрь: Bot/Presentation и Infrastructure зависят от Application/Domain; Domain не зависит ни от чего; вызовы Todoist только через `ITodoistApiClient` из Application; Domain `User` расширяется скаляром `SelectedProjectId` без зависимостей. `TodoistProject` уже абстракция Application.
- **II. Строгая мультитенантность и изоляция (NON-NEGOTIABLE).** PASS. Каждый запрос к Application содержит `TelegramUserId`; `SelectedProjectId` читается/пишется только для `User` с этим `TelegramUserId`; `IUserRepository` фильтрует по `TelegramUserId`; Todoist вызывается с токеном конкретного пользователя (`TodoistTaskAccess`); чужие проекты недоступны; callback-выбор перепроверяется по актуальному списку проектов пользователя; нельзя выбрать/использовать чужой `project_id`. Проверка изоляции — в тестах принципа VII.
- **III. Асинхронность, параллелизм, защита от гонок (NON-NEGOTIABLE).** PASS. Вся сеть/БД async + `CancellationToken`. Смена выбора и `/add`, повторные нажатия одного пользователя сериализованы существующим per-user lock (`ITelegramUserLock`, под ним `UpdateRouter`); разные пользователи параллельно; последнее успешное изменение выбора побеждает; `/add` читает актуальный `SelectedProjectId` под lock; `/project` повторные клики идемпотентны. POST не ретраится автоматически.
- **IV. Управляемое состояние диалогов (FSM) (NON-NEGOTIABLE).** PASS. `DialogState` персистентно в БД/`IDistributedCache`; фича не вводит in-memory состояния и не добавляет новых шагов FSM (выбор проекта через inline-callback без отдельного состояния); `/project` не ломает `AwaitingTodoistAuthorization`/`AwaitingUnlinkConfirmation`; `/cancel` не влияет на сохранённый выбор; некорректные callback-данные обрабатываются через `Result`, без исключений потока, с понятным сообщением на русском.
- **V. Безопасность секретов и жизненный цикл авторизации Todoist (NON-NEGOTIABLE).** PASS. `SelectedProjectId`/название проекта — не секрет; `project_id` в callback допустим, но перепроверяется; токены остаются в `TodoistBinding`, зашифрованы Data Protection; не меняются OAuth2, refresh, инвалидация 401/403, отзыв при отвязке; `/project` и `/add` без привязки не обращаются к Todoist и предлагают `/link`; `project_id` не попадает вместе с секретами; Serilog-маскировка не ослабляется; нет секретов/персональных данных/содержимого задач/проектов в логах/сообщениях об ошибке; учёт rate-limits/таймаутов. **Выбор очищается при успешной отвязке** (`SelectedProjectId = null`), чтобы не тащить id проекта другого аккаунта Todoist; см. research.md. (Это расширение поведения отвязки в рамках фичи, не ослабление принципа V.)
- **VI. Result вместо исключений для ожидаемых ошибок.** PASS. Новые ожидаемые ошибки (`ProjectUnavailable`, `ProjectListUnavailable`, `NotLinked`, `RelinkRequired`, `InsufficientScope`, `RateLimited`, `OperationTimeout`, `CreationUncertain`, `CreationRejected`, `ProjectSaveFailed` и т.п.) возвращаются `Result`/`Result<T>`, сообщение на русском; исключения только для нарушения инвариантов/сбоя инфраструктуры; `TodoistApiClient` ловит сеть/таймаут/JSON и отдаёт `Result.Failure`; нет `POST` retry; нет silent-fallback во «Входящие».
- **VII. Качество и тестирование как ворота (NON-NEGOTIABLE).** PASS. `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; unit + integration по принципам; `xUnit`+`NSubstitute`+`FluentAssertions`; `Testcontainers`+`WireMock.Net`; проверка изоляции `TelegramUserId`, миграции, сохранения `SelectedProjectId`, `project_id`, ошибок; запрет `!`/`#pragma` без обоснования; бизнес-логика без тестов не проходит ревью.
- **Governance.** PASS. Фича не противоречит конституции; не требует поправки. Спецификация MVP 3 (`specs/003-...`) содержала вне-объёма «выбор проекта» и её допущение «создание только в Inbox»; фича 004 явно уточняет/расширяет это допущение **только** для фичи 004, сохраняя обратную совместимость (Inbox по умолчанию и при отсутствии выбора). См. spec `Assumptions`, `Что НЕ входит в фичу`. Нарушений нет → **Complexity Tracking пуст**.

**Constitution Check Result: PASS** (до Phase 0 и повторно после Phase 1; см. `### Re-check (post-design)` в конце, и research.md).

## Project Structure

### Documentation (this feature)

```text
specs/004-todoist-project-selection/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output (/speckit.plan command)
├── data-model.md        # Phase 1 output (/speckit.plan command)
├── quickstart.md        # Phase 1 output (/speckit.plan command)
├── contracts/           # Phase 1 output (/speckit.plan command)
│   ├── project-selection.md      # user-facing /project + callbacks + /add change + errors
│   └── todoist-projects-api.md   # Todoist API v1: GET /projects + POST /tasks project_id
├── checklists/requirements.md    # /speckit.specify quality checklist
└── tasks.md             # Phase 2 output (/speckit.tasks command - NOT created by /speckit.plan)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Domain/
│   ├── Entities/User.cs                     # + SelectedProjectId (string?, nullable)
│   ├── Enums/DialogState.cs                 # unchanged
│   └── Abstractions/IUserRepository.cs      # unchanged (already per-user; used to persist selection)
├── TodoistBot.Application/
│   ├── Abstractions/ITodoistApiClient.cs    # CreateTaskAsync + projectId (nullable); GetProjectsAsync reused
│   ├── Abstractions/TodoistTask.cs          # TodoistProject unchanged
│   ├── Routing/BotCommands.cs               # + Project = "/project"
│   ├── Routing/CallbackDispatcher.cs        # route td:project:* -> ProjectSelectionCallbackHandler
│   ├── Routing/CommandDispatcher.cs         # + register ProjectCommandHandler
│   ├── Todoist/Projects/                    # NEW vertical slice
│   │   ├── ProjectCommandHandler.cs         # /project: render page 1
│   │   ├── ProjectSelectionCallbackHandler.cs # td:project:select/page/reset/inbox/noop
│   │   ├── ProjectSelectionService.cs       # load list, resolve selection, validate, persist (Result)
│   │   ├── ProjectMessages.cs               # Russian strings
│   │   ├── ProjectCallbackData.cs           # td:project:* constants/format/parse (<=64 bytes)
│   │   └── ProjectErrors.cs                 # ProjectUnavailable, ProjectListUnavailable, ProjectSaveFailed, ...
│   ├── Todoist/Tasks/Add/AddCommandHandler.cs    # pass SelectedProjectId; project-aware confirmation; not created in wrong project
│   ├── Todoist/Tasks/Add/AddMessages.cs          # BuildCreated(..., projectName); not-in-Inbox wording
│   ├── Todoist/Tasks/Common/TaskErrors.cs        # + ProjectUnavailable; CreationUncertain unchanged
│   ├── Todoist/Unlink/UnlinkCallbackHandler.cs   # clear SelectedProjectId on successful unlink
│   ├── Commands/Help/*                            # /help lists /project
│   └── Commands/Start/*                           # /start lists /project
├── TodoistBot.Infrastructure/
│   ├── Todoist/TodoistApiClient.cs               # CreateTaskAsync sends project_id when present; map errors; no POST retry
│   └── Persistence/...                           # EF Core config for User.SelectedProjectId
├── TodoistBot.Migrations.Postgres/Migrations/    # NEW migration: add nullable SelectedProjectId to users
└── TodoistBot.Bot/                               # register handlers; no transport change; no secret change

tests/
├── TodoistBot.UnitTests/                         # project selection, callbacks, project_id, /add target, /help, isolation, errors
└── TodoistBot.IntegrationTests/                  # Testcontainers + WireMock: persistence, migration, Todoist /projects + POST /tasks project_id, 403/404/429/5xx
```

**Structure Decision**: Сохраняется существующая Clean Architecture + Vertical Slice. Фича = новый срез `TodoistBot.Application/Todoist/Projects/*`; минимальные расширения точек расширения (`BotCommands`, `CommandDispatcher`, `CallbackDispatcher`, `ITodoistApiClient`, `TodoistApiClient`, `User`, `AddCommandHandler`, `AddMessages`, `TaskErrors`, `UnlinkCallbackHandler`, `Help`, `Start`, EF-конфигурация, миграция, DI в `TodoistBot.Bot`). Доменный слой получает только nullable-скаляр `User.SelectedProjectId`. Проекты Todoist — read-model, не сохраняются. Новые внешние зависимости не добавляются. Проект `TodoistBot.Application` уже содержит `Todoist/Tasks/*`, `Todoist/Link`, `Todoist/Unlink`; новый `Todoist/Projects/*` соответствует стилю.

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

Нет нарушений Constitution Check. Дополнительные обоснования не требуются.

## Phase 0: Outline & Research

Выполнено. См. [research.md](research.md). Неизвестных `NEEDS CLARIFICATION` нет; все технологические выборы опираются на существующую конституцию и уже принятый в репозитории стек/стиль; формулировки пользовательских сообщений и callback-имена зафиксированы в research.md и contracts/. Исследованы: текущий `/add` (`AddCommandHandler`, `AddMessages`), `ITodoistApiClient` + `TodoistApiClient.CreateTaskAsync` (`POST /api/v1/tasks`, только `content`), `GET /api/v1/projects` (`GetProjectsAsync`, `TodoistProject`, `inbox_project`, пагинация `next_cursor`, `limit=200`), `TodoistTaskAccess`, `TodoistErrors`/`TaskErrors`, `Result`, per-user lock, `User`/`IUserRepository`, `TodoistBinding`, FSM `DialogState`, `CallbackDispatcher`/`TelegramButton`/`TelegramCallback`, `ITelegramMessageSender` (`SendTextWithKeyboardAsync`/`TryEditTextWithKeyboardAsync`/`AnswerCallbackAsync`), `/tasks` pagination pattern (`td:tasks:more`, `IDistributedCache`, TTL), `BotCommands`, `/help`,`/start`, `/unlink`, `DialogStateGuard`, EF Core + `TodoistBot.Migrations.Postgres`, Polly resilience (retry GET, no retry POST, 429, timeouts 15/5/10s), тесты xUnit+NSubstitute+FluentAssertions+Testcontainers+WireMock.Net; стиль соседних спецификаций MVP 1–3 (русский язык, контракты `bot-commands.md`/`todoist-*-api.md`, data-model, quickstart). Для каждого выбора в research.md указаны `Decision` / `Rationale` / `Alternatives considered`.

## Phase 1: Design & Contracts

Выполнено (prerequisites: research.md complete).

- **Entities → data-model.md**: `User` (+`SelectedProjectId`), `TodoistProject`, effective `ProjectSelection`, `TodoistBinding` (без изменений), `Task`/`TodoistTask` (создаётся в `project_id`), `DialogState` (без изменений); валидации из требований; переходы состояния выбора; инварианты изоляции/безопасности; связь с MVP3.
- **Interface contracts → contracts/**: пользовательский/Telegram контракт `project-selection.md` (`/project`, inline `td:project:*`, `/add` целевой проект + подтверждение, `/help`/`/start`, `/unlink`-очистка, ошибки, безопасность, совместимость MVP1–3) и `todoist-projects-api.md` (`GET /api/v1/projects`, `POST /api/v1/tasks` + `project_id`, ошибки, 401-refresh, rate-limit, no-POST-retry, no-silent-Inbox). Фича пользовательски-видима (Telegram-бот); не purely-internal → contracts созданы.
- **quickstart.md**: запускаемые сценарии проверки end-to-end (`dotnet build`, `dotnet test`, `dotnet run`, `dotnet ef migrations`, ручные проверки в Telegram, WireMock-сценарии), ссылки на contracts/data-model; без полной реализации/тест-сюитов; реализация — `tasks.md`/фаза реализации.
- **Constitution Check re-check (post-design)** — см. ниже.

### Re-check (post-design)

После дизайна Phase 1 Constitution Check **PASS** (без изменений результата):

- I: срез остаётся вертикальным; новый код не нарушает слои; `ITodoistApiClient` расширяется опциональным параметром; `User.SelectedProjectId` скаляр.
- II: изоляция сохранена; `SelectedProjectId` per-user; `project_id` перепроверяется; нет чужих проектов; contracts фиксируют.
- III: async/CancellationToken; per-user serialization; no POST retry; идемпотентные клики.
- IV: FSM без изменений; нет новых in-memory состояний; некорректные callback → `Result`.
- V: секреты не трогаются; `SelectedProjectId` не секрет; очистка при отвязке; no silent Inbox; no leaks; 401/403/refresh/rate-limit сохранены.
- VI: новые ошибки через `Result`; contracts фиксируют; no POST retry.
- VII: план тестов покрывает всё; `Nullable`/`TreatWarningsAsErrors`; миграция.
- Governance: поправка не нужна; конфликт с MVP3 разрешён явным уточнением фичи 004 с сохранением обратной совместимости.

Полный повторный анализ — в research.md `### Constitution Check re-check`. **Complexity Tracking остаётся пустым.**

## Key rules

- Use absolute paths for filesystem operations; use project-relative paths for references in documentation.
- ERROR on gate failures or unresolved clarifications. (Нет нарушений, нет неразрешённых `NEEDS CLARIFICATION`.)
