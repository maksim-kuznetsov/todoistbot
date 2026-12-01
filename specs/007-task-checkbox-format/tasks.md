# Tasks: Строка задачи — чекбокс вместо эмодзи, приоритет жирным

**Input**: Design documents from `/specs/007-task-checkbox-format/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE) требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4; приоритеты P1→P3 из spec.md). US1–US3 правят общий файл `TaskListRenderer` **последовательно** (не параллельно); US4 — устойчивость/compatibility.

**Canonical constraints**: Все ограничения полей — в [data-model.md](data-model.md); формат строки/чекбокса — [contracts/task-row-checkbox.md](contracts/task-row-checkbox.md); модель rich-сообщения — [contracts/telegram-rich-message.md](contracts/telegram-rich-message.md); решения — [research.md](research.md). Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/пакетов нет**; **меняется только представление строки и добавляется возврат** (spec FR-018); прежние спецификации/конституция не редактируются.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,Complete,List}/`; абстракции `src/TodoistBot.Application/Abstractions/`; Bot-транспорт `src/TodoistBot.Bot/Messaging/`; HTTP-клиент Todoist `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,Routing,Tenancy}/`, `tests/TodoistBot.IntegrationTests/` + `Infrastructure/`.
- **Никаких** новых проектов, пакетов, миграций, команд/`BotCommands`; `TaskCallbackData.More` не меняется.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и подтвердить существующие точки расширения; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить основания фичи 006: `TelegramRichMessage`/`RenderedTaskList`, `TaskListView`/`TaskListItem`, `TaskCallbackData`, `ITelegramMessageSender`/`TelegramMessageSender`, `CompleteTaskCallbackHandler`, `ITodoistApiClient`/`TodoistApiClient`, `TaskManagementOptions`. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListView.Items`, `TaskManagementOptions.PageSize`. (spec FR-009…FR-014.)

**Checkpoint**: Baseline green; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Полужирный инлайн в нейтральной модели и его HTML-рендеринг — общий контракт для US1.

**⚠️ CRITICAL**: US1 не начинать до завершения этой фазы

- [X] T002 [P] Добавить `TelegramRichBold(string Text) : ITelegramRichInline` в `src/TodoistBot.Application/Abstractions/TelegramRichMessage.cs`; модель **не** содержит HTML/типов `Telegram.Bot` (принцип I). Цитаты `data-model.md` `TelegramRichBold`, `ITelegramRichInline`, `TelegramRichParagraph`; контракт `contracts/telegram-rich-message.md` §1.
- [X] T003 [P] `RichMessageHtmlBuilder` в `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs`: рендерить `TelegramRichBold` как `<b>` + экранированный текст + `</b>`; экранирование `&`,`<`,`>` и `"` в атрибутах не менять. (Depends T002.) Цитаты `data-model.md` `TelegramRichBold`, `TelegramRichText`; контракт §1.
- [X] T004 [P] Unit `RichMessageHtmlBuilderTests` в `tests/TodoistBot.UnitTests/Tasks/RichMessageHtmlBuilderTests.cs`: `<b>…</b>` для `TelegramRichBold`; экранирование внутри жирного (`<b>&lt;…&gt;&amp;…</b>`); отсутствие `style=` у `Default`; без секретов. Цитаты `data-model.md` `TelegramRichBold`, `TelegramRichAction`, `TelegramRichButtonRow`, `TelegramButtonStyle`; контракт §1–§3.

**Checkpoint**: Foundational ready — US1 can begin

---

## Phase 3: User Story 1 - Приоритет жирным вместо эмодзи (Priority: P1) 🎯 MVP (часть)

**Goal**: Строка без номера и эмодзи приоритета; `P1`/`P2` — жирным, `P3`/`P4` — обычным; срок — как MVP 3. (spec US1; FR-001…FR-004.)

**Independent Test**: `/tasks` с задачами `P1`–`P4` → номер/эмодзи отсутствуют; `P1`/`P2` жирные. quickstart S1/S2. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T005 [P] [US1] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: `MapAndSort` → `TaskListItem.IsBold` = true для API `priority` 4/3 и false для 2/1; `Render` даёт `TelegramRichBold`, покрывающий `«<название> · <срок>»` для высокого приоритета, и `TelegramRichText` для обычного; строка без номера/эмодзи. Цитаты `data-model.md` `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.Title`, `TaskListItem.DueText`; контракт §1.2.
- [X] T006 [P] [US1] Обновить `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs`: `Item(...)` больше не выводит `PriorityEmojiFor`, добавляет `IsBold = prioritySortKey <= 2`. Цитаты `data-model.md` `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`.
- [X] T007 [US1] Integration `TaskListTests` в `tests/TodoistBot.IntegrationTests/TaskListTests.cs`: `/tasks` не выводит номер/эмодзи, срок присутствует, жирный для высокого приоритета. (Depends T005/T011.) Цитаты `data-model.md` `TaskListItem.IsBold`, `TaskListItem.DueText`.

### Implementation for User Story 1

- [X] T008 [US1] `TaskListView.TaskListItem` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: заменить `string PriorityEmoji` на `bool IsBold`; остальные поля не менять. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListView.Items`.
- [X] T009 [US1] `TaskListRenderer.MapAndSort` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: заменить `PriorityEmoji(key)` на `IsHighPriority(key) => key <= 2`; `Candidate.IsBold`; порядок `CompareCandidates` не менять. (Depends T008.) Цитаты `data-model.md` `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`; контракт §1.4.
- [X] T010 [US1] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: строка `«<название> · <срок>»` без номера; `TelegramRichBold(line)` для `IsBold`, иначе `TelegramRichText(line)`; заголовок/обрезка (`MaxTitleLength`) без изменений. (Depends T009.) Цитаты `data-model.md` `TaskListItem.Title`, `TaskListItem.DueText`, `TelegramRichBold`, `RenderedTaskList.Message`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.PageSize`; контракт §1.1/§1.2.
- [X] T011 [US1] Повторный прогон `TaskListRendererTests` — жирный/обычный приоритет и формат строки. (Depends T010.) Цитаты `data-model.md` `TaskListItem.IsBold`, `TaskListItem.Title`.

**Checkpoint**: US1 testable independently (формат строки + жирный приоритет).

---

## Phase 4: User Story 2 - Чекбокс завершает задачу (Priority: P1)

**Goal**: Действие завершения — инлайн-чекбокс `⬜` в строке; нажатие завершает именно эту задачу; строка перерисовывается в `☑️`. (spec US2; FR-005, FR-007, FR-008.)

**Independent Test**: `/tasks` → у каждой активной задачи `⬜` (без «Выполнить N»); нажатие завершает нужную. quickstart S3. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T012 [P] [US2] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: у активной задачи ровно одно инлайн-действие `⬜` с `TaskCallbackData.BuildDone(TaskId)`; отсутствие нумерованных кнопок; fallback-подпись `⬜ <название>`. Цитаты `data-model.md` `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `RenderedTaskList.Fallback`, `TaskListItem.TaskId`; контракт §2.
- [X] T013 [US2] Integration `TaskCompletionTests` в `tests/TodoistBot.IntegrationTests/TaskCompletionTests.cs`: нажатие `⬜` → `POST /api/v1/tasks/{id}/close` ровно один раз; сообщение обновляется; повторное нажатие безопасно. (Depends T010/T014.) Цитаты `data-model.md` `TelegramRichAction.CallbackData`, `TaskListItem.IsCompleted`, `TaskListView.MessageId`.

### Implementation for User Story 2

- [X] T014 [US2] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: для активной задачи — инлайн `TelegramRichAction("⬜", TaskCallbackData.BuildDone(TaskId), Link)` в начале строки; fallback-кнопка `⬜ <Truncate(title)>` (`FallbackButtonTitleLimit`). (Depends T010.) Цитаты `data-model.md` `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `RenderedTaskList.Fallback`, `TelegramButtonStyle`, `TaskListItem.IsCompleted`; контракт §2/§4.

**Checkpoint**: US2 testable independently (завершение чекбоксом).

---

## Phase 5: User Story 3 - Снятие галочки возвращает задачу (Priority: P1)

**Goal**: Завершённая (в снимке) задача — `☑️`; нажатие возвращает в активные (`reopen`), строка снова `⬜`; обе операции в одном обработчике; ошибки — RU. (spec US3; FR-005…FR-008, FR-014.)

**Independent Test**: завершить, затем нажать `☑️` → `POST /reopen`; повторно безопасно; 404 не меняет состояние. quickstart S4. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T015 [P] [US3] Unit `TaskCallbackDataTests` в `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs`: `BuildReopen`/`TryParseReopen` round-trip, ≤ 64 байт, взаимно исключены с `done`, отклонение некорректных. Цитаты `data-model.md` `TelegramRichAction.CallbackData`; контракт §2.
- [X] T016 [P] [US3] Unit `CompleteTaskCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/CompleteTaskCallbackHandlerTests.cs`: `reopen` успех (вызов `ReopenTaskAsync`, `IsCompleted=false`, `Reopened`); «уже активна» без вызова Todoist; 404 → `TaskNotFound`, состояние не меняется; 429 → RU, состояние не меняется; `done` не вызывает `ReopenTaskAsync`. Цитаты `data-model.md` `TaskListItem.IsCompleted`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`; контракт §4.
- [X] T017 [US3] Integration `TaskCompletionTests` в `tests/TodoistBot.IntegrationTests/TaskCompletionTests.cs`: завершение `⬜` → `☑️` → возврат (`POST /reopen`) ровно один раз; сообщение обновляется. (Depends T018/T019.) Цитаты `data-model.md` `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`.
- [X] T018 [P] [US3] Unit `CallbackDispatcherTests` в `tests/TodoistBot.UnitTests/Routing/CallbackDispatcherTests.cs`: `td:tasks:reopen:<id>` маршрутизируется в `CompleteTaskCallbackHandler`. Цитаты `data-model.md` `TelegramRichAction.CallbackData`.

### Implementation for User Story 3

- [X] T019 [US3] `TaskCallbackData` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskCallbackData.cs`: добавить `ReopenPrefix = "td:tasks:reopen:"`, `BuildReopen`, `TryParseReopen` через общий `Build`/`TryParse` (валидация `taskId` и лимит 64 байта — общие). Цитаты `data-model.md` `TelegramRichAction.CallbackData`; контракт §2.
- [X] T020 [US3] `TaskErrors` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskErrors.cs`: добавить `ReopenFailed` (`tasks.reopen_failed`) и `ReopenUncertain` (`tasks.reopen_uncertain`) с RU-сообщениями. Цитата `data-model.md` §6; контракт §4.
- [X] T021 [US3] `ITodoistApiClient` + `TodoistApiClient` в `src/TodoistBot.Application/Abstractions/ITodoistApiClient.cs` и `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`: добавить `ReopenTaskAsync`; вынести общий `ChangeTaskStateAsync(action, badRequestError, uncertainError, logAction)` для `/close` и `/reopen` (404 → `TaskNotFound`, 400 → `*Failed`, прочее → `*Uncertain`, 401/403/429 — общие). (Depends T020.) Цитаты `data-model.md` §6; контракт §4.
- [X] T022 [US3] `CompleteTaskCallbackHandler` в `src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs`: `CanHandle` принимает `done` и `reopen`; парсинг даёт `targetCompleted`; вызов `CloseAsync`/`ReopenAsync`; `MapError(error, completed)`; 404 при завершении → пометка `IsCompleted=true` (как MVP 3); 404 при возврате → состояние не меняется. `CompleteTaskMessages` + `Reopened`/`AlreadyActive`/`ReopenFallback`. (Depends T021/T024.) Цитаты `data-model.md` `TaskListItem.IsCompleted`, `TaskListView.MessageId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `RenderedTaskList.Message`; контракт §2/§4.
- [X] T023 [US3] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: для завершённой (в снимке) — инлайн `TelegramRichAction("☑️", TaskCallbackData.BuildReopen(TaskId), Link)`; fallback-кнопка `☑️ <Truncate(title)>`. (Depends T019/T014.) Цитаты `data-model.md` `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TaskListItem.IsCompleted`, `RenderedTaskList.Fallback`; контракт §2/§4.
- [X] T024 [P] [US3] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: завершённая задача → `☑️` с `TaskCallbackData.BuildReopen(TaskId)`, отсутствие `done` для неё; активная → `⬜`. Цитаты `data-model.md` `TaskListItem.IsCompleted`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`.

**Checkpoint**: US3 testable independently (возврат задачи).

---

## Phase 6: User Story 4 - Устойчивость, fallback и справка (Priority: P3)

**Goal**: Формат не ломает пусто/ошибки/изоляцию/пагинацию; fallback сохраняет завершение и возврат; `/help`,`/start` согласованы. (spec US4; FR-013, FR-016, FR-017.)

**Independent Test**: набор отказов/границ (пусто, длинные значения, нет привязки, ошибка/лимит/таймаут Todoist, чужой пользователь, fallback) → корректное RU-поведение; справка отражает формат. quickstart S7–S9.

### Tests for User Story 4

- [X] T025 [P] [US4] Unit isolation/edge `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.UnitTests/Tasks/CompleteTaskCallbackHandlerTests.cs`: нельзя завершить/вернуть чужое (`NotInView`) и по чужому `MessageId`; длинное название обрезается; пустой список → сообщение об отсутствии. Цитаты `data-model.md` `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListItem.Title`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.ViewLifetimeMinutes`.
- [X] T026 [US4] Integration `TaskIsolationTests` в `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: кнопка-чекбокс чужого пользователя не завершает/не возвращает чужую задачу. (Depends T014/T023.) Цитаты `data-model.md` `TelegramRichAction.CallbackData`, `TaskListView.OwnerTelegramUserId`.

### Implementation for User Story 4

- [X] T027 [P] [US4] `HelpMessages` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` и `StartMessages` в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: описать чекбокс `⬜/☑️` (завершить/вернуть) и жирный приоритет; RU; без секретов. (spec FR-017.)
- [X] T028 [P] [US4] Unit `HelpCommandHandlerTests`/`StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/`: тексты отражают чекбокс и жирный приоритет; RU. (Depends T027.)
- [X] T029 [P] [US4] Тест-двойники `tests/TodoistBot.IntegrationTests/Infrastructure/RecordingTelegramMessageSender.cs`: `Flatten` учитывает `TelegramRichBold` (иначе жирное название не попадает в проверяемый текст). Цитата `data-model.md` `TelegramRichBold`.

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Финальная консолидация

- [X] T030 [P] Documentation reconciliation (без правки прежних фич): `README.md` отражает новый формат `/tasks` (чекбокс, жирный приоритет); подтвердить, что `plan.md`, `research.md`, `data-model.md`, `contracts/*`, spec FR-018 фиксируют переопределение фичи 006 FR-004/FR-005/FR-010/FR-011; поправок конституции нет; новых пакетов/миграций нет.
- [X] T031 [P] Full `dotnet test -c Release` (unit + integration при `RUN_INTEGRATION_TESTS=1`); analyzers/nullable без предупреждений; скан на секреты; подтвердить отсутствие изменений вне `Application/{Abstractions,Todoist/Tasks,Commands}`, `Infrastructure/Todoist/TodoistApiClient.cs`, `Bot/Messaging`, tests, specs/007. (Depends all.)
- [ ] T032 Run quickstart validation `specs/007-task-checkbox-format/quickstart.md` сценарии S1–S9 на живом боте; проверить, что каждый constrained `data-model.md`-field имеет цитату; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T031.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует US1.
- **User Stories (Phase 3+)**: US1→US2→US3 последовательно (общий `TaskListRenderer`, разные аспекты; не параллелить); US4 — после US1–US3.
- **Polish (Phase 7)**: после всех историй.

### Concrete blocking

- T002 → T003 → T010; T002 → T004.
- T008 → T009 → T010 → T014 → T023.
- T019 → T023 → T017; T020 → T021 → T022 → T016/T017.
- T014/T023 → T026.
- US1–US3 правки `TaskListRenderer` — строго последовательно (T010 → T014 → T023).

### Parallel Opportunities

- Phase 2: T002 ∥ T004 (разные файлы); T003 после T002.
- US3: T015 ∥ T016 ∥ T018; T020 → T021.
- Polish: T030 ∥ T031; T032 после T031.
- Разные истории — разными людьми **нельзя** параллелить из-за общего `TaskListRenderer`.

---

## Implementation Strategy

### MVP First

1. Phase 1 Setup → 2. Phase 2 Foundational (жирный) → 3. Phase 3 US1 (формат + жирный) — уже полезный формат; 4. Phase 4 US2 (`⬜`) + Phase 5 US3 (`☑️`/reopen) завершают чекбокс; 5. **STOP and VALIDATE** quickstart S1–S9.

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. +US1 (формат + жирный) → test → demo
3. +US2 (завершение `⬜`) → test → demo
4. +US3 (возврат `☑️`) → test → demo
5. +US4 (устойчивость/fallback/справка) → test → demo
6. +Polish (README, full test, quickstart)

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T032); no unresolved references. No new constrained fields introduced; nothing new persisted.

- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TelegramRichMessage`, `TelegramRichParagraph`, `ITelegramRichInline`, `TelegramRichText`, `TelegramRichBold`, `TelegramRichAction`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TelegramRichButtonRow`, `TelegramRichButton`, `TelegramRichButton.CallbackData`, `TelegramButtonStyle`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.ViewLifetimeMinutes`
- `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistTask.AddedAt`
- `TaskCallbackData.More`/`BuildDone`/`BuildReopen`, `TaskErrors.ReopenFailed`, `TaskErrors.ReopenUncertain`, `Result`
