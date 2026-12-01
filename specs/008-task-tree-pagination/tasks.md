# Tasks: Дерево вложенных задач и увеличенная страница списка

**Input**: Design documents from `/specs/008-task-tree-pagination/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE) требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4; приоритеты P1→P3 из spec.md). US1 и US2 правят общий файл `TaskManagementOptions.cs`; US1 правит `TaskListRenderer.cs`; несколько историй правят общий `TaskListRendererTests.cs` — поэтому правки этих файлов идут **последовательно**, а не параллельно.

**Canonical constraints**: Все ограничения полей — в [data-model.md](data-model.md); формат дерева/строки — [contracts/task-tree-list.md](contracts/task-tree-list.md); порция и пагинация — [contracts/tasks-pagination.md](contracts/tasks-pagination.md); решения — [research.md](research.md). Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/endpoint-ов/пакетов нет**; меняются только представление списка (дерево + отступ) и размер порции по умолчанию (spec FR-025); прежние спецификации/конституция не редактируются. Domain не меняется.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,Complete,List}/`; абстракции `src/TodoistBot.Application/Abstractions/`; конфигурация `src/TodoistBot.Application/Configuration/`; тексты команд `src/TodoistBot.Application/Commands/`; Bot-транспорт `src/TodoistBot.Bot/Messaging/`; HTTP-клиент Todoist `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`; настройки `src/TodoistBot.Bot/appsettings.json`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,Tenancy}/`, `tests/TodoistBot.IntegrationTests/` + `Infrastructure/`.
- **Никаких** новых проектов, пакетов, миграций, команд/`BotCommands`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и подтвердить существующие точки расширения; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить точки расширения: `TodoistTask`, `TodoistApiClient.TaskDto`/`MapTask`, `TaskListView`/`TaskListItem`, `TaskListRenderer.MapAndSort`/`Render`, `TasksCommandHandler`, `TasksPageCallbackHandler`, `TaskManagementOptions`, `CompleteTaskCallbackHandler`, `HelpMessages`/`StartMessages`. Цитаты `data-model.md` `TodoistTask.ParentId`, `TaskListItem.Depth`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.TreeIndentSize`, `TaskManagementOptions.MaxIndentDepth`. (spec FR-001, FR-008, FR-025.)

**Checkpoint**: Baseline green; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Иерархия из Todoist (`parent_id`) в read-model — общий вход для US1.

**⚠️ CRITICAL**: US1 не начинать до завершения этой фазы

- [X] T002 [P] Добавить `TodoistTask.ParentId` (`string? ParentId = null`) в `src/TodoistBot.Application/Abstractions/TodoistTask.cs`; значение нормализуется (пустое → `null`); `ParentId == Id` трактуется как «нет родителя» (R-02). Цитаты `data-model.md` `TodoistTask.Id`, `TodoistTask.ParentId`; research R-01.
- [X] T003 [P] `TodoistApiClient` в `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`: добавить `[JsonPropertyName("parent_id")] string? ParentId` в `TaskDto` и пробросить в `TodoistTask` в `MapTask`; прочие поля не менять. (Depends T002.) Цитаты `data-model.md` `TodoistTask.ParentId`, `TodoistTask.Id`; research R-01.

**Checkpoint**: Иерархия доступна в read-model — US1 can begin

---

## Phase 3: User Story 1 - Вложенные задачи как дерево (Priority: P1) 🎯 MVP

**Goal**: Подзадача показывается под родителем с отступом по уровню; многоуровневая вложенность; обход «в глубину»; порядок задач одного уровня — как в 006/007; «сироты» и циклы безопасны. (spec US1; FR-001…FR-007, FR-013, FR-014, FR-017/FR-018.)

**Independent Test**: `/tasks` с родителем и подзадачами (включая второй уровень) → подзадачи под родителем с большим отступом, корни без отступа, порядок соседей прежний, «сирота» — корень. quickstart T1–T3. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T004 [P] [US1] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: `MapAndSort` строит дерево — подзадача имеет `Depth = Depth(родителя) + 1`, подзадача под родителем; несколько уровней; соседи упорядочены как в 006/007 (срок/новизна/`P1`→`P4`/название); «сирота» (родителя нет в наборе) и задача без родителя → `Depth = 0`; самородитель/цикл → без зависания, без потерь, порядок детерминирован; отступ ограничен `MaxIndentDepth` (глубже — тот же отступ), задача сохраняется. Цитаты `data-model.md` `TodoistTask.ParentId`, `TaskListItem.Depth`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`, `TaskListItem.Title`, `TaskManagementOptions.MaxIndentDepth`; контракт `contracts/task-tree-list.md` §1.3.
- [X] T005 [P] [US1] Обновить `tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs`: `Task(...)` принимает `parentId`; `Item(...)` принимает `depth`. Цитаты `data-model.md` `TodoistTask.ParentId`, `TaskListItem.Depth`.
- [X] T006 [US1] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: `Render` даёт отступ `\u00A0` × (`Depth`× `TreeIndentSize`) для подзадач и **не** даёт отступа корням; чекбокс/жирный приоритет сохранены на любом уровне; fallback-текст содержит тот же отступ. Цитаты `data-model.md` `TaskListItem.Depth`, `TaskListItem.IsBold`, `TaskManagementOptions.TreeIndentSize`, `TaskManagementOptions.MaxIndentDepth`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`, `TelegramRichText`; контракт §1.2/§4.

### Implementation for User Story 1

- [X] T007 [P] [US1] `TaskListView.TaskListItem` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: добавить `int Depth` (0 — корень); прочие поля не менять. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListItem.Depth`, `TaskListView.Items`.
- [X] T008 [P] [US1] `TaskManagementOptions` в `src/TodoistBot.Application/Configuration/TaskManagementOptions.cs`: добавить `TreeIndentSize` (по умолчанию 2) и `MaxIndentDepth` (по умолчанию 5); `PageSize` не трогать (US2). Цитаты `data-model.md` `TaskManagementOptions.TreeIndentSize`, `TaskManagementOptions.MaxIndentDepth`.
- [X] T009 [US1] `TaskListRenderer.MapAndSort` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: построить дерево в отфильтрованном наборе (словарь кандидатов с `ParentId`; корни = нет родителя / родителя нет в наборе / самородитель; карта `parentId → дети`; обход «в глубину» с `visited`, `Depth`; пост-обработка непосещённых — циклы детерминированно как корни); порядок соседей — существующий `CompareCandidates` (не менять). (Depends T002/T007.) Цитаты `data-model.md` `TodoistTask.ParentId`, `TaskListItem.Depth`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`, `TaskListItem.Title`; research R-02/R-03; контракт §1.3.
- [X] T010 [US1] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: для `Depth > 0` добавить перед чекбоксом отступ `new string('\u00A0', min(Depth, MaxIndentDepth) × TreeIndentSize)` как `TelegramRichText`; для корней — без отступа; жирный/чекбокс без изменений; в fallback-тексте — тот же отступ. (Depends T009, T008.) Цитаты `data-model.md` `TaskListItem.Depth`, `TaskListItem.IsBold`, `TaskManagementOptions.TreeIndentSize`, `TaskManagementOptions.MaxIndentDepth`, `TelegramRichText`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; контракт §1.2/§4.
- [X] T011 [US1] Integration `TaskListTests` в `tests/TodoistBot.IntegrationTests/TaskListTests.cs`: WireMock отдаёт задачи с `parent_id`; `/tasks` показывает дерево (порядок «в глубину», отступ у подзадач), «сирота» — корень. (Depends T009/T010.) Цитаты `data-model.md` `TodoistTask.ParentId`, `TaskListItem.Depth`, `TaskListView.Items`.

**Checkpoint**: US1 testable independently (дерево + отступ).

---

## Phase 4: User Story 2 - Больше задач на странице (Priority: P1)

**Goal**: Порция по умолчанию 20 вместо 10; меньше страниц; «Показать ещё» и счётчики корректны. (spec US2; FR-008…FR-012.)

**Independent Test**: проект с 25 задачами → первая страница 20, «Показать ещё» — остаток 5; повторов нет. quickstart T4/T6. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T012 [US2] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: при `PageSize = 20` первая страница содержит 20 строк, «Показать ещё» при >20; последняя страница без кнопки; разрыв ветки на границе страницы продолжает порядок/отступ. Цитаты `data-model.md` `TaskManagementOptions.PageSize`, `TaskListView.PageIndex`, `TaskListView.Items`, `TaskListItem.Depth`; контракт `contracts/tasks-pagination.md` §1–§3.

### Implementation for User Story 2

- [X] T013 [US2] `TaskManagementOptions.PageSize` в `src/TodoistBot.Application/Configuration/TaskManagementOptions.cs`: изменить значение по умолчанию 10 → 20; формулировку/тип не менять. (Sequenced after T008 — общий файл.) Цитаты `data-model.md` `TaskManagementOptions.PageSize`; контракт `contracts/tasks-pagination.md` §1.
- [X] T014 [US2] `Tasks:PageSize` в `src/TodoistBot.Bot/appsettings.json`: 10 → 20. Цитата `data-model.md` `TaskManagementOptions.PageSize`.
- [X] T015 [US2] Unit `TasksCommandHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/TasksCommandHandlerTests.cs`: при >20 задачах первая страница содержит 20 и «Показать ещё»; `TasksPageCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/TasksPageCallbackHandlerTests.cs`: вторая страница — остаток без повторов; счётчики заголовка верны. (Depends T013.) Цитаты `data-model.md` `TaskManagementOptions.PageSize`, `TaskListView.PageIndex`, `TaskListView.Items`; контракт §2.

**Checkpoint**: US2 testable independently (порция 20 + пагинация).

---

## Phase 5: User Story 3 - Действия в дереве (Priority: P2)

**Goal**: Чекбокс `⬜/☑️` у задачи любого уровня завершает/возвращает ровно её; завершение родителя не скрывает активные подзадачи; возврат сохраняет место в дереве. (spec US3; FR-013…FR-016.)

**Independent Test**: нажать `⬜` у подзадачи → завершается она; `⬜` у родителя → подзадачи остаются; `☑️` возвращает на прежнее место. quickstart T5.

### Tests for User Story 3 (write first, expect failure)

- [X] T016 [P] [US3] Unit `CompleteTaskCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/CompleteTaskCallbackHandlerTests.cs`: действие по подзадаче (`Depth > 0`) находит элемент по `TaskId` и меняет только её `IsCompleted`; завершение родителя с активными подзадачами не удаляет подзадачи из `Items`; `Depth` сохраняется при toggle; повтор/чужой `MessageId` — как MVP 3/007. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Depth`, `TaskListItem.IsCompleted`, `TaskListView.Items`, `TaskListView.MessageId`, `TaskListView.OwnerTelegramUserId`; контракт `contracts/task-tree-list.md` §2.
- [X] T017 [US3] Integration `TaskCompletionTests` в `tests/TodoistBot.IntegrationTests/TaskCompletionTests.cs`: завершение подзадачи (close ровно один раз) и родителя с активными подзадачами; сообщение обновляется; возврат (`reopen`) сохраняет место в дереве. (Depends T010/T018.) Цитаты `data-model.md` `TaskListItem.Depth`, `TaskListItem.IsCompleted`, `TaskListView.MessageId`.

### Implementation for User Story 3

- [X] T018 [US3] `CompleteTaskCallbackHandler` в `src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs`: подтвердить/обеспечить, что обновление снимка меняет только `IsCompleted` (`candidate with { IsCompleted = targetCompleted }`) и сохраняет `Depth`; логика `close`/`reopen`, проверка принадлежности и идемпотентность не меняются. (Depends T007/T010.) Цитаты `data-model.md` `TaskListItem.Depth`, `TaskListItem.IsCompleted`, `TaskListView.Items`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`; research R-07/R-12.

**Checkpoint**: US3 testable independently (действия в дереве).

---

## Phase 6: User Story 4 - Устойчивость и совместимость (Priority: P3)

**Goal**: Пусто/ошибки/изоляция/fallback и справка согласованы; некорректные связи не ломают список. (spec US4; FR-018/FR-024.)

**Independent Test**: граничные случаи (пусто, длинные значения, нет привязки, ошибка/лимит/таймаут Todoist, «сирота», цикл, чужой пользователь, fallback) → корректное RU-поведение; `/help`/`/start` отражают дерево. quickstart T2/T8–T10.

### Tests for User Story 4

- [X] T019 [P] [US4] Unit edge/isolation `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: длинное название обрезается с сохранением отступа; пустой список → сообщение об отсутствии; чужой `TelegramUserId`/`MessageId` → `ViewExpired`/`NotInView`; цикл/«сирота» не теряют задачи. Цитаты `data-model.md` `TaskListItem.Title`, `TaskListItem.Depth`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.ViewLifetimeMinutes`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskManagementOptions.MaxIndentDepth`.
- [X] T020 [P] [US4] Unit `HelpCommandHandlerTests`/`StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/`: тексты отражают вложенные задачи (отступ) и действие-чекбокс на любом уровне; RU. (Depends T021.)
- [X] T021 [P] [US4] `HelpMessages` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` и `StartMessages` в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: дополнить упоминанием, что вложенные задачи показываются с отступом (дерево), чекбокс доступен на любом уровне; прочие формулировки сохранить; RU; без секретов. (spec FR-024.)
- [X] T022 [US4] Integration `TaskIsolationTests` в `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: дерево и действия изолированы per-user (чужую задачу нельзя завершить/вернуть), секретов нет. (Depends T010/T011/T018.) Цитаты `data-model.md` `TaskListView.OwnerTelegramUserId`, `TaskListItem.TaskId`, `TaskCallbackData`-формат `contracts/task-tree-list.md` §2.

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Финальная консолидация

- [X] T023 [P] Documentation reconciliation (без правки прежних фич): `README.md` отражает дерево вложенных задач и увеличенную порцию `/tasks`; подтвердить, что `plan.md`, `research.md`, `data-model.md`, `contracts/*`, spec FR-025 фиксируют переопределение MVP 3 FR-011 / фичи 006 FR-017 (порция 10 → 20) и дополнение формата строки отступом; поправок конституции нет; новых пакетов/миграций нет.
- [X] T024 [P] Full `dotnet test -c Release` (unit + integration при `RUN_INTEGRATION_TESTS=1`); analyzers/nullable без предупреждений; скан на секреты; подтвердить отсутствие изменений вне `Application/{Abstractions,Configuration,Commands,Todoist/Tasks}`, `Infrastructure/Todoist/TodoistApiClient.cs`, `Bot/appsettings.json`, tests, specs/008. (Depends all.)
- [ ] T025 Run quickstart validation `specs/008-task-tree-pagination/quickstart.md` сценарии T1–T10 на живом боте; проверить, что каждый constrained `data-model.md`-field имеет цитату; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T024.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует US1.
- **User Stories (Phase 3+)**: US1 → US2 (общий `TaskManagementOptions.cs`) последовательно; US1/US2 задают снимок и рендер; US3 зависит от US1 (дерево в снимке); US4 — после US1–US3.
- **Polish (Phase 7)**: после всех историй.

### Concrete blocking

- T002 → T003 → T009.
- T007 → T009 → T010 → T011.
- T008 → T010; T008 перед T013 (общий файл `TaskManagementOptions.cs`).
- T009/T010 → T012/T016/T019 (тесты дерева/отступа).
- T013 → T015; T014 независимо.
- T007/T010 → T018 → T017.
- T021 → T020.
- T011/T018 → T022.
- US1 правки `TaskListRenderer.cs` (T009 → T010) — строго последовательно.

### Parallel Opportunities

- Phase 2: T002 ∥ (ожидание) — T003 после T002.
- US1: T004 ∥ T005 (разные файлы); T007 ∥ T008 (разные файлы).
- US2: T014 ∥ (после T013) — T014 не зависит от T013.
- US3: T016 ∥ (подготовка до T018).
- US4: T019 ∥ T020 ∥ T021 (разные файлы).
- Polish: T023 ∥ T024; T025 после T024.
- `TaskListRendererTests.cs` правят T004/T006/T012/T016/T019 — **последовательно** (общий файл).

---

## Parallel Example: User Story 1

```bash
# Тесты US1 (разные файлы):
Task: "Unit дерева в tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs"
Task: "Обновить tests/TodoistBot.UnitTests/Tasks/TaskTestContext.cs (parentId/depth)"

# Реализация US1 (разные файлы):
Task: "Add Depth в src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs"
Task: "Add TreeIndentSize/MaxIndentDepth в src/TodoistBot.Application/Configuration/TaskManagementOptions.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 Setup → 2. Phase 2 Foundational (`TodoistTask.ParentId` + маппинг) → 3. Phase 3 US1 (дерево + отступ) — 4. **STOP and VALIDATE**: quickstart T1–T3.

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. +US1 (дерево) → test → demo (MVP)
3. +US2 (порция 20) → test → demo
4. +US3 (действия в дереве) → test → demo
5. +US4 (устойчивость/справка) → test → demo
6. +Polish (README, full test, quickstart)

### Suggested MVP scope

US1 (дерево вложенных задач) — ядро запроса. US2 (порция 20) — маленькое независимое P1-улучшение, рекомендуется сразу после US1.

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T025); no unresolved references. No new constrained fields introduced; nothing new persisted.

- `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistTask.AddedAt`, `TodoistTask.ParentId`
- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListItem.Depth`
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.ViewLifetimeMinutes`, `TaskManagementOptions.MaxContentLength`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.OverallTimeoutSeconds`, `TaskManagementOptions.TreeIndentSize`, `TaskManagementOptions.MaxIndentDepth`
- `TelegramRichText`, `TaskCallbackData`-формат (`contracts/task-tree-list.md` §2), `RenderedTaskList.Message`, `RenderedTaskList.Fallback`

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Каждая история завершается самостоятельно проверяемым инкрементом (quickstart)
- Проверить, что тесты падают до реализации; коммит после задачи/логической группы
- Не менять Domain, фильтр по проекту (`TaskProjectFilter`), `TaskCallbackData`, `TasksPageCallbackHandler` (использует `PageSize` из опций), прежние спецификации
- Избегать: расплывчатых задач, конфликтов по одному файлу, кросс-стори зависимостей, ломающих независимость
