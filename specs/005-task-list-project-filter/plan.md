# Implementation Plan: Список задач зависит от выбранного проекта

**Branch**: `005-task-list-project-filter` | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/005-task-list-project-filter/spec.md`

**Note**: This template is filled in by the `/speckit.plan` command; its definition describes the execution workflow.

## Summary

`/tasks` (MVP 3, вертикальный срез `TodoistBot.Application/Todoist/Tasks/List`) показывает сейчас **все** активные задачи аккаунта из всех проектов. Фича 004 добавила per-user выбор проекта (`User.SelectedProjectId`, `null`=«Входящие», явный Inbox=сброс) для **создания** задач, но `/tasks` не фильтрует. Фича 005 добавляет фильтрацию списка `/tasks` по **эффективному проекту** пользователя, переиспользуя фичу 004: эффективный проект = выбранный по стабильному id, иначе «Входящие»; выбранный проект перепроверяется по актуальному **своему** списку Todoist; при недоступности выбранного — `ProjectUnavailable`, no silent Inbox/no all-tasks; без потери выбора. Меняется **только** набор показанных задач и заголовок; MVP 3 (активные, поля, порядок, порция 10 + «Показать ещё» по отфильтрованному набору, «Выполнить», идемпотентность, ошибки `Result` + русский, без секретов, per-user изоляция/сериализация) сохраняется; `/add`, `/project`, привязка/отвязка, завершение не меняются. Детали и обоснование решений — [research.md](research.md); модель данных — [data-model.md](data-model.md); контракт — [contracts/](contracts/); проверка — [quickstart.md](quickstart.md).

## Technical Context

**Language/Version**: C# / .NET 10 (`net10.0`); Minimal API; Docker. Обнуляемость: `Nullable=enable`; `TreatWarningsAsErrors=true` (`Directory.Build.props`).

**Primary Dependencies**: существующие — `Telegram.Bot`; Todoist REST API v1 через типизированный `HttpClient` (`IHttpClientFactory`) + `Microsoft.Extensions.Http.Resilience` (Polly retry GET, timeout, 429; **retry POST запрещён**); EF Core Code First (`TodoistBot.Migrations.Postgres`, SQLite для локального); `IDistributedCache`; ASP.NET Core Data Protection; Serilog; `Result`/`Result<T>`. Переиспользуются `ITodoistApiClient` (`GetActiveTasksAsync`, `GetProjectsAsync`), `TodoistTaskAccess`, `TodoistTokenManager`, `ProjectSelectionService` (фича 004), `ITelegramMessageSender`, `ITelegramUserLock`, `IUserRepository`, `ITaskListViewStore`, `TaskListRenderer`, `CommandDispatcher`, `CallbackDispatcher`, `ProjectErrors`, `TaskErrors`, `TodoistErrors`. **Новые внешние зависимости не вводятся.**

**Storage**: без изменений. Новых полей/таблиц/миграций **нет**. Используется существующий per-user `User.SelectedProjectId` (`string?`, nullable, не секрет; `null`=«Входящие»; фича 004, миграция `AddUserSelectedProjectId`). Todoist — источник истины по задачам/проектам; копия задач не сохраняется; краткоживущий app-level снимок `TaskListView` для пагинации (не источник истины) расширяется служебными полями фильтра (не сохраняется в БД как копия задач; секретов нет). FSM `DialogState` не меняется.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`; unit (фильтрация по эффективному проекту, no-selection→Inbox, явный Inbox, задача без проекта, задача с неизвестным проектом, `ProjectUnavailable`, no silent-fallback, пагинация отфильтрованного набора, пустой список, порядок MVP3 внутри проекта, завершение в отфильтрованном списке, совместимость `/add`, `/project`, `/help`, `/start`, изоляция `TelegramUserId`, гонки смены выбора, ошибки Todoist, парсинг/неизменность callback, рендеринг); integration `Testcontainers` (PostgreSQL) + `WireMock.Net` (Todoist `GET /tasks`, `GET /projects`, `POST /tasks`, close; 401/403/404/429/5xx/timeout; сохранение `SelectedProjectId`; per-user); контрактные тесты; принцип VII.

**Target Platform**: Telegram-бот (Minimal API, webhook/long polling), Docker; Windows/Linux.

**Project Type**: web-service (Telegram-бот + Todoist).

**Performance Goals**: из spec SC-008/SC-002/MVP3: `/tasks` первая порция 95% ≤5 с; частичный/ошибочный ответ ≤15 с; понятная ошибка ≤15 с; 100 пользователей не деградируют ответ >2×; порция не разрастается; per-user сериализация; без лишних вызовов Todoist (задачи+проекты уже грузятся; выбор читается из своего хранилища). Существующие таймауты `TaskManagementOptions` (overall 15 с, attempt 5 с, total 10 с); rate-limit; retry GET; per-user no blocking.

**Constraints**: Clean Architecture + Vertical Slice; вся запрос-к-слою-Application содержит `TelegramUserId`; доступ к Todoist только персональным токеном (`TodoistTaskAccess`); async/await + `CancellationToken`; защита от гонок per-user; `Nullable=enable`, `TreatWarningsAsErrors=true`; Russian UI/messages; `Result` вместо исключений для ожидаемых ошибок; нет секретов/ПДн в сообщениях, логах, callback, snapshot; Telegram callback ≤64 байт; POST без retry; `project_id` перепроверяется; **фильтрация MUST NOT расширять доступ / показать чужое**; не показывать частичный список; **no silent fallback во «Входящие»/ко всем задачам**.

**Scale/Scope**: многопользовательский бот; один изменённый срез `/tasks` (`TasksCommandHandler`, `TasksPageCallbackHandler`, `CompleteTaskCallbackHandler`, `TaskListRenderer`, `TaskListView`, тексты `TasksMessages`, `/help`/`/start`); никаких новых команд; фича 004 `/project` переиспользуется; per-user данные; пути деплоя/инфраструктуры не меняются. **Неопределённостей `NEEDS CLARIFICATION`, требующих исследования, нет** (см. research.md); единственная трактовка запроса и переопределение фичи 004 зафиксированы в spec FR-002/FR-028 + Assumptions; контракты фичи 004/003 согласуются на уровне документации (см. research R8) без правок прежних файлов этой командой.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Конституция `.specify/memory/constitution.md` v1.2.0, принципы I–VII + Governance.

- **I. Чистая архитектура + вертикальные срезы (NON-NEGOTIABLE).** PASS. Изменения остаются в срезе `TodoistBot.Application/Todoist/Tasks/List` (+ общий `Tasks/Common` + тексты + справка `/help`,`/start`); фильтрация — бизнес-логика Application, не зависит от Telegram/Todoist-деталей; Domain не зависит ни от чего; Infrastructure зависит от Application/Domain; доступ к Todoist через `ITodoistApiClient`; снимок пагинации — Application-тип; переиспользование `ProjectSelectionService` фичи 004; **ничего не хардкодится, новых слоёв/проектов нет**.
- **II. Строгая мультитенантность (NON-NEGOTIABLE).** PASS. Каждый запрос к Application содержит `TelegramUserId`; выбор проекта per-user из `User` по `TelegramUserId`; `IUserRepository` фильтрует по владельцу; Todoist только персональной авторизацией (`TodoistTaskAccess`); проверка принадлежности задачи и проекта; нельзя показать/отфильтровать по чужому; фильтрация не расширяет доступ; callback перепроверяется; снимок пагинации привязан к владельцу; поддельные/чужие id отклоняются. Новых таблиц/доступов нет.
- **III. Асинхронность/параллелизм/защита от гонок (NON-NEGOTIABLE).** PASS. async/await + `CancellationToken`. Чтение `SelectedProjectId`, загрузка задач/проектов, фильтрация, сохранение снимка — async. `/tasks`, смена выбора `/project`, страницы, «Выполнить» выполняются под per-user lock (`ITelegramUserLock`, `UpdateRouter`); чтение выбора и формирование отфильтрованного списка атомарны для пользователя; разные пользователи параллельно; последнее успешное изменение выбора побеждает; устаревшие кнопки безопасны; повторные нажатия идемпотентны.
- **IV. Персистентное FSM (NON-NEGOTIABLE).** PASS. `DialogState` персистентно; новых in-memory состояний нет; `/tasks` не меняет `DialogState`; неожиданное состояние сбрасывается RU-сообщением; `/cancel` не трогает `SelectedProjectId`; callback обрабатываются `Result`, без диалоговых допущений; снимок `TaskListView` краткоживущий, не источник истины, не часть FSM.
- **V. Безопасность секретов + жизненный цикл авторизации Todoist (NON-NEGOTIABLE).** PASS. `SelectedProjectId`/названия проектов не секреты; `project_id` в callback перепроверяется, не даёт доступ; секреты не в сообщениях/логах/callback/snapshot; токены зашифрованы; OAuth2/refresh/401/403-инвалидация/`/link`; **выбор не открывает чужой проект**; no silent-fallback; Serilog-маскировка не ослабляется; POST-создание вне этой фичи; `/unlink` чистит выбор; rate-limits/timeouts.
- **VI. Result вместо исключений для ожидаемых ошибок.** PASS. Ошибки фильтрации/доступа/доступности — `Result`/`Result<T>`, RU-сообщения; переиспользуются `ProjectUnavailable`, `NotLinked`, `RelinkRequired`, `InsufficientScope`, `RateLimited`, `OperationTimeout`, `ListUnavailable`, `ViewExpired`, `TaskNotFound`, `ProjectListUnavailable`-семантика фичи 004; не показывается частичный список; не молча во «Входящие»; исключения — только для реально исключительного; `TodoistApiClient` маппит сеть/таймаут/JSON → `Result.Failure`.
- **VII. Качество и тестирование как ворота (NON-NEGOTIABLE).** PASS. `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; unit + integration; `xUnit`+`NSubstitute`+`FluentAssertions`; `Testcontainers`+`WireMock.Net`; тесты `TelegramUserId`, изоляции, фильтрации, no-silent-fallback, `ProjectUnavailable`, `SelectedProjectId`, `project_id`, `Result`, `/help`/`/start`, совместимости, гонок; `!`/`#pragma` без обоснования запрещены; изменение бизнес-логики без тестов не проходит.
- **Governance.** PASS. Нет поправок конституции; фича согласуется с I–VII. **Отношение к прежним требованиям:** фича 005 явно переопределяет для `/tasks` фичу 004 FR-013 «просмотр задач не ограничивается выбранным проектом» + контракт фичи 004 §5/§10/§11 (`/tasks` не фильтруется) и MVP 3 FR-009 (все задачи); сохраняется фича 004 FR-013 в части «завершение и прочие действия не ограничиваются», фича 004 MVP-совместимость, все остальные гарантии MVP 3/004; прежние спецификации этой командой не редактируются; согласование контрактов — в документации фичи 005 (spec FR-028, research R8, `contracts/tasks-list-filtering.md`); MVP3-инварианты SC-012/FR-016 сохраняются. См. spec `Влияние на конституцию`. В **Complexity Tracking** записей нет.

**Constitution Check Result: PASS** (до Phase 0 и после Phase 1; см. `### Re-check (post-design)` в research.md).

## Project Structure

### Documentation (this feature)

```text
specs/005-task-list-project-filter/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output (/speckit.plan command)
├── data-model.md        # Phase 1 output (/speckit.plan command)
├── quickstart.md        # Phase 1 output (/speckit.plan command)
├── contracts/           # Phase 1 output (/speckit.plan command)
│   └── tasks-list-filtering.md   # контракт `/tasks` по выбранному проекту + согласование с фичей 004/003
├── spec.md              # фича 005
└── checklists/
    └── requirements.md  # чек-лист качества спеки
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Domain/                      # без изменений (User.SelectedProjectId уже есть, фича 004)
├── TodoistBot.Application/
│   ├── Abstractions/                       # ITodoistApiClient, ITaskListViewStore, ITelegramMessageSender (без изменений интерфейсов)
│   ├── Todoist/
│   │   ├── Projects/                       # ProjectSelectionService, ProjectSelection, ProjectErrors, ProjectMessages (фича 004; переиспользование)
│   │   └── Tasks/
│   │       ├── Common/
│   │       │   ├── TaskListRenderer.cs     # + заголовок проекта; фильтрация набора ДО сортировки (или в срезе)
│   │       │   ├── TaskListView.cs         # TaskListView + служебные поля фильтра (ProjectName/ProjectFilter…)
│   │       │   ├── TodoistTaskAccess.cs    # без изменений
│   │       │   └── TaskErrors.cs / TaskMessages.cs
│   │       ├── List/
│   │       │   ├── TasksCommandHandler.cs  # чтение SelectedProjectId + резолв эффективного проекта + фильтрация + заголовок + ProjectUnavailable
│   │       │   ├── TasksMessages.cs        # тексты по проекту (пусто/ошибки) + заголовок
│   │       │   └── TasksPageCallbackHandler.cs  # пагинация отфильтрованного снимка (без потери фильтра)
│   │       └── Complete/
│   │           └── CompleteTaskCallbackHandler.cs # завершение без привязки к фильтру; снимок сохраняет поля фильтра
│   └── Commands/Help, Commands/Start       # `/help`,`/start`: `/tasks` по текущему проекту + `/project`
├── TodoistBot.Infrastructure/              # без изменений (TodoistApiClient, снимок `ITaskListViewStore`, персистентность `User.SelectedProjectId` фичи 004)
└── TodoistBot.Bot/                         # без изменений
tests/
├── TodoistBot.UnitTests/                   # + тесты фильтрации `/tasks`, рендеринга, совместимости, изоляции
└── TodoistBot.IntegrationTests/            # + WireMock Todoist + Testcontainers PostgreSQL для `/tasks` по проекту и `SelectedProjectId`
```

**Structure Decision**: сохраняется текущая структура Clean Architecture + Vertical Slice (`src/TodoistBot.Domain`, `src/TodoistBot.Application`, `src/TodoistBot.Infrastructure`, `src/TodoistBot.Bot`, `tests/{TodoistBot.UnitTests,TodoistBot.IntegrationTests}`). Фича локализована в срезе `Tasks/List` (+ общий `Tasks/Common` + переиспользование `Projects/ProjectSelectionService` фичи 004 + справка). **Новых проектов/слоёв/пакетов/миграций/таблиц не вводится.**

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

Нет нарушений Constitution Check — таблица не требуется.

---

## Phase 0: Outline & Research

Все `NEEDS CLARIFICATION` из Technical Context разрешены; спорные места решены и обоснованы в [research.md](research.md) (Decision / Rationale / Alternatives considered): эффективный проект и переиспользование фичи 004; точка фильтрации и источник данных; правила matching по проекту и Inbox; `ProjectUnavailable`/no silent-fallback; пагинация и снимок; завершение в отфильтрованном списке; параллелизм/гонки; тексты RU; работа без привязки; согласование контрактов фичи 003/004 (MVP3-FR-009, фича004-FR-013/контракт) под spec FR-028; отсутствие новых данных/зависимостей/миграций; тест-стратегия.

**Output**: research.md

## Phase 1: Design & Contracts

**Prerequisites:** research.md complete

1. **data-model.md**: сущности фичи (Пользователь.ВыбранныйПроект per-user; ЭффективныйПроект; ПроектTodoist; ЗадачаTodoist; ПросмотрСписка(отфильтрованный снимок); переходы выбора; валидация; **нет новых полей/таблиц/миграций**).
2. **contracts/tasks-list-filtering.md**: контракт `/tasks` под фильтрацию (эффективный проект; заголовок; поля; порядок; пагинация отфильтрованного набора; пустой список; «Выполнить»; `/add`-совместимость; смена `/project`; `ProjectUnavailable`; ошибки/`Result`; RU; per-user; no silent-fallback; без секретов; устаревшие кнопки; `/help`,`/start`; согласование с фичей 004 FR-028 + контракты фичи 003/004). Без реализации кода.
3. **quickstart.md**: воспроизводимые сценарии валидации end-to-end (выбран проект X → `/tasks` только X; без выбора/«Входящие» → только Inbox; задача без проекта; переименование; смена/сброс `/project`; пагинация; пустой проект; `/add` в проект; «Выполнить»; выбранный проект удалён/архивирован/недоступен; нет привязки/`/link`; недействительная привязка; недостаточные права; Todoist down/timeout/429; ошибка загрузки; гонки; перезапуск; per-user; секреты в логах; `/help`,`/start`), команды `dotnet test`, структура проектов, ожидаемые результаты; ссылки на contracts/data-model.

**Output**: data-model.md, contracts/tasks-list-filtering.md, quickstart.md

### Re-check (post-design)

Constitution Check пере-оценён после Phase 1 — см. [research.md](research.md) `### Re-check (post-design)`. Результат: **PASS**, новых нарушений нет, поправок конституции не требуется.

## Key rules

- Use absolute paths for filesystem operations; use project-relative paths for references in documentation
- ERROR on gate failures or unresolved clarifications
