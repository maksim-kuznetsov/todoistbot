# Tasks: Кнопка «Добавить» в списке задач и добавление задачи в том же сообщении

**Input**: Design documents from `/specs/011-tasks-add-button/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE) требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4; приоритеты P1→P3 из spec.md). **Общие файлы (правки последовательны, не параллельны):**
- `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs` — T007 (US1, кнопка в ряду + пустое состояние);
- `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs` — T011 (US1, пустой список с кнопками);
- `src/TodoistBot.Application/Routing/CallbackDispatcher.cs` + `src/TodoistBot.Application/DependencyInjection.cs` — T010 (US1) и T016 (US2) — правки одного файла `DependencyInjection.cs` последовательны;
- `src/TodoistBot.Application/Routing/DialogStateGuard.cs` — T014 (US2);
- `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs` — T017 (US2, чтобы сборка осталась зелёной после смены конструкторов);
- `tests/TodoistBot.UnitTests/Routing/DialogStateGuardTests.cs` — T012 (US2).

**Canonical constraints**: Все ограничения полей/сервисов — в [data-model.md](data-model.md); кнопка/ряд/попап — [contracts/tasks-add-button.md](contracts/tasks-add-button.md); поток добавления и FSM — [contracts/add-from-list.md](contracts/add-from-list.md); решения — [research.md](research.md). Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/endpoint-ов/пакетов нет**; `DialogState.AwaitingTaskText` уже существует; `PageSize` = 20; прежние спецификации/конституция не редактируются; Domain не меняется.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,List,Add,Complete}/`; абстракции `src/TodoistBot.Application/Abstractions/`; маршрутизация `src/TodoistBot.Application/Routing/`; DI `src/TodoistBot.Application/DependencyInjection.cs`; тексты команд `src/TodoistBot.Application/Commands/`; Bot-транспорт `src/TodoistBot.Bot/Messaging/`; кэш `src/TodoistBot.Infrastructure/Caching/`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,Routing,Tenancy}/`, `tests/TodoistBot.IntegrationTests/`.
- **Никаких** новых проектов, пакетов, миграций, команд/`BotCommands`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и подтвердить существующие точки расширения; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить точки расширения: `TaskListRenderer.Render`/`RenderNotice`, `TaskCallbackData`, `CallbackDispatcher`, `DialogStateGuard`/`DialogStateGuardMessages`, `TaskListRefresher.{RefreshLatestAsync,RebuildAsync}`, `TaskListLoader`, `TodoistTaskAccess`, `AddCommandHandler`, `ProjectSelectionService`, `TaskContentValidator`, `User`/`DialogState.AwaitingTaskText`/`IUserRepository`, `ITelegramMessageSender.{AnswerCallbackAsync,TryDeleteMessageAsync}`, `Application/DependencyInjection.cs`, `Infrastructure/DependencyInjection.cs`, `HelpMessages`/`StartMessages`, `TaskTestContext`/`FakeTaskListViewStore`, `RecordingTelegramMessageSender`/`IntegrationTestBase`. Цитаты `data-model.md` `DialogState.AwaitingTaskText`, `TaskCallbackData.Add`, `ITaskAddTargetStore.SetAsync`; research R-01…R-12; spec FR-001…FR-031.

**Checkpoint**: Baseline green; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Общие низкоуровневые элементы, нужные нескольким историям (callback-данные, хранилище целевого сообщения, тексты).

**⚠️ CRITICAL**: US1/US2/US3 не начинать до завершения этой фазы

- [X] T002 [P] `TaskCallbackData` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskCallbackData.cs`: добавить `public const string Add = "td:tasks:add"` и `public static bool IsAdd(string data) => string.Equals(data, Add, StringComparison.Ordinal)`; прочие маркеры не менять. Цитаты `data-model.md` `TaskCallbackData.Add`; контракт `contracts/tasks-add-button.md` §3; research R-01. (Блокирует US1, US2.)
- [X] T003 [P] `ITaskAddTargetStore` — новый файл `src/TodoistBot.Application/Todoist/Tasks/Common/ITaskAddTargetStore.cs`: `Task SetAsync(TelegramUserId, long messageId, CancellationToken)`, `Task<long?> TakeAsync(TelegramUserId, CancellationToken)` (получить и очистить), `Task ClearAsync(TelegramUserId, CancellationToken)`. Реализовать `src/TodoistBot.Infrastructure/Caching/MemoryTaskAddTargetStore.cs` (`ConcurrentDictionary<long,long>`, singleton). Зарегистрировать в `src/TodoistBot.Infrastructure/DependencyInjection.cs` (`AddSingleton<ITaskAddTargetStore, MemoryTaskAddTargetStore>()`). Добавить `FakeTaskAddTargetStore` в `tests/TodoistBot.UnitTests/TestDoubles/TestDoubles.cs`. Цитаты `data-model.md` `ITaskAddTargetStore.SetAsync`, `ITaskAddTargetStore.TakeAsync`, `ITaskAddTargetStore.ClearAsync`; research R-05. (Блокирует US2.)
- [X] T004 [P] `AddMessages` в `src/TodoistBot.Application/Todoist/Tasks/Add/AddMessages.cs`: добавить `AddPrompt` (попап-подсказка: отправить текст задачи следующим сообщением; `/cancel` — отмена), `AddCancelled` (отмена добавления, список не изменён), тексты пустого/слишком длинного текста (или переиспользование `TaskErrors.EmptyContent`/`ContentTooLong`); RU, без секретов. Цитаты `data-model.md` §8; контракт `contracts/add-from-list.md` §1/§6; research R-10. (Блокирует US1, US2, US3.)

**Checkpoint**: Callback-данные, target-store и тексты готовы — US1/US2/US3 can begin.

---

## Phase 3: User Story 1 - Кнопка «➕ Добавить» рядом с «🔄 Обновить» (Priority: P1) 🎯 MVP

**Goal**: В ряду управления `/tasks` появляется кнопка «➕ Добавить» (rich, fallback, пустое состояние); нажатие показывает попап-подсказку и переводит пользователя в режим добавления (состояние + target), не создавая нового сообщения-списка. (spec US1; FR-001…FR-004, FR-014.)

**Independent Test**: rich/fallback — в ряду есть `[➕ Добавить]` рядом с `[🔄 Обновить]` (первая/средняя/последняя/одна страница; пустое состояние); нажатие → `User.State = AwaitingTaskText`, target = `MessageId`, попап-подсказка; без привязки — попап-ошибка без активации режима. quickstart T1–T2. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T005 [P] [US1] Unit `TaskCallbackDataTests` в `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs`: `Add == "td:tasks:add"`; `IsAdd` истинно только для `td:tasks:add`; нет ложных срабатываний с `done/reopen/page/refresh/more`. Цитаты `data-model.md` `TaskCallbackData.Add`; контракт `contracts/tasks-add-button.md` §3.
- [X] T006 [P] [US1] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: rich — ряд `[‹ Назад] [Показать ещё] [🔄 Обновить] [➕ Добавить]` (первая/средняя/последняя/одна страница); fallback — та же одна строка; `RenderNotice` (пустое состояние) содержит `[➕ Добавить] [🔄 Обновить]`; callback-данные без изменений. Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TelegramRichButtonRow`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; контракт `contracts/tasks-add-button.md` §1/§2/§5.
- [X] T007 [P] [US1] Unit `TasksAddCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/TasksAddCallbackHandlerTests.cs`: активная привязка → `User.State = AwaitingTaskText`, `ITaskAddTargetStore.SetAsync` с `MessageId`, `AnswerCallbackAsync` с подсказкой; привязка отсутствует/`Invalid` → попап RU-ошибки, состояние и target не меняются; `callback.MessageId` отсутствует → RU-сообщение «список устарел». Цитаты `data-model.md` `DialogState.AwaitingTaskText`, `ITaskAddTargetStore.SetAsync`, `User.State`; контракт `contracts/tasks-add-button.md` §4; research R-08.

### Implementation for User Story 1

- [X] T008 [US1] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: добавить в `controlButtons` кнопку `[➕ Добавить]` (`TaskCallbackData.Add`) **после** «🔄 Обновить»; та же кнопка в единственной строке управления fallback. `RenderNotice`: добавить кнопки `[➕ Добавить] [🔄 Обновить]`. Строки кнопок-задач и навигации не менять. (Depends T002, T006.) Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TelegramRichButtonRow`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; research R-01; контракт §1/§2.
- [X] T009 [US1] `TasksAddCallbackHandler` — новый файл `src/TodoistBot.Application/Todoist/Tasks/Add/TasksAddCallbackHandler.cs`: `CanHandle(data) => TaskCallbackData.IsAdd(data)`; `HandleAsync`: нет `MessageId` → `AnswerCallbackAsync(ViewExpired)`; привязка отсутствует/`Invalid` → `AnswerCallbackAsync(NotLinked/RelinkRequired)`, режим не активируется; иначе `User.State = AwaitingTaskText` + `SaveChangesAsync`, `ITaskAddTargetStore.SetAsync(userId, MessageId)`, `AnswerCallbackAsync(AddMessages.AddPrompt)`. (Depends T002, T003, T004, T007.) Цитаты `data-model.md` `DialogState.AwaitingTaskText`, `ITaskAddTargetStore.SetAsync`, `User.State`; research R-02/R-03/R-08; контракт §4.
- [X] T010 [US1] `CallbackDispatcher` в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`: добавить `TasksAddCallbackHandler` в конструктор и ветку `if (TasksAddCallbackHandler.CanHandle(callback.Data))`. `Application/DependencyInjection` в `src/TodoistBot.Application/DependencyInjection.cs`: зарегистрировать `TasksAddCallbackHandler` (`AddScoped`). (Depends T009.) Контракт §3; research R-01.
- [X] T011 [US1] `TasksCommandHandler` в `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`: ветку пустого списка заменить на сообщение с кнопками `[➕ Добавить] [🔄 Обновить]` (`SendTextWithCallbackButtonsAsync`), сохранив текст `TasksMessages.EmptyInProject`. (Depends T002, T008.) Цитаты `data-model.md` §7; research R-09; контракт §2.

**Checkpoint**: US1 testable independently (кнопка + вход в режим добавления с попапом).

---

## Phase 4: User Story 2 - Задача добавляется и появляется в том же сообщении (Priority: P1)

**Goal**: Следующее текстовое сообщение создаёт задачу в эффективном проекте, удаляет сообщение с текстом (best-effort) и обновляет **то же** сообщение списка; при устаревшем снимке — свежий список в том же месте; без открытого списка — подтверждение; режим сохраняется (Q2: B). (spec US2; FR-005…FR-013, FR-018…FR-022.)

**Independent Test**: `/tasks` → «➕ Добавить» → текст → задача в том же сообщении, текст удалён, число сообщений не растёт; устаревший снимок → `RebuildAsync(target)`; нет списка → подтверждение; `/cancel` и другая команда сбрасывают режим. quickstart T3–T6. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T012 [P] [US2] Unit `DialogStateGuardTests` в `tests/TodoistBot.UnitTests/Routing/DialogStateGuardTests.cs`: `AwaitingTaskText` + обычный текст → делегирование в `AddTaskFromListService`, состояние сохраняется; + `/cancel` → сброс `None`, очистка target, RU-сообщение; + другая команда → сброс `None`, очистка target, `null`. Обновить конструктор guard под новую зависимость. Цитаты `data-model.md` `DialogState.AwaitingTaskText`, `User.State`, `ITaskAddTargetStore.ClearAsync`; контракт `contracts/add-from-list.md` §2; research R-04.
- [X] T013 [P] [US2] Unit `AddTaskFromListServiceTests` в `tests/TodoistBot.UnitTests/Tasks/AddTaskFromListServiceTests.cs`: успех → создание в проекте, `TryDeleteMessageAsync(context.MessageId)`, `RefreshLatestAsync` (in-place, без нового сообщения); устаревший снимок → `RebuildAsync(target)`; нет списка → подтверждение; пустой/длинный текст → RU, режим сохранён; ошибка проекта/создания → RU, список не тронут; `FailSave`/ошибка edit → замена без дублей; режим сохраняется (Q2: B). Цитаты `data-model.md` `ITaskAddTargetStore.TakeAsync`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.Items`, `TaskListSnapshot.Items`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxContentLength`; контракт `contracts/add-from-list.md` §1/§4/§5/§6; research R-06/R-07.

### Implementation for User Story 2

- [X] T014 [US2] `DialogStateGuard` в `src/TodoistBot.Application/Routing/DialogStateGuard.cs`: добавить ветку `DialogState.AwaitingTaskText => HandleAwaitingTaskTextAsync(...)`: `/cancel` → `ITaskAddTargetStore.ClearAsync` + `ResetStateAsync` + RU-сообщение; другая команда → `ClearAsync` + `ResetStateAsync` + `null`; обычный текст → `AddTaskFromListService.HandleAsync(context, ct)`. Тексты — в `src/TodoistBot.Application/Routing/DialogStateGuardMessages.cs` или `AddMessages`. (Depends T004, T012.) Цитаты `data-model.md` `DialogState.AwaitingTaskText`, `User.State`, `ITaskAddTargetStore.ClearAsync`; research R-04; контракт §2.
- [X] T015 [US2] `AddTaskFromListService` — новый файл `src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs`: валидация текста; `ProjectSelectionService.ResolveTargetForCreateAsync`; создание задачи (`TodoistTaskAccess.ExecuteAsync` + `ITodoistApiClient.CreateTaskAsync`); `TryDeleteMessageAsync(context.MessageId)` (best-effort); `TaskListRefresher.RefreshLatestAsync`, при `false` и `target = ITaskAddTargetStore.TakeAsync` → `RebuildAsync(target)`; если список не обновлён → подтверждение (как `/add`); режим сохраняется. (Depends T003, T004, T013.) Цитаты `data-model.md` `ITaskAddTargetStore.TakeAsync`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.Items`, `TaskListSnapshot.Items`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxContentLength`, `User.SelectedProjectId`; research R-06/R-07; контракт §1/§4/§5.
- [X] T016 [US2] `Application/DependencyInjection` в `src/TodoistBot.Application/DependencyInjection.cs`: зарегистрировать `AddTaskFromListService` (`AddScoped`); `DialogStateGuard` получает его как зависимость. (Depends T014, T015.) Контракт §1; research R-04/R-06.
- [X] T017 [US2] `TaskTestContext` в `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs`: добавить `FakeTaskAddTargetStore`, `AddTaskFromListService`, `TasksAddCallbackHandler`; обновить конструкторы `DialogStateGuard`/`CallbackDispatcher` (если используются); добавить `Context(string? text, long? messageId = null)` при необходимости. (Depends T009, T014, T015.) Держит сборку зелёной.
- [X] T018 [US2] Integration `TasksAddFromListTests` — новый файл `tests/TodoistBot.IntegrationTests/TasksAddFromListTests.cs` (+ `tests/TodoistBot.IntegrationTests/Infrastructure/RecordingTelegramMessageSender.cs` при необходимости фиксировать попапы/удаления): `/tasks` (WireMock отдаёт задачи) → «➕ Добавить» → текст → задача в том же сообщении (тот же `MessageId`), текст попал в `DeletedMessages`, нового сообщения-списка нет; ошибка удаления не ломает сценарий. (Depends T015, T016.) Цитаты `data-model.md` `TaskListView.MessageId`, `TaskListSnapshot.Items`.

**Checkpoint**: US2 testable independently (добавление в том же сообщении).

---

## Phase 5: User Story 3 - Попапы и понятная обратная связь (Priority: P2)

**Goal**: Нажатие «➕ Добавить», результат и ошибки сопровождаются попапами; попап не является единственным каналом — результат/ошибка видны в списке/тексте; fallback сохраняет работоспособность. (spec US3; FR-014…FR-017.)

**Independent Test**: нажатие → попап-подсказка; ошибки (нет привязки/недоступный проект/лимит/таймаут) → понятные RU-уведомления; при недоступности попапа результат виден в списке/тексте. quickstart T2, T8, T10. `dotnet test --filter ...US3`.

### Tests for User Story 3

- [X] T019 [P] [US3] Unit `TasksAddCallbackHandlerTests` (расширить) + `AddTaskFromListServiceTests` (расширить): попап-подсказка на нажатии; попап RU-ошибки при отсутствии/`Invalid` привязки; ошибки проекта/создания/лимита/таймаута → RU-сообщение (текст), список не теряется; при «недоступном попапе» результат/ошибка всё равно видны в списке/тексте. Цитаты `data-model.md` `DialogState.AwaitingTaskText`; контракт `contracts/tasks-add-button.md` §4; контракт `contracts/add-from-list.md` §6; research R-02/R-08.

### Implementation for User Story 3

- [X] T020 [US3] Уточнить обратную связь: в `src/TodoistBot.Application/Todoist/Tasks/Add/TasksAddCallbackHandler.cs` ошибки привязки/`MessageId` отдавать через `AnswerCallbackAsync` (попап); в `src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs` ошибки валидации/проекта/создания отдавать через `SendTextAsync` (RU), не полагаясь на попап; при необходимости дополнить `AddMessages`/`TaskErrors` маппингом. (Depends T009, T015, T019.) Контракт §4; research R-02/R-08.

**Checkpoint**: US3 testable independently (попапы и деградация).

---

## Phase 6: User Story 4 - Устойчивость, справка и совместимость (Priority: P3)

**Goal**: Граничные случаи и изоляция корректны; `/help` и `/start` согласованы; `/tasks` и `/add` не регрессировали. (spec US4; FR-023…FR-030.)

**Independent Test**: граничные случаи (пусто, одна страница, крайние страницы, истёкший снимок, ошибка/лимит/таймаут, отмена, повторное нажатие, длинный текст, чужой пользователь, fallback) → корректное RU-поведение; справка отражает новое поведение. quickstart T7–T10.

### Tests for User Story 4

- [X] T021 [P] [US4] Unit `HelpCommandHandlerTests`/`StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/`: тексты отражают возможность добавить задачу кнопкой «➕ Добавить» из списка (текст — следующим сообщением; `/cancel` — отмена); RU. (Depends T022.)
- [X] T022 [P] [US4] `HelpMessages` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` и `StartMessages` в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: дополнить кратким упоминанием добавления из списка; прочие формулировки сохранить; RU; без секретов. (spec FR-030; research R-10.)
- [X] T023 [P] [US4] Isolation `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: состояние `AwaitingTaskText` и target изолированы по `TelegramUserId`; добавление из списка обновляет/удаляет только своё сообщение; чужой снимок/сообщение недоступны; секретов нет. (Depends T015.) Цитаты `data-model.md` `ITaskAddTargetStore.SetAsync`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`.
- [X] T024 [P] [US4] Compatibility/edge `tests/TodoistBot.UnitTests/Tasks/` (`TaskListRendererTests` границы страниц; `TasksRefreshCallbackHandlerTests`/`TasksPageCallbackHandlerTests`/`CompleteTaskCallbackHandlerTests` без регрессий; `AddCommandHandlerTests` — `/add` без изменений): пустое состояние, крайние страницы, устаревший снимок, повторное нажатие «Добавить», длинный текст, fallback. (Depends T008, T011, T015.) Цитаты `data-model.md` `TaskManagementOptions.PageSize`, `TaskListView.PageIndex`; контракт `contracts/tasks-add-button.md` §6.

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Финальная консолидация

- [X] T025 [P] Documentation reconciliation (без правки прежних фич): `README.md` отражает кнопку «➕ Добавить» и добавление из списка; подтвердить, что `plan.md`, `research.md`, `data-model.md`, `contracts/*`, spec FR-031 фиксируют переопределение ряда управления и новый сценарий; поправок конституции нет; новых пакетов/миграций нет.
- [X] T026 [P] Full `dotnet test -c Release` (unit + integration при `RUN_INTEGRATION_TESTS=1`); analyzers/nullable без предупреждений; скан на секреты; подтвердить отсутствие изменений вне `Application/{Commands,Routing,DependencyInjection.cs,Todoist/Tasks}`, `Infrastructure/{Caching,DependencyInjection.cs}`, tests, specs/011. (Depends all.)
- [X] T027 Run quickstart validation `specs/011-tasks-add-button/quickstart.md` сценарии T1–T10 на живом боте; проверить, что каждый constrained `data-model.md`-field имеет цитату; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T026.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует US1/US2/US3.
- **User Stories (Phase 3+)**: US1 → US2 → US3 → US4 (по приоритету); US1 можно вести параллельно с подготовкой US2-тестов.
- **Polish (Phase 7)**: после всех историй.

### Concrete blocking

- T002 → T008, T009, T011 (US1).
- T003 → T009 (US1), T015 (US2).
- T004 → T009 (US1), T014/T015 (US2).
- T006 → T008 (US1); T007 → T009 (US1); T009 → T010 (US1); T008 → T011 (US1).
- T012 → T014 (US2); T013 → T015 (US2); T014/T015 → T016 (US2); T009/T014/T015 → T017 (US2); T015/T016 → T018 (US2).
- T009/T015 → T019/T020 (US3).
- T022 → T021 (US4); T008/T011/T015 → T023/T024 (US4).
- `CallbackDispatcher.cs` + `Application/DependencyInjection.cs`: T010 и T016 — **последовательно** (один файл `DependencyInjection.cs`).
- `TaskListRenderer.cs`: T008 — одна задача (кнопка + пустое состояние), чтобы сборка осталась зелёной.
- `TaskTestContext.cs`: T017 — после T009/T014/T015.

### Parallel Opportunities

- Phase 1: T001.
- Phase 2: T002 ∥ T003 ∥ T004 (разные файлы).
- US1: T005 ∥ T006 ∥ T007 (разные файлы); T008 после T002/T006; T009 после T002/T003/T004/T007; T010 после T009; T011 после T002/T008.
- US2: T012 ∥ T013 (разные файлы); T014 после T004/T012; T015 после T003/T004/T013; T016 после T014/T015; T017 после T009/T014/T015; T018 после T015/T016.
- US3: T019 (тесты) → T020.
- US4: T021 ∥ T022 ∥ T023 ∥ T024 (разные файлы; T021 зависит от T022).
- Polish: T025 ∥ T026; T027 после T026.

---

## Parallel Example: User Story 1

```bash
# Разные файлы, независимые задачи:
Task: "Unit callback-данных в tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs"
Task: "Unit рендера кнопки в tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs"
Task: "Unit обработчика нажатия в tests/TodoistBot.UnitTests/Tasks/TasksAddCallbackHandlerTests.cs"
```

## Parallel Example: User Story 2

```bash
# Разные файлы:
Task: "Unit ветки FSM в tests/TodoistBot.UnitTests/Routing/DialogStateGuardTests.cs"
Task: "Unit создания из списка в tests/TodoistBot.UnitTests/Tasks/AddTaskFromListServiceTests.cs"
Task: "AddTaskFromListService в src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 Setup → 2. Phase 2 Foundational → 3. Phase 3 US1 (кнопка + вход в режим) — 4. **STOP and VALIDATE**: quickstart T1–T2.

### Incremental Delivery

1. Setup → foundation ready
2. +Foundational → +US1 (кнопка + попап-подсказка) → test → demo (MVP)
3. +US2 (текст → задача в том же сообщении) → test → demo
4. +US3 (попапы/обратная связь) → test → demo
5. +US4 (устойчивость/справка/isolation) → test → demo
6. +Polish (README, full test, quickstart)

### Suggested MVP scope

US1 (кнопка «➕ Добавить» + вход в режим с попапом) — самый маленький независимый инкремент; US2 — ядро «в том же окне» (прямой запрос пользователя). US1+US2 покрывают исходный запрос целиком.

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T024); no unresolved references. No new persisted constrained fields introduced; nothing new stored in DB (`DialogState.AwaitingTaskText` уже существует).

- `TaskCallbackData.Add`
- `ITaskAddTargetStore.SetAsync`, `ITaskAddTargetStore.TakeAsync`, `ITaskAddTargetStore.ClearAsync`
- `DialogState.AwaitingTaskText`, `User.State`, `User.SelectedProjectId`
- `CommandContext.MessageId`, `CommandContext.Text`
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`
- `TaskListSnapshot.Items`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxContentLength`
- `TelegramRichButtonRow`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Каждая история завершается самостоятельно проверяемым инкрементом (quickstart)
- Проверить, что тесты падают до реализации; коммит после задачи/логической группы
- Не менять Domain, `TaskProjectFilter`, `CompleteTaskCallbackHandler`, `TaskManagementOptions.PageSize` (20), прежние спецификации
- Избегать: расплывчатых задач, конфликтов по одному файлу (`DependencyInjection.cs`, `TaskListRenderer.cs`, `TaskTestContext.cs` — последовательно), кросс-стори зависимостей, ломающих независимость
