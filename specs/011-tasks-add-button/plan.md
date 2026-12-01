# Implementation Plan: Кнопка «Добавить» в списке задач и добавление задачи в том же сообщении

**Branch**: `011-tasks-add-button` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/011-tasks-add-button/spec.md`

## Summary

Фича добавляет в экран `/tasks` (фичи 006–010) кнопку **«➕ Добавить»** рядом с «🔄 Обновить» и сценарий создания задачи **прямо из списка**, без команды `/add` и без новых сообщений:

1. **Кнопка «➕ Добавить».** `TaskListRenderer.Render` добавляет в **существующий ряд управления** (фича 010: `[‹ Назад] [Показать ещё] [🔄 Обновить]`) кнопку `[➕ Добавить]` с callback `td:tasks:add` (rich и plain-fallback). Кнопка также появляется в пустом состоянии списка.
2. **Режим добавления (FSM).** Нажатие «➕ Добавить» обрабатывает новый `TasksAddCallbackHandler`: проверяет привязку, показывает **попап** (`AnswerCallbackAsync`, уже используется для навигации/обновления), переводит пользователя в **существующее** состояние `DialogState.AwaitingTaskText` (значение enum и колонка `Users.State` уже есть — миграция не нужна) и запоминает целевое сообщение списка в новом in-memory `ITaskAddTargetStore`.
3. **Текст → задача → то же сообщение.** Следующее текстовое сообщение перехватывает `DialogStateGuard` (ветка `AwaitingTaskText`) и передаёт в новый `AddTaskFromListService`: валидация текста, создание задачи в эффективном проекте (как `/add`), удаление сообщения с текстом (best-effort), обновление **того же** сообщения списка (`TaskListRefresher.RefreshLatestAsync`, при устаревшем снимке — `RebuildAsync(target)`), подтверждение только если списка не было. После добавления бот **остаётся в режиме** (Q2: B) — можно отправлять задачи подряд; выход — `/cancel`.

Набор задач, дерево/порядок (006–008), фильтр проекта (005), чекбоксы и семантика завершения/возврата, навигация/обновление (009), компактный срок/один ряд/авто-восстановление (010), команда `/add`, тексты ошибок и изоляция сохраняются. Новых таблиц, миграций, endpoint-ов и пакетов нет.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004–010.

**Primary Dependencies**: без новых пакетов. Используются существующие: `Telegram.Bot` 22.10.5 (`AnswerCallbackQuery` — попап/тост, `DeleteMessage`, Rich Messages: `<tg-button>`, `<tg-button-row>`, `<sub>`, `<b>`), `Microsoft.Extensions.Options`, `Microsoft.Extensions.Caching.Memory`, `Serilog`, EF Core 10.

**Storage**: без новых таблиц и миграций. Состояние диалога — существующий `User.State` (`DialogState.AwaitingTaskText`, уже в enum и колонке `Users.State` строкой ≤64). Целевое сообщение списка для цикла добавления — новый **in-memory** `ITaskAddTargetStore` (per-user `MessageId`), рядом с существующим снимком (`ITaskListViewStore`, `IMemoryCache`). Постоянной копии задач нет.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`. Юнит: `TaskCallbackDataTests` (`td:tasks:add`), `TaskListRendererTests` (кнопка в ряду, rich/fallback, пусто), `TasksAddCallbackHandlerTests` (привязка, состояние, target, попап), `AddTaskFromListServiceTests` (создание, in-place, устаревший снимок, ошибки, подтверждение), `DialogStateGuardTests` (ветка `AwaitingTaskText`: текст/`/cancel`/другая команда), `MemoryTaskAddTargetStoreTests`, `TaskTestContext`/`FakeTaskAddTargetStore`. Интеграция (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`): `/tasks` → «➕ Добавить» → текст → задача в том же сообщении, текст удалён, число сообщений не растёт; запуск при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram.

**Performance Goals**: как в 006–010 — 95% первых порций `/tasks`, обновлений и добавлений ≤5 секунд, ошибка ≤15 секунд (общий таймаут `Tasks:OverallTimeoutSeconds`). Добавление из списка выполняет создание задачи и один проход загрузки списка эффективного проекта (только при наличии открытого списка).

**Constraints**: попап Telegram — **только для показа** (ввода не принимает), поэтому текст собирается через FSM; `callback_data` ≤64 байта; одна строка управления ≤ 8 кнопок (накладные ≤ 4); rich-message HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах); удаление сообщения best-effort (транспорт может отказать — проглатывается); состояние FSM персистентно (`User.State`), целевое сообщение — in-memory (как снимок); секреты и содержимое задач не попадают в callback/логи/постоянное хранилище.

**Scale/Scope**: многопользовательский бот; порция 20 без изменений. Изменяются: `Todoist/Tasks/Common/TaskCallbackData` (+`Add`), `Todoist/Tasks/Common/TaskListRenderer` (+кнопка, пустое состояние), `Todoist/Tasks/Add/AddMessages` (+тексты), `Routing/DialogStateGuard` (+ветка `AwaitingTaskText`), `Routing/CallbackDispatcher` (+handler), `Commands/Help/HelpMessages`, `Commands/Start/StartMessages`, `Todoist/Tasks/List/TasksCommandHandler` (пустое состояние с кнопками), `DependencyInjection` (Application/Infrastructure). Новое: `Todoist/Tasks/Add/TasksAddCallbackHandler`, `Todoist/Tasks/Add/AddTaskFromListService`, `Todoist/Tasks/Common/ITaskAddTargetStore`, `Infrastructure/Caching/MemoryTaskAddTargetStore`; тесты. 0 новых таблиц/миграций/команд/пакетов.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Кнопка/сценарий — в срезе `Application/Todoist/Tasks`; попап (тост), удаление и HTML — в Bot-слое; `ITaskAddTargetStore` — порт в Application, реализация в Infrastructure; Domain не меняется | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном | Состояние, target и обновление списка — в контексте `TelegramUserId`; target per-user; чужое сообщение не обновляется/не удаляется; создание — своим токеном | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Все операции async с `CancellationToken`; выполняются под per-user lock (`UpdateRouter`); повторные нажатия/тексты идемпотентны, неудачное удаление безопасно | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше; Result для неожиданного | Используется существующее `User.State = AwaitingTaskText` (БД, строкой); переходы явные (Add → Awaiting; текст → обработка; `/cancel`/команда → None); неожиданный шаг → RU-сообщение | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | `MessageId` и target — не секрет; попап/HTML из нейтральной модели; логи без содержимого задач и PII; новых секретов нет | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | Ошибки валидации/проекта/создания/загрузки/удаления — ожидаемые, через `Result`/best-effort; исключений для потока нет | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает кнопку (rich/fallback/пусто), FSM-ветку (текст/отмена/команда), создание из списка (in-place, устаревший снимок, ошибки, подтверждение), target-store, изоляцию; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/tasks-add-button.md](./contracts/tasks-add-button.md), [contracts/add-from-list.md](./contracts/add-from-list.md), [quickstart.md](./quickstart.md) подтверждают принципы I–VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/011-tasks-add-button/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── tasks-add-button.md   # кнопка «➕ Добавить» в ряду управления (rich/fallback/пусто) + попап
│   └── add-from-list.md      # поток «нажал → текст → задача в том же сообщении» + отмена
├── checklists/
│   └── requirements.md
├── spec.md
└── tasks.md             # Phase 2 output (/speckit.tasks)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Application/
│   ├── Commands/
│   │   ├── Help/HelpMessages.cs                 # ИЗМЕНЕНО: упоминание добавления из списка
│   │   └── Start/StartMessages.cs               # ИЗМЕНЕНО: то же
│   ├── Routing/
│   │   ├── CallbackDispatcher.cs                # ИЗМЕНЕНО: + TasksAddCallbackHandler
│   │   ├── DialogStateGuard.cs                  # ИЗМЕНЕНО: ветка AwaitingTaskText (текст/отмена/команда)
│   │   └── DialogStateGuardMessages.cs          # ИЗМЕНЕНО: тексты режима добавления (или AddMessages)
│   ├── DependencyInjection.cs                   # ИЗМЕНЕНО: регистрация новых сервисов
│   └── Todoist/Tasks/
│       ├── Add/
│       │   ├── AddMessages.cs                   # ИЗМЕНЕНО: + подсказка/отмена/пустой текст
│       │   ├── TasksAddCallbackHandler.cs       # НОВОЕ: нажатие «➕ Добавить» → попап + FSM + target
│       │   └── AddTaskFromListService.cs        # НОВОЕ: текст → задача → обновление того же списка
│       ├── Common/
│       │   ├── TaskCallbackData.cs              # ИЗМЕНЕНО: + Add/IsAdd (td:tasks:add)
│       │   ├── TaskListRenderer.cs              # ИЗМЕНЕНО: + «➕ Добавить» в ряд; пустое состояние с кнопками
│       │   └── ITaskAddTargetStore.cs           # НОВОЕ: порт «целевое сообщение списка» (per-user)
│       └── List/
│           └── TasksCommandHandler.cs           # ИЗМЕНЕНО: пустой список — сообщение с кнопками «➕ Добавить»/«🔄 Обновить»
├── TodoistBot.Bot/
│   └── Messaging/TelegramMessageSender.cs       # без изменений (AnswerCallbackAsync/DeleteMessage уже есть)
└── TodoistBot.Infrastructure/
    ├── Caching/MemoryTaskAddTargetStore.cs       # НОВОЕ: in-memory target per-user
    └── DependencyInjection.cs                    # ИЗМЕНЕНО: регистрация ITaskAddTargetStore
tests/
├── TodoistBot.UnitTests/
│   ├── Routing/DialogStateGuardTests.cs          # ИЗМЕНЕНО: ветка AwaitingTaskText (текст/отмена/команда)
│   ├── Commands/HelpCommandHandlerTests.cs       # ИЗМЕНЕНО: текст справки
│   ├── Commands/StartCommandHandlerTests.cs      # ИЗМЕНЕНО: текст /start
│   ├── Tasks/
│   │   ├── TaskCallbackDataTests.cs              # ИЗМЕНЕНО: td:tasks:add
│   │   ├── TaskListRendererTests.cs              # ИЗМЕНЕНО: кнопка в ряду, пустое состояние
│   │   ├── TasksAddCallbackHandlerTests.cs       # НОВОЕ
│   │   ├── AddTaskFromListServiceTests.cs        # НОВОЕ
│   │   ├── MemoryTaskAddTargetStoreTests.cs      # НОВОЕ
│   │   └── TaskTestContext.cs                    # ИЗМЕНЕНО: новые сервисы, target-store, Context(text, messageId)
│   └── TestDoubles/TestDoubles.cs                # ИЗМЕНЕНО: FakeTaskAddTargetStore
└── TodoistBot.IntegrationTests/
    ├── Infrastructure/RecordingTelegramMessageSender.cs  # ИЗМЕНЕНО: фиксация удалений/попапов (при необходимости)
    └── TasksAddFromListTests.cs                          # НОВОЕ: полный поток из списка
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Вся пользовательская логика — в `Application/Todoist/Tasks` (без зависимости от `Telegram.Bot`); попап (тост) и удаление сообщения формирует Bot-слой через существующий `ITelegramMessageSender`. Кнопка и сценарий локализованы в срезе `Tasks/Add`; FSM-ветка — в существующем `DialogStateGuard`, который делегирует создание задачи в `AddTaskFromListService`. Целевое сообщение списка — новый in-memory-порт `ITaskAddTargetStore` (реализация в Infrastructure), по образцу снимка `ITaskListViewStore`. `DialogState.AwaitingTaskText` уже существует — миграции не нужны. Новых таблиц/миграций/endpoint-ов/пакетов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
