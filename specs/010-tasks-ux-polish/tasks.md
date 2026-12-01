# Tasks: UX-полировка списка — компактный срок, кнопки в один ряд и чистый чат после /add

**Input**: Design documents from `/specs/010-tasks-ux-polish/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE) требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4; приоритеты P1→P3 из spec.md). **Общие файлы (правки последовательны, не параллельны):**
- `src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs` — T011 (US3);
- `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs` — T011 (US3, чтобы сборка осталась зелёной после смены конструктора);
- `src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs` — T002 (foundational);
- `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs` — T002;
- `src/TodoistBot.Application/Abstractions/IBotUpdateRouter.cs` / `Routing/CommandContext.cs` / `Routing/UpdateRouter.cs` — T003;
- `src/TodoistBot.Bot/Polling/LongPollingService.cs` — T003;
- `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs` (`ITaskListViewStore`) — T004.

**Canonical constraints**: Все ограничения полей/сервисов — в [data-model.md](data-model.md); представление списка — [contracts/task-list-presentation.md](contracts/task-list-presentation.md); очистка `/add` и проброс `MessageId` — [contracts/add-chat-cleanup.md](contracts/add-chat-cleanup.md); решения — [research.md](research.md). Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/endpoint-ов/пакетов нет**; `PageSize` = 20, callback-данные без изменений; прежние спецификации/конституция не редактируются; Domain не меняется.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,List,Add,Complete}/`; абстракции `src/TodoistBot.Application/Abstractions/`; маршрутизация `src/TodoistBot.Application/Routing/`; DI `src/TodoistBot.Application/DependencyInjection.cs`; тексты команд `src/TodoistBot.Application/Commands/`; Bot-транспорт `src/TodoistBot.Bot/{Messaging,Polling}/`; кэш `src/TodoistBot.Infrastructure/Caching/`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,Routing}/`, `tests/TodoistBot.IntegrationTests/`.
- **Никаких** новых проектов, пакетов, миграций, команд/`BotCommands`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и подтвердить существующие точки расширения; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить точки расширения: `TelegramRichMessage`/`TelegramRichMuted`/`TelegramRichButtonRow`, `RichMessageHtmlBuilder.BuildHtml`, `TaskListRenderer.Render`, `TaskListView`/`ITaskListViewStore`/`MemoryTaskListViewStore`, `AddCommandHandler`, `CommandContext`/`UpdateRouter`/`IBotUpdateRouter`, `LongPollingService`, `TelegramMessageSender`, `Application/DependencyInjection.cs`, `HelpMessages`/`StartMessages`, `TaskTestContext`/`FakeTaskListViewStore`, `RecordingTelegramMessageSender`/`IntegrationTestBase`. Цитаты `data-model.md` `CommandContext.MessageId`, `ITaskListViewStore.GetLatestAsync`, `TelegramRichMuted`, `TaskListView.MessageId`; research R-01…R-10; spec FR-001…FR-028.

**Checkpoint**: Baseline green; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Общие низкоуровневые изменения транспорта и хранилища, которые нужны US3 и затрагивают все реализации интерфейсов (держат сборку зелёной).

**⚠️ CRITICAL**: US3 не начинать до завершения этой фазы; US1/US2 от этой фазы не зависят

- [X] T002 [P] `ITelegramMessageSender` в `src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs`: добавить `Task<Result> TryDeleteMessageAsync(TelegramUserId telegramUserId, int messageId, CancellationToken cancellationToken)` (best-effort). Реализовать в `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs` через `DeleteMessage(chatId, messageId)`; ожидаемые `ApiRequestException` → `Result.Failure` (исключение не пробрасывается). Реализовать заглушку в `tests/TodoistBot.IntegrationTests/Infrastructure/RecordingTelegramMessageSender.cs` (+ очередь `DeletedMessages`). Цитаты `contracts/add-chat-cleanup.md` §2; `data-model.md` §5; research R-04. (Блокирует US3.)
- [X] T003 `CommandContext` в `src/TodoistBot.Application/Routing/CommandContext.cs`: добавить `long? MessageId = null`. `IBotUpdateRouter.RouteMessageAsync` в `src/TodoistBot.Application/Abstractions/IBotUpdateRouter.cs` и `UpdateRouter` в `src/TodoistBot.Application/Routing/UpdateRouter.cs`: принять `long? messageId` и прокинуть в `CommandContext`. `LongPollingService` в `src/TodoistBot.Bot/Polling/LongPollingService.cs`: передать `message.MessageId`. Обновить вызовы: `tests/TodoistBot.UnitTests/Routing/UpdateRouterTests.cs`, `tests/TodoistBot.IntegrationTests/Infrastructure/IntegrationTestBase.cs` (`RouteMessageAsync(..., long? messageId = null)`). Цитаты `data-model.md` `CommandContext.MessageId`; `contracts/add-chat-cleanup.md` §4; research R-03. (Блокирует US3.)
- [X] T004 [P] `ITaskListViewStore` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: добавить `Task<Result<TaskListView>> GetLatestAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)`. Реализовать в `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`: in-memory индекс `latestMessageByUser` (`ConcurrentDictionary<long,long>`), обновляемый в `SaveAsync`; `GetAsync`/`RemoveAsync` чистят индекс при истечении/удалении последнего; `GetLatestAsync` делегирует в `GetAsync` (проверка владельца и срока `ViewLifetimeMinutes`). Обновить `tests/TodoistBot.UnitTests/TestDoubles/TestDoubles.cs` (`FakeTaskListViewStore.GetLatestAsync`). Цитаты `data-model.md` `ITaskListViewStore.GetLatestAsync`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListView.CreatedAtUtc`; research R-05. (Блокирует US3.)

**Checkpoint**: Транспорт, проброс `MessageId` и хранилище готовы — US3 can begin; US1/US2 не блокированы.

---

## Phase 3: User Story 1 - Компактный срок (Priority: P1) 🎯 MVP

**Goal**: Срок (дата/«Без срока») отображается уменьшенным второстепенным стилем (`<sub>`), отличным от названия; название — главный акцент (жирное для `P1`/`P2`). (spec US1; FR-001…FR-006.)

**Independent Test**: строка задачи → срок рендерится как `<sub>…</sub>`, название — `<b>`/обычный текст; разделитель ` · ` сохранён; экранирование внутри `<sub>`. quickstart T1. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T005 [P] [US1] Unit `RichMessageHtmlBuilderTests` в `tests/TodoistBot.UnitTests/Tasks/RichMessageHtmlBuilderTests.cs`: `TelegramRichMuted` рендерится как `<sub>…</sub>` (было `<i>`); пользовательский текст внутри `<sub>` экранируется (`&`, `<`, `>`); существующие `<b>`/`<tg-button>`/`<tg-button-row>` не меняются. Цитаты `data-model.md` `TelegramRichMuted`, `TelegramRichText`, `TelegramRichBold`, `TelegramRichButtonRow`; контракт `contracts/task-list-presentation.md` §1.

### Implementation for User Story 1

- [X] T006 [US1] `RichMessageHtmlBuilder.BuildHtml` в `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs`: `case TelegramRichMuted muted: html.Append("<sub>").Append(EscapeText(muted.Text)).Append("</sub>");` (заменить `<i>`); экранирование как у прочих инлайнов; модель и `TaskListRenderer` не менять. (Depends T005.) Цитаты `data-model.md` `TelegramRichMuted`; research R-01; контракт §1.

**Checkpoint**: US1 testable independently (компактный срок).

---

## Phase 4: User Story 2 - Кнопки в один ряд (Priority: P1)

**Goal**: Элементы управления `[‹ Назад] [Показать ещё] [🔄 Обновить]` стоят **в одном ряду** (rich и fallback); на крайних страницах лишние скрыты; «🔄 Обновить» всегда. (spec US2; FR-007…FR-011.)

**Independent Test**: rich-сообщение — один `TelegramRichButtonRow` с доступными кнопками; fallback — одна строка кнопок управления; первая/средняя/последняя/одна страница. quickstart T2. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T007 [P] [US2] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: rich — ровно одна строка управления; первая страница `[Показать ещё] [🔄 Обновить]`; средняя `[‹ Назад] [Показать ещё] [🔄 Обновить]`; последняя `[‹ Назад] [🔄 Обновить]`; одна страница `[🔄 Обновить]`; callback-данные без изменений; fallback — одна строка управления теми же кнопками; срок остаётся `TelegramRichMuted`. Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TelegramRichButtonRow`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; контракт `contracts/task-list-presentation.md` §2/§3.

### Implementation for User Story 2

- [X] T008 [US2] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: заменить отдельные строки навигации и «Обновить» на **одну** строку `controlButtons` = `[‹ Назад при safePage>0]` + `[Показать ещё при safePage<totalPages-1]` + `[🔄 Обновить всегда]` → один `TelegramRichButtonRow`; в fallback — та же одна строка `TelegramButton`; строки кнопок-задач не менять. (Depends T007.) Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TelegramRichButtonRow`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; research R-02; контракт §2.

**Checkpoint**: US2 testable independently (кнопки в один ряд).

---

## Phase 5: User Story 3 - `/add` чистит чат и обновляет список (Priority: P1)

**Goal**: `/add` удаляет сообщение с командой (best-effort) и обновляет открытый список в том же сообщении; если обновить нельзя — удаляет устаревший и показывает новый; без открытого списка — только подтверждение. (spec US3; FR-012…FR-020.)

**Independent Test**: `/tasks` → `/add` → команда удалена, список обновлён в том же сообщении, новых сообщений-списков нет; устаревший список заменяется; ошибка удаления/загрузки безопасна. quickstart T4–T8. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T009 [P] [US3] Unit `MemoryTaskListViewStoreTests` в `tests/TodoistBot.UnitTests/Tasks/MemoryTaskListViewStoreTests.cs`: `GetLatestAsync` — нет снимка → `ViewExpired`; после `SaveAsync` возвращает последний `MessageId`; истечение по `ViewLifetimeMinutes` → `ViewExpired` и очистка индекса; `RemoveAsync` последнего → `ViewExpired`; чужой `TelegramUserId` не возвращается. Цитаты `data-model.md` `ITaskListViewStore.GetLatestAsync`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListView.CreatedAtUtc`.
- [X] T010 [P] [US3] Unit `AddCommandHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/AddCommandHandlerTests.cs`: при `CommandContext.MessageId` сообщение удаляется (`TryDeleteMessageAsync`) при успехе и при отказе (валидация/нет привязки/ошибка создания); без `MessageId` — не удаляется; при открытом списке вызывается `TryEditRichMessageAsync` с тем же `MessageId` и **не** вызывается `SendRichMessageAsync`; нет открытого списка — обновления нет; ошибка edit → `TryDeleteMessageAsync` + `SendRichMessageAsync`; ошибка загрузки списка → список не трогается; подтверждение публикуется только когда открытого списка не было. Цитаты `data-model.md` `CommandContext.MessageId`, `ITaskListViewStore.GetLatestAsync`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `AddTaskListRefresher.RefreshAsync`; контракт `contracts/add-chat-cleanup.md` §1/§3/§5.

### Implementation for User Story 3

- [X] T011 [US3] `AddTaskListRefresher` — новый файл `src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskListRefresher.cs`: `RefreshAsync(TelegramUserId, CancellationToken)` — `GetLatestAsync`; в `TodoistTaskAccess.ExecuteAsync` сверить `view.TodoistAccountId` с токеном и `TaskListLoader.LoadAsync`; ошибка → выход; пусто → `RenderNotice(EmptyInProject)` + edit + `RemoveAsync`; иначе `newView` (обновлённые `Items`/проект, `PageIndex` клампится, `CreatedAtUtc = now`) → `Render` → `TryEditRichMessageAsync(тот же MessageId)` → `SaveAsync`; ошибка edit → `TryDeleteMessageAsync` + `SendRichMessageAsync` + `SaveAsync(newView { MessageId = sent.MessageId })`. `AddCommandHandler` в `src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs`: удалять сообщение с командой (по `context.MessageId`, best-effort) во всех ветках и вызывать `RefreshAsync` после успешного создания. Обновить `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs` (создать `AddTaskListRefresher`, обновить конструктор `AddHandler`, добавить `Context(string? text, long? messageId = null)`, стаб `TryDeleteMessageAsync`). (Depends T002, T003, T004, T010.) Цитаты `data-model.md` `AddTaskListRefresher.RefreshAsync`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListSnapshot.Items`, `TaskManagementOptions.PageSize`; research R-06; контракт §1/§3.
- [X] T012 [US3] `Application/DependencyInjection` в `src/TodoistBot.Application/DependencyInjection.cs`: зарегистрировать `AddTaskListRefresher` (`AddScoped`); `AddCommandHandler` уже зарегистрирован как `ICommandHandler`. (Depends T011.) Контракт §3; research R-06.
- [X] T013 [US3] Integration `TaskCreateTests` в `tests/TodoistBot.IntegrationTests/TaskCreateTests.cs` (+ `tests/TodoistBot.IntegrationTests/Infrastructure/IntegrationTestBase.cs` при необходимости передать `MessageId`): `/tasks` (WireMock отдаёт задачи) → `/add` → сообщение с командой попало в `DeletedMessages`; открытый список отредактирован (тот же `MessageId`) и содержит новую задачу; нового сообщения-списка нет; при ошибке удаления `/add` всё равно создаёт задачу и подтверждает. (Depends T011, T012.) Цитаты `data-model.md` `TaskListView.MessageId`, `TaskListSnapshot.Items`.

- [X] T020 [US3] Уточнение (после ревью): `AddTaskListRefresher.RefreshAsync` возвращает `bool` (обновлён ли список); `AddCommandHandler` публикует подтверждение только если открытый список не обновлён (нет списка/ошибка), иначе — нет. Тесты `AddCommandHandlerTests`/`TaskCreateTests` дополнены. Цитаты `data-model.md` `AddTaskListRefresher.RefreshAsync`; spec FR-017; контракт `contracts/add-chat-cleanup.md` §1/§3/§5.

**Checkpoint**: US3 testable independently (очистка чата и обновление списка).

---

## Phase 6: User Story 4 - Устойчивость, справка и совместимость (Priority: P3)

**Goal**: Граничные случаи и изоляция новых правок корректны; `/help` и `/start` согласованы. (spec US4; FR-024, FR-025, FR-026, FR-027.)

**Independent Test**: граничные случаи (нет списка, истёкший снимок, ошибка/лимит/таймаут Todoist, неудачное удаление, длинные значения, чужой пользователь, fallback) → корректное RU-поведение; справка отражает новое поведение. quickstart T9–T10.

### Tests for User Story 4

- [X] T014 [P] [US4] Unit `HelpCommandHandlerTests`/`StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/`: тексты отражают, что `/add` убирает сообщение с командой и обновляет открытый список, а срок в `/tasks` показан компактно; RU. (Depends T015.)
- [X] T015 [P] [US4] `HelpMessages` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` и `StartMessages` в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: дополнить кратким упоминанием очистки команды и обновления списка после `/add` и компактного срока; прочие формулировки сохранить; RU; без секретов. (spec FR-027; research R-08.)
- [X] T016 [P] [US4] Isolation `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: `/add` обновляет/удаляет только список своего `TelegramUserId`; чужой снимок/сообщение недоступны; секретов нет. (Depends T011.) Цитаты `data-model.md` `ITaskListViewStore.GetLatestAsync`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`.

### User Story 5 (дополнение) - Авто-восстановление устаревшего списка (Priority: P2)

- [X] T021 [US5] `TaskListRefresher` — перенос `AddTaskListRefresher` из `Tasks/Add` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRefresher.cs`: методы `RefreshLatestAsync` (для `/add`), `RefreshAsync(view)` (сохраняет страницу, проверяет аккаунт) и `RebuildAsync(messageId)` (страница 0, без снимка); общее ядро «загрузить + отрисовать + edit того же сообщения; при неудаче — удалить и отправить свежий». Обновить `AddCommandHandler` (`RefreshLatestAsync`), `Application/DependencyInjection`, `TaskTestContext`. Цитаты `data-model.md` `TaskListRefresher.RefreshAsync`, `TaskListRefresher.RebuildAsync`, `TaskListView.MessageId`, `TaskListView.PageIndex`; контракт `contracts/stale-list-recovery.md` §2.
- [X] T022 [US5] Перестройка устаревшего списка при отсутствии снимка: `TasksRefreshCallbackHandler` и `TasksPageCallbackHandler` (`RebuildAsync`), `CompleteTaskCallbackHandler` (действие по `task id` из callback + `RebuildAsync`). Тесты `TasksRefreshCallbackHandlerTests`/`TasksPageCallbackHandlerTests`/`CompleteTaskCallbackHandlerTests`/`CallbackDispatcherTests`/`Tenancy/TaskIsolationTests` + интеграционные `TaskListTests`/`TaskIsolationTests`. Цитаты `data-model.md` `TaskListRefresher.RebuildAsync`; контракт `contracts/stale-list-recovery.md` §3/§4.

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Финальная консолидация

- [X] T017 [P] Documentation reconciliation (без правки прежних фич): `README.md` отражает компактный срок, кнопки в один ряд и очистку чата после `/add`; подтвердить, что `plan.md`, `research.md`, `data-model.md`, `contracts/*`, spec FR-028 фиксируют переопределение стиля срока (было `<i>`), раскладки кнопок и поведения `/add`; поправок конституции нет; новых пакетов/миграций нет.
- [X] T018 [P] Full `dotnet test -c Release` (unit + integration при `RUN_INTEGRATION_TESTS=1`); analyzers/nullable без предупреждений; скан на секреты; подтвердить отсутствие изменений вне `Application/{Abstractions,Commands,Routing,DependencyInjection.cs,Todoist/Tasks}`, `Bot/{Messaging,Polling}`, `Infrastructure/Caching`, tests, specs/010. (Depends all.)
- [ ] T019 Run quickstart validation `specs/010-tasks-ux-polish/quickstart.md` сценарии T1–T10 на живом боте; проверить, что каждый constrained `data-model.md`-field имеет цитату; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T018.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует US3; US1/US2 не блокированы.
- **User Stories (Phase 3+)**: US1 ∥ US2 (разные файлы) — после Setup; US3 — после Foundational; US4 — после US1–US3.
- **Polish (Phase 7)**: после всех историй.

### Concrete blocking

- T002 → T011 (US3); T003 → T011; T004 → T011.
- T005 → T006 (US1).
- T007 → T008 (US2).
- T009/T010 → T011 → T012 → T013 (US3).
- T011 → T014/T016 (US4); T015 → T014.
- `AddCommandHandler.cs` + `TaskTestContext.cs`: T011 — **последовательно** (одна задача, чтобы сборка осталась зелёной).
- `ITelegramMessageSender.cs` + `TelegramMessageSender.cs` + `RecordingTelegramMessageSender.cs`: T002 — последовательно внутри задачи.

### Parallel Opportunities

- Phase 1: T001.
- Phase 2: T002 ∥ T003 ∥ T004 (разные файлы; T003 и T004 не пересекаются).
- US1 ∥ US2: T005 ∥ T006(после T005) ∥ T007 ∥ T008 — файлы `RichMessageHtmlBuilder*.cs` и `TaskListRenderer*.cs` независимы, US1 и US2 можно вести параллельно.
- US3: T009 ∥ T010 (разные файлы); T011 после T002–T004; T012 после T011; T013 после T011/T012.
- US4: T014 ∥ T015 ∥ T016 (разные файлы).
- Polish: T017 ∥ T018; T019 после T018.

---

## Parallel Example: User Story 1 / User Story 2

```bash
# Разные файлы, независимые истории:
Task: "Unit <sub> для срока в tests/TodoistBot.UnitTests/Tasks/RichMessageHtmlBuilderTests.cs"
Task: "Маппинг TelegramRichMuted → <sub> в src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs"
Task: "Unit один ряд кнопок в tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs"
Task: "Один ряд кнопок в src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs"
```

## Parallel Example: User Story 3

```bash
# Разные файлы:
Task: "Unit GetLatestAsync в tests/TodoistBot.UnitTests/Tasks/MemoryTaskListViewStoreTests.cs"
Task: "AddTaskListRefresher в src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskListRefresher.cs"
Task: "Unit удаления/обновления в tests/TodoistBot.UnitTests/Tasks/AddCommandHandlerTests.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 Setup → 2. Phase 3 US1 (компактный срок) — 3. **STOP and VALIDATE**: quickstart T1.

### Incremental Delivery

1. Setup → foundation ready
2. +US1 (компактный срок) → test → demo (MVP)
3. +US2 (кнопки в один ряд) → test → demo
4. +Foundational → +US3 (очистка `/add` и обновление списка) → test → demo
5. +US4 (устойчивость/справка/isolation) → test → demo
6. +Polish (README, full test, quickstart)

### Suggested MVP scope

US1 (компактный срок) — самый маленький независимый инкремент; US2 и US3 — тоже P1 (прямые запросы пользователя) и покрывают исходный запрос целиком.

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T019); no unresolved references. No new persisted constrained fields introduced; nothing new stored in DB.

- `CommandContext.MessageId`
- `ITaskListViewStore.GetLatestAsync`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListItem.Depth`
- `TelegramRichMuted`, `TelegramRichText`, `TelegramRichBold`, `TelegramRichAction`, `TelegramRichButtonRow`
- `TaskListSnapshot.Items`, `TaskListSnapshot.ProjectFilterId`, `TaskListSnapshot.ProjectName`, `TaskListSnapshot.IsInbox`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`
- `RenderedTaskList.Message`, `RenderedTaskList.Fallback`
- `TaskListRefresher.RefreshAsync`, `TaskListRefresher.RebuildAsync`, `TaskListRefresher.RefreshLatestAsync`

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Каждая история завершается самостоятельно проверяемым инкрементом (quickstart)
- Проверить, что тесты падают до реализации; коммит после задачи/логической группы
- Не менять Domain, `TaskProjectFilter`, `CompleteTaskCallbackHandler`, `TaskCallbackData`, `TaskManagementOptions.PageSize` (20), прежние спецификации
- Избегать: расплывчатых задач, конфликтов по одному файлу (`AddCommandHandler.cs`+`TaskTestContext.cs`, `ITelegramMessageSender.cs`+`TelegramMessageSender.cs`+`RecordingTelegramMessageSender.cs` — последовательно), кросс-стори зависимостей, ломающих независимость
