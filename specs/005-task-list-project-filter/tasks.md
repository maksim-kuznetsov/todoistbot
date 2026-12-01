# Tasks: Список задач зависит от выбранного проекта

**Input**: Design documents from `/specs/005-task-list-project-filter/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included because принцип VII конституции (NON-NEGOTIABLE: «изменение бизнес-логики без соответствующих тестов MUST NOT проходить ревью») требует unit- и интеграционных тестов для изменения бизнес-логики; speckit-пункт «tests optional» перекрывается конституцией. Пишутся первыми, проверяются падением до реализации. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4, порядок приоритетов P1→P3 из spec.md) для независимой реализации и проверки.

**Canonical constraints**: Все ограничения полей — в [data-model.md](data-model.md); контракт — [contracts/tasks-list-filtering.md](contracts/tasks-list-filtering.md); решения — [research.md](research.md). Не дублируем текст ограничений; указываем `data-model.md` + `Entity.field` в реализующей задаче. Пользовательские сообщения/ошибки — на русском (принцип V); `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + per-user сериализация (принципы II/III); **ничего нового не сохраняется**; `User.SelectedProjectId` (фича 004) переиспользуется; **изменение только фильтрации `/tasks`** (spec FR-028); **no silent fallback**; фича 005 не редактирует прежние спецификации/конституцию.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3, US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Domain: `src/TodoistBot.Domain/`; Application: `src/TodoistBot.Application/`; Infrastructure: `src/TodoistBot.Infrastructure/`; Bot/DI: `src/TodoistBot.Bot/`.
- Slice `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/List/`; common `src/TodoistBot.Application/Todoist/Tasks/Common/`; completion `src/TodoistBot.Application/Todoist/Tasks/Complete/`; projects `src/TodoistBot.Application/Todoist/Projects/` (фича 004, переиспользование); help/start `src/TodoistBot.Application/Commands/{Help,Start}/`.
- Tests: `tests/TodoistBot.UnitTests/Tasks/`, `tests/TodoistBot.UnitTests/Projects/`, `tests/TodoistBot.IntegrationTests/`.
- **Никаких** новых проектов, пакетов, миграций `src/TodoistBot.Migrations.Postgres/`, новых полей `User`, новых методов `ITodoistApiClient`, новых команд/`BotCommands`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и отсутствие новой инфраструктуры; фича локализована в существующем срезе.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in `Directory.Build.props`, `src/**/*.csproj`, `tests/**/*.csproj`; `dotnet restore` + `dotnet build -c Release` baseline без предупреждений. Фича 005 **не** добавляет внешних зависимостей/проектов/пакетов; переиспользуются `Telegram.Bot`, `IHttpClientFactory`+Polly, EF Core, `IDistributedCache`, Serilog, `Result`. Конституция не меняется.
- [X] T002 [P] Baseline `dotnet test -c Release` зелёный; подтвердить наличие и семантику фичи 004/MVP3 без изменений: `User.SelectedProjectId` + `User.TelegramUserId` + `User.State` в `src/TodoistBot.Domain/Entities/User.cs`, `ProjectSelectionService` + `ProjectSelection` + `ProjectErrors.ProjectUnavailable` + `ProjectErrors.ProjectListUnavailable` + `ProjectMessages.InboxName` в `src/TodoistBot.Application/Todoist/Projects/`, `TodoistTaskAccess`, `ProjectSelectionService.GetSelectedProjectIdAsync`, `ITodoistApiClient` (`GetActiveTasksAsync`, `GetProjectsAsync`, без изменений), `TodoistProject`, `TodoistTask`, `BotCommands.Tasks`, `BotCommands.Project`, `ITaskListViewStore` + `MemoryTaskListViewStore`, `TaskListView`, `TaskListRenderer`, `TaskCallbackData`, `TaskErrors`, `TodoistErrors`, `TaskManagementOptions`. Цитаты `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `User.State`, `ProjectSelection.ProjectId`, `TodoistProject.IsInbox`, `TodoistTask.ProjectId`, `TaskListView.TodoistAccountId`, `TaskManagementOptions.PageSize`. **Никакой новой EF-миграции не требуется** (`AddUserSelectedProjectId`, фича004).

**Checkpoint**: Baseline green; основания фичи 004 подтверждены; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core infrastructure that MUST be complete before ANY user story can be implemented

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [X] T003 [P] Create pure matching/filter helper `TaskProjectFilter` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskProjectFilter.cs`: `FilterByProject(tasks, projects, effectiveProjectId, inboxProjectId)` → отфильтрованный набор для `MapAndSort`. Исключаются `TodoistTask.Checked`, `TodoistTask.IsDeleted`, пустой `TodoistTask.Id`, дубликаты; задача входит ⇔ `TodoistTask.ProjectId == effectiveProjectId` (ordinal); при эффективном Inbox ⇔ `TodoistTask.ProjectId` пуст/`null` **или** `== inboxProjectId`; `TodoistTask.ProjectId` непуст, но не в актуальном **своём** списке `TodoistProject.Id`, **не** показывается и **не** считается Inbox; matching по стабильному id, не по `TodoistProject.Name`; фильтр **не** расширяет доступ; не меняет `TodoistTask.Content`/`TodoistTask.Priority`/`TodoistTask.Due`. Контракт `contracts/tasks-list-filtering.md` §3. Цитаты `data-model.md` `TodoistTask.Id`, `TodoistTask.ProjectId`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistTask.Content`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `ProjectSelection.ProjectId`, `ProjectSelection.IsInbox`.
- [X] T004 [P] Extend `TaskListView` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: добавить служебные поля фильтра **с сохранением** существующих: `ProjectFilterId` (`string?`, id эффективного проекта; Inbox→id Inbox/`null`; не секрет; `data-model.md` `TaskListView.ProjectFilterId`), `ProjectName` (`string`, показанный проект/`ProjectMessages.InboxName`, `data-model.md` `TaskListView.ProjectName`), `IsInbox` (`bool`, `data-model.md` `TaskListView.IsInbox`). Не менять `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted` (`TaskListItem.TaskId`, `.Title`, `.ProjectName`, `.DueText`, `.DueSortKey`, `.PriorityLabel`, `.PrioritySortKey`, `.IsCompleted`); снимок per-user, краткоживущий `TaskManagementOptions.ViewLifetimeMinutes`(15), не источник истины, не постоянная копия задач, не часть FSM, без секретов; `with`-переносы сохраняют поля. Контракт §5.
- [X] T005 [P] Update `TaskListRenderer` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: **заголовок проекта** — указать показанный проект (`TaskListView.ProjectName`, `«Входящие»`=`ProjectMessages.InboxName`) перед `Задачи: N. Показаны X–Y.`, сохранить на всех страницах; `N`/`X–Y` по **отфильтрованному** `TaskListView.Items.Count`; `TaskManagementOptions.PageSize`(10); `Показать ещё`; `TaskCallbackData.More`/`BuildDone`; per-task `TaskListItem.ProjectName` и прочие поля **без изменений**; `TaskManagementOptions.MaxTitleLength`; обрезка длинных имён; RU; без секретов. `MapAndSort` применяется к отфильтрованному набору. (Depends on T004.) Контракт §4. Цитаты `data-model.md` `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`, `ProjectMessages.InboxName`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.CreatedAtUtc`, `TaskListView.ProjectFilterId`, `TaskManagementOptions.ViewLifetimeMinutes`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`.
- [X] T006 [P] Update `TasksMessages` in `src/TodoistBot.Application/Todoist/Tasks/List/TasksMessages.cs`: добавить пустой-отфильтрованный список с именем проекта (`/add`,`/project`), пустое «Входящие»; заголовок проекта (если не в renderer); сохранить `Empty`, `ViewUnavailable`, `PageUpdated`, `PageFailed`, `LastPage`; `ProjectUnavailable` переиспользуется `ProjectErrors`; RU; без секретов/техдеталей. Контракт §4/§7. `data-model.md` `ProjectMessages.InboxName`, `ProjectErrors.ProjectUnavailable`.

**Checkpoint**: Foundation ready - user story implementation can now begin in parallel

---

## Phase 3: User Story 1 - Список задач текущего проекта (Priority: P1) 🎯 MVP

**Goal**: `/tasks` показывает только активные задачи **текущего эффективного проекта** пользователя; задачи других проектов не показываются; заголовок указывает проект; MVP3 (поля/порядок/порция/«Выполнить»/ошибки/per-user/RU) сохранён; `/add`, `/project`, привязка, завершение не меняются. (spec US1; FR-001, FR-003, FR-004, FR-005, FR-006…FR-013, FR-017, FR-021, FR-022, FR-023, FR-024, FR-025.)

**Independent Test**: Привязанный пользователь с задачами в `X` и вне него выбирает `X` через `/project`, `/tasks` → только задачи `X`, заголовок `X`, счётчики/порция только `X`, порядок MVP3; `Показать ещё`/`Выполнить` работают; `/add` в `X`→видно в `X`; выбор не меняется. `dotnet test --filter ...US1`. См. quickstart S1/S3/S5/S6/S7/S8 + `contracts/tasks-list-filtering.md`.

### Tests for User Story 1 (write first, expect failure)

- [X] T007 [P] [US1] Unit `TaskProjectFilterTests` in `tests/TodoistBot.UnitTests/Tasks/TaskProjectFilterTests.cs`: matching по `TodoistTask.ProjectId==effective`, Inbox (`null`/empty→Inbox; `==TodoistProject.IsInbox`/inbox id), неизвестный проект исключён, `TodoistTask.Checked`/`TodoistTask.IsDeleted`/empty `TodoistTask.Id` исключены, дубликаты, по `TodoistTask.ProjectId` не по `TodoistProject.Name`, фильтр не расширяет доступ, не меняет `TodoistTask.Content`. Цитаты `data-model.md` `TodoistTask.ProjectId`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistTask.Id`, `TodoistTask.Content`, `TodoistProject.Id`, `TodoistProject.IsInbox`, `ProjectSelection.ProjectId`, `ProjectSelection.IsInbox`.
- [X] T008 [P] [US1] Unit `TasksCommandHandlerTests` in `tests/TodoistBot.UnitTests/Tasks/TasksCommandHandlerTests.cs`: `/tasks` выбран `X`→только `X`; поля; `User.SelectedProjectId` прочитан в контексте `User.TelegramUserId`, нормализован; эффективный `ProjectSelection`; `ProjectName`; `IsInbox`; `ProjectFilterId`; `TodoistAccountId`; снимок; порядок MVP3; пусто; `/add`-совместимость (не меняется); `Result`; RU; no secrets. Цитаты `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TodoistTask.ProjectId`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListView.TodoistAccountId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskManagementOptions.PageSize`, `ProjectMessages.InboxName`.
- [X] T009 [P] [US1] Unit `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: заголовок проекта/`«Входящие»`, `Задачи: N. Показаны X–Y.` по отфильтрованному `N`, порция `TaskManagementOptions.PageSize`, `Показать ещё`, `TaskListView.PageIndex`, per-task поля, `TaskManagementOptions.MaxTitleLength`, обрезка, без повторов, пусто, сохранение полей фильтра. Цитаты `data-model.md` `TaskListView.ProjectName`, `TaskListView.ProjectFilterId`, `TaskListView.IsInbox`, `TaskListView.Items`, `TaskListView.PageIndex`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`, `ProjectMessages.InboxName`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`.
- [X] T010 [P] [US1] Unit completion/paging preserve filter: `CompleteTaskCallbackHandlerTests`, `TasksPageCallbackHandlerTests`, `MemoryTaskListViewStoreTests` in `tests/TodoistBot.UnitTests/Tasks/` — `view with` сохраняет `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListView.PageIndex`, `TaskListView.TodoistAccountId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`; `TaskListItem.IsCompleted`; идемпотентность; `TaskErrors.ViewExpired`, `TaskErrors.NotInView`, `TaskErrors.TaskNotFound`; per-user; фильтр не блокирует; `TaskManagementOptions.ViewLifetimeMinutes`. Цитаты `data-model.md` `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListItem.IsCompleted`, `TaskErrors.ViewExpired`, `TaskErrors.NotInView`, `TaskErrors.TaskNotFound`, `TaskManagementOptions.ViewLifetimeMinutes`.
- [X] T011 [P] [US1] Integration `TaskListTests` in `tests/TodoistBot.IntegrationTests/TaskListTests.cs` (WireMock `GET /api/v1/tasks` + `GET /api/v1/projects`, обе страницы `next_cursor`, `POST`-нетронутость; Testcontainers PostgreSQL `User.SelectedProjectId`): выбран `X`→только `X`; no-selection→Inbox; explicit Inbox; пустой; `ProjectUnavailable`; `GET /projects` ошибка; `GET /tasks` ошибка; 401→refresh→`RelinkRequired`; 403→`InsufficientScope`; 429; timeout; no partial; per-user; no POST; сохранённый `SelectedProjectId`. Цитаты `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListItem.TaskId`, `ProjectErrors.ProjectUnavailable`, `ProjectErrors.ProjectListUnavailable`, `TodoistErrors.NotLinked`, `TodoistErrors.RelinkRequired`, `TodoistErrors.Unauthorized`, `TodoistErrors.UnauthorizedCode`, `TodoistErrors.RateLimited`, `TodoistErrors.Unavailable`, `TaskErrors.InsufficientScope`, `TaskErrors.ListUnavailable`, `TaskErrors.OperationTimeout`, `TaskErrors.ViewExpired`, `TaskErrors.NotInView`, `TaskErrors.TaskNotFound`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.ViewLifetimeMinutes`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.OverallTimeoutSeconds`, `TaskManagementOptions.MaxContentLength`, `TodoistBinding.Status`, `TodoistBinding.TodoistUserId`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `ProjectMessages.InboxName`. Принципы II/V/VII.

### Implementation for User Story 1

- [X] T012 [US1] `TasksCommandHandler` in `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`: inject `ProjectSelectionService` (фича004); read selection via `ProjectSelectionService.GetSelectedProjectIdAsync(context.TelegramUserId, ct)` (`User.SelectedProjectId`, `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, normalized `null`/trim→`null`) **inside** `_access.ExecuteAsync` (per-user lock); keep parallel `GetActiveTasksAsync` + `GetProjectsAsync`. Подпись `data-model.md` `ProjectSelection.SelectedProjectId`. Не менять `/add`. Принципы II/III.
- [X] T013 [US1] `TasksCommandHandler` resolve effective project from loaded `projects` (research R1/R3/R4, contract §2): inbox `TodoistProject.IsInbox`; known ids `TodoistProject.Id`; effective id + `ProjectName`; `null`/empty selection→Inbox (`ProjectMessages.InboxName`); explicit inbox id≡no selection; rename doesn't reset; output `ProjectSelection` (`ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `ProjectSelection.SelectedProjectId`); `data-model.md` `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `ProjectMessages.InboxName`. **ProjectUnavailable handling — T014.**
- [X] T014 [US1] `ProjectUnavailable` in `TasksCommandHandler.MapError` (`src/.../TasksCommandHandler.cs`): selected id непуст, не Inbox, не найден в актуальном **своём** `GET /projects` → `ProjectErrors.ProjectUnavailable` (`data-model.md` `ProjectErrors.ProjectUnavailable`, `ProjectSelection.IsValid`); **no silent Inbox**, **no all-tasks**, **no partial**, **not auto-clear `User.SelectedProjectId`** (`data-model.md` `User.SelectedProjectId`), nothing created/changed; RU+`/project`. Reuse `TodoistErrors.NotLinked`, `TodoistErrors.RelinkRequired`/`Unauthorized`, `TaskErrors.InsufficientScope`, `TodoistErrors.RateLimited`, `TaskErrors.ListUnavailable`/`.OperationTimeout`, `ProjectErrors.ProjectListUnavailable`; no new codes. Contract §7. Принцип VI.
- [X] T015 [US1] `TasksCommandHandler.LoadTasksAsync`: `TaskProjectFilter.FilterByProject` + existing `TaskListRenderer.MapAndSort` on **filtered** set (T003); pass effective `ProjectName`/`IsInbox`/`ProjectFilterId`; populate `TaskListView` (`data-model.md` `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskManagementOptions.PageSize`); `ITaskListViewStore.SaveAsync`; `MapError`; per-user. (Depends on T003–T006, T012–T014.) Contract §1–§5.
- [X] T016 [US1] Empty filtered list message in `TasksCommandHandler` + `TasksMessages` (T006): name project / `ProjectMessages.InboxName`, `/add`,`/project`, no tasks from other projects, selection not reset. `data-model.md` `ProjectMessages.InboxName`, `ProjectErrors.ProjectUnavailable`. Contract §4. MVP3-FR-014 + filter.
- [X] T017 [US1] No regression `/add` + `/project` + completion (no code change): confirm `AddCommandHandler`/`ProjectSelectionService` untouched; task created in effective project visible in filtered `/tasks`. Reference `data-model.md` `User.SelectedProjectId`, `TodoistTask.ProjectId`. Contract §8/§11. (Validated by T011 + existing `AddCommandHandlerTests`.)

**Checkpoint**: At this point, User Story 1 should be fully functional and testable independently

---

## Phase 4: User Story 2 - Список задач «Входящих» при отсутствии выбора (Priority: P1)

**Goal**: Без выбора / с явным «Входящие» `/tasks` показывает **только** активные задачи «Входящих» (не все задачи аккаунта); задачи без проекта → Inbox; явный «Входящие» ≡ отсутствие выбора; MVP3 внутри Inbox сохранён; пустой Inbox → сообщение; `/add` без выбора → Inbox и видно. (spec US2; FR-002, FR-003, FR-011, FR-017, FR-026.)

**Independent Test**: Привязанный пользователь без выбора (и затем с явным «Входящим») с задачами в Inbox и в проектах → `/tasks` только «Входящие», заголовок «Входящие»; задачи без проекта видны; проекты не показаны; пустой Inbox → сообщение; сброс `/project`→Inbox. quickstart S2/S3. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T018 [P] [US2] Unit `TasksCommandHandlerTests` + `TaskProjectFilterTests` (`tests/TodoistBot.UnitTests/Tasks/`): `User.SelectedProjectId == null`/empty→только Inbox; явный `TodoistProject.IsInbox` id ≡ сброс; задача `TodoistTask.ProjectId` `null`/empty→Inbox; `== inbox id`→Inbox; проект-задачи не в Inbox; неизвестный проект не в Inbox; заголовок `ProjectMessages.InboxName`; `ProjectSelection.IsInbox`. Цитаты `data-model.md` `User.SelectedProjectId`, `TodoistProject.IsInbox`, `TodoistProject.Id`, `TodoistTask.ProjectId`, `ProjectSelection.IsInbox`, `ProjectMessages.InboxName`, `TaskListView.IsInbox`, `TaskListView.ProjectName`.
- [X] T019 [P] [US2] Unit `TasksMessages`/`TaskListRendererTests`: пустой Inbox + `/add`,`/project`; заголовок «Входящие»; MVP3-поля/порядок/порция внутри Inbox. `data-model.md` `ProjectMessages.InboxName`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskManagementOptions.PageSize`.
- [X] T020 [US2] Unit/Integration: сброс выбора/явный Inbox через `/project` (фича004, `ProjectSelectionService.ResetProjectAsync`, `ProjectErrors.*`) → следующий `/tasks` только Inbox; задачи не двигаются; `User.SelectedProjectId=null`. `tests/TodoistBot.UnitTests/Projects/`, `tests/TodoistBot.IntegrationTests/`. `data-model.md` `User.SelectedProjectId`, `ProjectSelection.SelectedProjectId`. Contract §2/§11.
- [X] T021 [US2] Integration `/add` без выбора → Inbox → видно в `/tasks` Inbox; `TodoistTask.ProjectId` null→Inbox; не в `/tasks` выбранного `X`. `tests/TodoistBot.IntegrationTests/`. `data-model.md` `TodoistTask.ProjectId`, `User.SelectedProjectId`. Contract §8. (Совместимость фичи004.)

### Implementation for User Story 2

- [X] T022 [US2] Ensure matching Inbox (T003) + resolution (T013) treat `null`/empty `User.SelectedProjectId` & explicit `TodoistProject.IsInbox` id as Inbox; `null`/empty `TodoistTask.ProjectId`→Inbox when Inbox effective; `ProjectMessages.InboxName`. `src/TodoistBot.Application/Todoist/Tasks/Common/TaskProjectFilter.cs`, `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`. `data-model.md` `User.SelectedProjectId`, `TodoistProject.IsInbox`, `TodoistTask.ProjectId`, `ProjectMessages.InboxName`, `ProjectSelection.IsInbox`. (Reuses US1; no `/project` change.)

**Checkpoint**: At this point, User Stories 1 AND 2 should both work independently

---

## Phase 5: User Story 3 - Смена проекта меняет список задач (Priority: P2)

**Goal**: Смена выбора `/project` (или сброс во «Входящие») влияет на **следующий** `/tasks`; выбор сохранён per-user; повтор/новая сессия → тот же фильтр; ранее открытое сообщение **не** переписывается; его страницы работают по снимку; новый `/tasks` — новый снимок по актуальному выбору; per-user сериализация; последнее успешное изменение выбора побеждает; разные пользователи параллельно; задачи не двигаются. (spec US3; FR-005, FR-014, FR-015, FR-016, FR-023.)

**Independent Test**: `X`→`/tasks`→`Y` `/project`→`/tasks` показывает `Y`; сброс→Inbox; перезапуск/новая сессия с `X`→`X`; открыть `X`, сменить выбор, не открывать заново → открытое не переписано, страницы по снимку; одновременно смена+`/tasks`+страницы → согласовано, last-wins. quickstart S4. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T023 [P] [US3] Unit `TasksCommandHandlerTests` (`tests/TodoistBot.UnitTests/Tasks/`): `/tasks` читает **актуальный** `User.SelectedProjectId` в момент обработки (не кэш); `X`→`Y`→Inbox; `ProjectSelection.*`; `TaskListView.ProjectFilterId`/`.ProjectName`/`.IsInbox` обновляются в новом снимке; **`/tasks` не меняет `User.SelectedProjectId` и `User.State`**. `data-model.md` `User.SelectedProjectId`, `User.State`, `User.TelegramUserId`, `ProjectSelection.*`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`, `DialogState`. Constitution III/IV.
- [X] T024 [P] [US3] Unit snapshot non-rewrite + paging: `TasksPageCallbackHandlerTests`, `MemoryTaskListViewStoreTests` (`tests/TodoistBot.UnitTests/Tasks/`): смена выбора не переписывает открытое; `TaskListView.PageIndex` по отфильтрованному `TaskListView.Items`; фильтр не теряется; не расширяется; `TaskListView.OwnerTelegramUserId`/`.TodoistAccountId`/`.MessageId`; `TaskErrors.ViewExpired`. `data-model.md` `TaskListView.*`, `TaskErrors.ViewExpired`.
- [X] T025 [US3] Concurrency integration: per-user `ITelegramUserLock` + `UpdateRouter`; смена `/project` + `/tasks` + `Показать ещё` + `Выполнить` + повторы сериализованы; last-wins; нет противоречий; разные `User.TelegramUserId` параллельно; `tests/TodoistBot.IntegrationTests/`; `tests/TodoistBot.UnitTests/Concurrency/`. `data-model.md` `User.TelegramUserId`, `User.SelectedProjectId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`. Constitution II/III. (See existing `ConcurrencyTests`.)
- [X] T026 [US3] Per-user isolation `/tasks`: `User.TelegramUserId` boundary; per-user Todoist token (`TodoistTaskAccess`); no cross-user; per-user `User.SelectedProjectId`; no leak; `tests/TodoistBot.UnitTests/Tenancy/`, `tests/TodoistBot.IntegrationTests/`. `data-model.md` `User.TelegramUserId`, `User.SelectedProjectId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`. Constitution II. (FR-023.)

### Implementation for User Story 3

- [X] T027 [US3] `TasksCommandHandler` reads selection **at handling time** under per-user lock (T012); builds **new** `TaskListView` (`TaskListView.*`); **does not edit prior messages**; **does not write `User.SelectedProjectId`**; `/project` (`ProjectSelectionService`, `ProjectCallbackData`, фича004) unchanged; `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`. `data-model.md` `User.SelectedProjectId`, `User.State`, `TaskListView.*`. Constitution II/III/IV. Contract §5/§9/§10. (No code path re-filters old snapshots on selection change.)
- [X] T028 [US3] `TasksPageCallbackHandler` + `CompleteTaskCallbackHandler` operate on snapshot only; `view with {...}` preserves `TaskListView.ProjectFilterId`/`.ProjectName`/`.IsInbox`; don't re-apply selection filter to old message; don't rewrite on selection change; `src/.../TasksPageCallbackHandler.cs`, `src/.../CompleteTaskCallbackHandler.cs`. `data-model.md` `TaskListView.*`. Constitution III.

**Checkpoint**: All user stories should now be independently functional (US1+US2+US3)

---

## Phase 6: User Story 4 - Выбранный проект недоступен и понятные ошибки (Priority: P3)

**Goal**: Выбранный `X` удалён/архивирован/недоступен/отозван → `projects.project_unavailable`, **no silent Inbox**, **no all-tasks**, **no partial**, **no auto-reset**, выбор не теряется, ничего не меняется, `/project`; ошибки доступа/доступности `Result`+RU+следующее действие; no secrets; MVP3/004 сохраняются. (spec US4; FR-018, FR-019, FR-020, FR-024, FR-025.)

**Independent Test**: `X`→сделать `X` недоступным→`/tasks`→`projects.project_unavailable`+`/project`, без чужих/Inbox/all, без автосброса; `GET /projects`/`GET /tasks` ошибка→без частичного+повторить; нет привязки→`/link`, не обращаться к Todoist; недействительная→`/link`; недостаточные права→`/link`; Todoist down/timeout/429→повторить; выбор не теряется. quickstart S9–S13. `dotnet test --filter ...US4`.

### Tests for User Story 4 (write first, expect failure)

- [X] T029 [P] [US4] Unit `TasksCommandHandlerTests` errors (`tests/TodoistBot.UnitTests/Tasks/TasksCommandHandlerTests.cs`): `ProjectErrors.ProjectUnavailable`; `TodoistErrors.NotLinked`, `.RelinkRequired`, `.Unauthorized`, `.RateLimited`, `.Unavailable`; `TaskErrors.InsufficientScope`, `.ListUnavailable`, `.OperationTimeout`; `ProjectErrors.ProjectListUnavailable`; `GET /projects`/`GET /tasks` failure; no partial; no silent Inbox/all; no auto `User.SelectedProjectId` clear; nothing created/changed; **not linked → no Todoist call**; RU; no secrets; `Result`. `data-model.md` `ProjectErrors.*`, `TodoistErrors.*`, `TaskErrors.*`, `User.SelectedProjectId`, `TodoistBinding.Status`, `ProjectSelection.IsValid`. Constitution V/VI.
- [X] T030 [P] [US4] Unit rename + unknown project: `X` переименован→фильтр сохранён/актуальное имя; `ProjectSelection.ProjectName`; `User.SelectedProjectId` не сброшен; задача с `TodoistTask.ProjectId` вне списка исключена. `data-model.md` `TodoistProject.Name`, `TodoistProject.Id`, `User.SelectedProjectId`, `TodoistTask.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.ProjectId`. Contract §2/§3.
- [X] T031 [P] [US4] Integration failure matrix `tests/TodoistBot.IntegrationTests/` (WireMock 401→refresh→`RelinkRequired`, 403→`InsufficientScope`, 404/`GET /projects` fail, 429, 5xx, timeout, empty, invalid binding; `User.SelectedProjectId` retained; no POST; no partial). `data-model.md` `TodoistErrors.*`, `TaskErrors.*`, `ProjectErrors.*`, `User.SelectedProjectId`, `TaskListView.*`. (See `FailureMatrixTests`.)
- [X] T032 [US4] `/unlink` clears `User.SelectedProjectId` (фича004, no change); no binding `/tasks`→`TodoistErrors.NotLinked`+`/link`, no Todoist; `/cancel` doesn't touch; `User.State`. `tests/TodoistBot.UnitTests/Projects/`, `tests/TodoistBot.IntegrationTests/`. `data-model.md` `User.SelectedProjectId`, `User.State`, `TodoistErrors.NotLinked`, `DialogState`. Contract §9/§10. `ProjectSelectionService.ClearSelectionAsync`.
- [X] T033 [US4] Privacy/secrets: no tokens/secrets/ПДн in messages, callbacks, snapshot `TaskListView`, logs; Serilog masking; no persisted task data. `tests/TodoistBot.IntegrationTests/LogsContainNoSecretsTests.cs`, `TaskLogsPrivacyTests.cs`, `tests/TodoistBot.UnitTests/Logging/`. `data-model.md` `TaskListView.*`, `User.SelectedProjectId`, `TodoistProject.*`. Constitution V. `TaskListView` callback data unchanged.
- [X] T034 [US4] No new error codes; no silent fallback; `ProjectUnavailable` reuse; `Result`. `src/TodoistBot.Application/Todoist/Tasks/Common/TaskErrors.cs` unchanged; `src/TodoistBot.Application/Todoist/Projects/ProjectErrors.cs` unchanged. `data-model.md` `ProjectErrors.ProjectUnavailable`, `ProjectErrors.ProjectListUnavailable`, `TaskErrors.*`, `TodoistErrors.*`. Contract §7.

### Implementation for User Story 4

- [X] T035 [US4] `ProjectUnavailable` for listing (T014); `MapError` mapping (reuse; no new); no silent fallback; no auto-clear; selection retained; nothing created/changed; RU+`/project`. `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`. `data-model.md` `ProjectErrors.ProjectUnavailable`, `User.SelectedProjectId`, `ProjectSelection.IsValid`. Constitution VI.
- [X] T036 [US4] Not linked / relink / insufficient scope / rate-limit / unavailable / timeout / list-load / projects-load handling reuses `TodoistTaskAccess` + `ITodoistApiClient` + `TodoistErrors` + `TaskErrors` + `ProjectErrors.ProjectListUnavailable`; no partial; selection kept; `src/.../TasksCommandHandler.cs`, `src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs` (no change). `data-model.md` `TodoistErrors.*`, `TaskErrors.*`, `ProjectErrors.*`, `User.SelectedProjectId`. Constitution V/VI. Contract §7.

**Checkpoint**: All user stories should now be independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect multiple user stories

- [X] T037 [P] Update `/help` `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` + `/start` `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: `/tasks` показывает активные задачи **текущего выбранного проекта** (или «Входящих»); `/project` управляет выбором; RU; `/link`; прочее без изменений; `ProjectMessages.InboxName`. MVP3-FR-038 + фича004-FR-025 + FR-027. Contract §10. (Tests T-help.)
- [X] T038 [P] Unit tests for `/help`,`/start` update (`tests/TodoistBot.UnitTests/Commands/`, `tests/TodoistBot.UnitTests/Projects/ProjectHelpStartTests.cs`): `/tasks`+`/project`, RU, `/link`, ничего лишнего. `ProjectMessages.InboxName`, `BotCommands.Tasks`, `BotCommands.Project`.
- [X] T039 [P] Verify completion unchanged + filter-preserving: `CompleteTaskCallbackHandler` (T010/T028) `view with` retains `TaskListView.ProjectFilterId`/`.ProjectName`/`.IsInbox`; completion not restricted by filter; `TaskErrors.*`; no change `/add`,`/project`,`/unlink`,`/cancel`. `data-model.md` `TaskListView.*`, `TaskListItem.IsCompleted`, `User.SelectedProjectId`, `DialogState`. Contract §6/§9/§10. Existing `CompleteTaskCallbackHandlerTests` green.
- [X] T040 Documentation reconciliation (no prev-file edits): confirm `contracts/tasks-list-filtering.md` §9–§11 + `plan.md` + `research.md R13` + spec **FR-028** record override of MVP3-FR-009 + фича004-FR-013/контракт; no constitution change; no new packages/migrations/fields. `specs/005-task-list-project-filter/`. 
- [X] T041 [P] Full `dotnet test -c Release`; analyzers/nullable; no warnings; **no secrets scan**; no `!`/`#pragma`; confirm no changes outside `src/TodoistBot.Application/...` + tests + `specs/005-...`; **no new persisted data**; no `ITodoistApiClient`/`BotCommands`/`DialogState`/`User` changes; no POST `/add` change. 
- [ ] T042 Run quickstart validation `specs/005-task-list-project-filter/quickstart.md` scenarios S1–S16 + `dotnet test` filters; verify `contracts/tasks-list-filtering.md` scenarios; verify every constrained `data-model.md` field cited; verify no `NEEDS CLARIFICATION`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories
- **User Stories (Phase 3+)**: All depend on Foundational phase completion
  - US1 (Phase 3) → core; US2 (Phase 4) reuses US1 matching/resolution; US3 (Phase 5) reuses US1 snapshot + `/project` фичи004; US4 (Phase 6) reuses US1 error mapping
  - Sequential in priority order (P1→P3) recommended; user stories can then proceed in parallel (if staffed) since edits to shared `TasksCommandHandler` are small and contract-frozen
- **Polish (Final Phase)**: Depends on all desired user stories being complete

### Concrete blocking

- T003/T004 before T005/T015; T012/T013 before T014/T015; T015 before US2/US3/US4 verification tasks; US1 before US2 (Inbox matching shares helper); nothing in `/project`/`/add`/`/unlink` depends on `/tasks`; no DB tasks.

### Within Each User Story

- Tests (T007–T011, T018–T021, T023–T026, T029–T034) written FIRST, expected to FAIL
- Models/contracts before services; services before rendering; core before integration; story complete before moving to next priority
- Story complete before moving to next priority

### Parallel Opportunities

- Phase 1: T002 ∥ T001 (after restore). Phase 2: T003 ∥ T004 ∥ T006; T005 after T004.
- Within a story, test tasks marked [P] run in parallel (different files); independent-file tasks marked [P].
- `/help`,`/start` (T037/T038) ∥ other polish after US1.
- Different stories can be worked in parallel by different team members once Foundational completes; avoid same-file conflicts on `TasksCommandHandler` (`TasksMessages`, `TaskListRenderer`, `TaskListView`, `TasksPageCallbackHandler`, `CompleteTaskCallbackHandler` are shared).

---

## Parallel Example: User Story 1

```text
# Tests first (parallel, different files):
T007 TaskProjectFilterTests ; T008 TasksCommandHandlerTests ; T009 TaskListRendererTests ; T010 paging/completion ; T011 integration

# Then implementation:
T012 read selection ; T013 resolve effective ; T014 ProjectUnavailable ; T015 filter+snapshot ; T016 empty ; T017 no-regression
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational (CRITICAL - blocks all stories)
3. Complete Phase 3: User Story 1 (P1) — `/tasks` filtered by effective project
4. **STOP and VALIDATE**: quickstart S1/S3/S5/S6/S7/S8 + `dotnet test --filter ...US1` independently
5. Deploy/demo if ready

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. +US1 (P1) → test independently → demo (MVP!)
3. +US2 (P1) Inbox/no-selection → test independently → demo
4. +US3 (P2) switching/snapshot/races → test independently → demo
5. +US4 (P3) unavailable project/errors/privacy → test independently → demo
6. +Polish (help/start, no-regression, secrets, full test, quickstart)
7. Each story adds value without breaking previous stories; **only `/tasks` filtering changes** (FR-028); nothing new persisted

### Parallel Team Strategy

1. Team completes Setup + Foundational together
2. Once Foundational done: Dev A US1, Dev B US2, Dev C US3/US4 (contract-frozen; watch shared files), Polish last

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T002–T042); no unresolved references. No new constrained fields introduced; nothing new persisted.

- `User.TelegramUserId`, `User.SelectedProjectId`, `User.State`
- `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`
- `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`
- `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.ViewLifetimeMinutes`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.OverallTimeoutSeconds`, `TaskManagementOptions.MaxContentLength`
- `ProjectMessages.InboxName`, `ProjectErrors.ProjectUnavailable`, `ProjectErrors.ProjectListUnavailable`, `TodoistErrors.NotLinked`, `TodoistErrors.RelinkRequired`, `TodoistErrors.Unauthorized`, `TodoistErrors.RateLimited`, `TodoistErrors.Unavailable`, `TaskErrors.ListUnavailable`, `TaskErrors.OperationTimeout`, `TaskErrors.InsufficientScope`, `TaskErrors.ViewExpired`, `TaskErrors.NotInView`, `TaskErrors.TaskNotFound`, `Result`, `DialogState`, `BotCommands.Tasks`, `BotCommands.Project`, `ITodoistApiClient`, `ITaskListViewStore`

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Verify tests fail before implementing
- Commit after each task or logical group (RU commit messages per constitution)
- Stop at any checkpoint to validate story independently
- Avoid: vague tasks, same file conflicts, cross-story dependencies that break independence
- Tests required by constitution VII; "tests optional" in speckit template is overridden
