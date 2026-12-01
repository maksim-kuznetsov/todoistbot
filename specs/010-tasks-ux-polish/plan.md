# Implementation Plan: UX-полировка списка: компактный срок, кнопки в один ряд и чистый чат после /add

**Branch**: `010-tasks-ux-polish` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/010-tasks-ux-polish/spec.md`

## Summary

Фича — точечная UX/UI-доработка поверх MVP 3 и фич 004–009:

1. **Компактный срок.** Срок задачи (дата/«Без срока») сейчас выводится второстепенным инлайном `TelegramRichMuted`, который Bot-слой рендерит как `<i>`. Rich-message не поддерживает цвет, но поддерживает `<sub>`/`<sup>` (меньший кегль) — поэтому меняется **только маппинг** `TelegramRichMuted` → `<sub>…</sub>` в `RichMessageHtmlBuilder`; Application/Domain и модель строки не меняются.
2. **Кнопки в один ряд.** `TaskListRenderer.Render` сейчас складывает навигацию и «Обновить» в **разные** `TelegramRichButtonRow`. Он формирует **одну** строку кнопок `[‹ Назад] [Показать ещё] [🔄 Обновить]` (при наличии) и такую же единственную строку в plain-fallback.
3. **`/add` не мусорит чат.** В сценарий `/add` добавляются два побочных шага после обработки: сообщение с командой удаляется (best-effort), а открытый список задач пользователя обновляется в **том же** сообщении; если обновить на месте нельзя — устаревшее сообщение списка удаляется, и отправляется свежий список. Для этого входящий `MessageId` доводится до `CommandContext`, у `ITelegramMessageSender` появляется `TryDeleteMessageAsync`, а у `ITaskListViewStore` — `GetLatestAsync` (последний открытый список пользователя).

Набор задач, дерево/порядок (006–008), фильтр проекта (005), чекбоксы и семантика завершения/возврата, навигация и кнопка «Обновить» (009), тексты ошибок и изоляция сохраняются. Новых таблиц, миграций, команд, endpoint-ов и пакетов нет.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004–009.

**Primary Dependencies**: без новых пакетов. Используются существующие: `Telegram.Bot` 22.10.5 (Rich Messages: HTML `<i>`, `<b>`, `<sub>`, `<tg-button>`, `<tg-button-row>`; метод `DeleteMessage`), `Microsoft.Extensions.Options`, `Microsoft.Extensions.Caching.Memory`, `Serilog`, EF Core 10.

**Storage**: без новых таблиц и миграций. Снимок списка — существующий `ITaskListViewStore` (`IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`); добавляется только **in-memory**-индекс «последнее сообщение списка пользователя» (`GetLatestAsync`) для обновления/удаления открытого списка после `/add`. Постоянной копии задач нет; БД не меняется.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`. Юнит: `RichMessageHtmlBuilderTests` (`<sub>` для срока, экранирование), `TaskListRendererTests` (один ряд кнопок в rich и fallback, границы страниц), `AddCommandHandlerTests` (удаление команды, обновление/замена открытого списка, отсутствие списка, ошибки), `MemoryTaskListViewStoreTests` (`GetLatestAsync`, истечение, удаление), `UpdateRouterTests`/`StartCommandHandlerTests` (сигнатура и тексты), `FakeTaskListViewStore`/`TaskTestContext` (новые методы). Интеграция (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`): `/tasks` → `/add` чистит команду и обновляет список; `RecordingTelegramMessageSender` фиксирует удаления; запуск при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram.

**Performance Goals**: как в 006–009 — 95% первых порций `/tasks`, обновлений и `/add` ≤5 секунд, ошибка ≤15 секунд (общий таймаут `Tasks:OverallTimeoutSeconds`). `/add` выполняет создание задачи и один проход загрузки списка эффективного проекта (только при наличии открытого списка).

**Constraints**: rich message — HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах); срок — нейтральный инлайн `TelegramRichMuted` (Bot рендерит `<sub>`); одна строка управления ≤ 8 кнопок (`Tasks:PageSize` = 20, накладные ≤ 3 кнопки); `callback_data` без изменений (1–64 байта); `MessageId` — целое; удаление сообщения best-effort (транспорт может отказать — проглатывается); секреты и содержимое задач не попадают в callback/логи/постоянное хранилище.

**Scale/Scope**: многопользовательский бот; порция 20 без изменений. Изменяются: `Abstractions/ITelegramMessageSender` (+`TryDeleteMessageAsync`), `Abstractions/IBotUpdateRouter` (сигнатура `RouteMessageAsync`), `Routing/CommandContext` (+`MessageId`), `Routing/UpdateRouter`, `Todoist/Tasks/Common/TaskListView` (`ITaskListViewStore` +`GetLatestAsync`), `Todoist/Tasks/Add/AddCommandHandler` (+очистка и обновление), `Commands/Help/HelpMessages`, `Commands/Start/StartMessages`, `Bot/Messaging/TelegramMessageSender` (+удаление), `Bot/Messaging/RichMessageHtmlBuilder` (`<sub>`), `Bot/Polling/LongPollingService`, `Infrastructure/Caching/MemoryTaskListViewStore` (+latest-индекс), `Application/DependencyInjection`; тесты. Новое: `Todoist/Tasks/Add/AddTaskListRefresher`. 0 новых таблиц/миграций/команд/пакетов.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Срок/кнопки/очистка — в срезе `Application/Todoist/Tasks`; `<sub>`/HTML и удаление — в Bot-слое; `TelegramRichMuted` остаётся нейтральным инлайном; Domain не меняется | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном | Удаление команды и обновление списка выполняются в контексте `TelegramUserId`; `GetLatestAsync` возвращает только снимок владельца; аккаунт снимка сверяется с токеном; чужие сообщения не затрагиваются | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Создание, загрузка и удаление — async с `CancellationToken`; выполняются под per-user lock (`UpdateRouter`); обновление/удаление идемпотентны, неудачное удаление безопасно | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше; Result для неожиданного | Новых шагов FSM нет; `/add` не меняет состояние; устаревшие/неожиданные кнопки → RU-сообщение (009) | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | `MessageId` и цель обновления — не секрет; HTML из нейтральной модели; логи без содержимого задач и PII | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | Ошибки удаления/загрузки/обновления — ожидаемые, best-effort через `Result`; исключений для ожидаемых случаев нет | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает `<sub>` (rich/fallback), один ряд кнопок (границы, fallback), очистку `/add` (есть/нет списка, замена, неудача удаления, ошибка Todoist), изоляцию; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/task-list-presentation.md](./contracts/task-list-presentation.md), [contracts/add-chat-cleanup.md](./contracts/add-chat-cleanup.md), [quickstart.md](./quickstart.md) подтверждают принципы I–VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/010-tasks-ux-polish/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── task-list-presentation.md   # срок компактнее + кнопки в один ряд (rich/fallback)
│   └── add-chat-cleanup.md         # удаление команды + обновление/замена открытого списка
├── checklists/
│   └── requirements.md
├── spec.md
└── tasks.md             # Phase 2 output (/speckit.tasks)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Application/
│   ├── Abstractions/
│   │   ├── IBotUpdateRouter.cs                 # ИЗМЕНЕНО: RouteMessageAsync(+long? messageId)
│   │   └── ITelegramMessageSender.cs           # ИЗМЕНЕНО: + TryDeleteMessageAsync
│   ├── Commands/
│   │   ├── Help/HelpMessages.cs                # ИЗМЕНЕНО: /add чистит команду и обновляет список; срок компактнее
│   │   └── Start/StartMessages.cs              # ИЗМЕНЕНО: то же
│   ├── Routing/
│   │   ├── CommandContext.cs                   # ИЗМЕНЕНО: + long? MessageId
│   │   └── UpdateRouter.cs                     # ИЗМЕНЕНО: прокинуть MessageId в CommandContext
│   ├── DependencyInjection.cs                  # ИЗМЕНЕНО: регистрация AddTaskListRefresher
│   └── Todoist/Tasks/
│       ├── Add/
│       │   ├── AddCommandHandler.cs            # ИЗМЕНЕНО: удаление команды + вызов обновления списка
│       │   ├── AddTaskListRefresher.cs         # НОВОЕ: обновление/замена открытого списка после /add
│       │   └── AddMessages.cs                  # без изменений
│       └── Common/
│           └── TaskListView.cs                 # ИЗМЕНЕНО: ITaskListViewStore + GetLatestAsync
├── TodoistBot.Bot/
│   ├── Messaging/
│   │   ├── RichMessageHtmlBuilder.cs           # ИЗМЕНЕНО: TelegramRichMuted → <sub>…</sub>
│   │   └── TelegramMessageSender.cs            # ИЗМЕНЕНО: реализация DeleteMessage (best-effort)
│   └── Polling/LongPollingService.cs           # ИЗМЕНЕНО: передать message.MessageId в RouteMessageAsync
└── TodoistBot.Infrastructure/
    └── Caching/MemoryTaskListViewStore.cs      # ИЗМЕНЕНО: индекс «последнее сообщение» + GetLatestAsync
tests/
├── TodoistBot.UnitTests/
│   ├── Routing/UpdateRouterTests.cs            # ИЗМЕНЕНО: сигнатура RouteMessageAsync(+messageId)
│   ├── Commands/HelpCommandHandlerTests.cs     # ИЗМЕНЕНО: текст справки
│   ├── Commands/StartCommandHandlerTests.cs    # ИЗМЕНЕНО: текст /start + CommandContext(messageId)
│   ├── Tasks/
│   │   ├── AddCommandHandlerTests.cs           # ИЗМЕНЕНО: удаление команды, обновление/замена списка
│   │   ├── RichMessageHtmlBuilderTests.cs      # ИЗМЕНЕНО: <sub> для срока
│   │   ├── TaskListRendererTests.cs            # ИЗМЕНЕНО: один ряд кнопок (rich/fallback)
│   │   ├── MemoryTaskListViewStoreTests.cs     # ИЗМЕНЕНО: GetLatestAsync
│   │   ├── TaskTestContext.cs                  # ИЗМЕНЕНО: Refresher, Context(text,messageId), стабы удаления
│   │   └── ../TestDoubles/TestDoubles.cs       # ИЗМЕНЕНО: FakeTaskListViewStore.GetLatestAsync
└── TodoistBot.IntegrationTests/
    ├── Infrastructure/RecordingTelegramMessageSender.cs  # ИЗМЕНЕНО: TryDeleteMessageAsync + DeletedMessages
    ├── Infrastructure/IntegrationTestBase.cs             # ИЗМЕНЕНО: RouteMessageAsync(+messageId)
    └── TaskCreateTests.cs                                 # ИЗМЕНЕНО: /add чистит команду и обновляет список
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Вся пользовательская логика — в `Application/Todoist/Tasks` (без зависимости от `Telegram.Bot`); HTML (`<sub>`, `<tg-button-row>`) и удаление сообщения формирует Bot-слой. Изменение срока — только маппинг в Bot-слое, поэтому Application/Domain не трогаются. Очистка `/add` локализована в срезе `Tasks/Add` (`AddCommandHandler` + `AddTaskListRefresher`); инфраструктурные мелочи (последний `MessageId`) — в существующем `ITaskListViewStore`. `MessageId` доводится до `CommandContext` через `IBotUpdateRouter`. Новых таблиц/миграций/endpoint-ов/пакетов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
