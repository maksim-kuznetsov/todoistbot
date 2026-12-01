# Tasks: Выбор проекта Todoist

**Input**: Design documents from `/specs/004-todoist-project-selection/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included because проектная конституция (принцип VII, NON-NEGOTIABLE) требует юнит- и интеграционные тесты для изменения бизнес-логики; speckit-пометка «tests optional» перекрывается конституцией. Тесты пишутся первыми, ожидаются падения до реализации. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`. Конституция: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, запрет `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4, порядок приоритетов P1→P3 из spec.md) для независимой реализации и проверки.

**Canonical constraints**: поля и ограничения берём из [data-model.md](data-model.md); контракты — [contracts/](contracts/); решения — [research.md](research.md). Не дублируем неизменённые ограничения; указываем `data-model.md` + `Entity.field` в реализующей задаче. Все пользовательские сообщения/ошибки — на русском (конституция; FR-026); `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция и per-user сериализация (принципы II/III).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3, US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Domain: `src/TodoistBot.Domain/`; Application: `src/TodoistBot.Application/`; Infrastructure: `src/TodoistBot.Infrastructure/`; Bot/DI: `src/TodoistBot.Bot/`; Migrations: `src/TodoistBot.Migrations.Postgres/`.
- New vertical slice: `src/TodoistBot.Application/Todoist/Projects/`.
- Tests: `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization and basic structure

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in `Directory.Build.props` and all `src/**/*.csproj`, `tests/**/*.csproj`; фича 004 не добавляет новых внешних зависимостей (переиспользует `Telegram.Bot`, `IHttpClientFactory`+Polly, EF Core, `IDistributedCache`, `Serilog`, `Result`); `dotnet restore` + `dotnet build -c Release` без предупреждений
- [X] T002 Create feature structure `src/TodoistBot.Application/Todoist/Projects/` and `tests/TodoistBot.UnitTests/Projects/`; не создавать новых проектов/зависимостей

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core infrastructure that MUST be complete before ANY user story can be implemented

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [X] T003 Add `SelectedProjectId` (`string?`, default `null`, per-user, не секрет, не FK) to `User` in `src/TodoistBot.Domain/Entities/User.cs`; `null` ⇒ «Входящие»; нормализация пустой строки → `null`; хранится стабильный id, не название; изоляция по `User.TelegramUserId`. Канон: `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `User.State`, `User.Id`
- [X] T004 Persist `User.SelectedProjectId`: EF Core конфигурация `src/TodoistBot.Infrastructure/Persistence/Configurations/UserConfiguration.cs`; миграция `AddUserSelectedProjectId` + `AppDbContextModelSnapshot` в `src/TodoistBot.Migrations.Postgres/Migrations/`; nullable колонка; существующие строки `NULL`; без FK; откат возможен. Канон: `data-model.md` `User.SelectedProjectId`
- [X] T005 Add `BotCommands.Project = "/project"` in `src/TodoistBot.Application/Routing/BotCommands.cs`; стиль соседних команд; `/project@botname` поддерживается парсером (см. `CommandParser`, не менять семантику MVP3)
- [X] T006 Create `ProjectCallbackData` in `src/TodoistBot.Application/Todoist/Projects/ProjectCallbackData.cs`: префикс `td:project:`, `select:<projectId>`, `inbox`, `reset`, `page:<N>` (N≥1), `noop`, опц. `close`; строгий парсинг; ≤64 байт; без токенов/секретов/содержимого; `IsProject(...)`. Контракт: `contracts/project-selection.md`. Канон: `data-model.md` `TelegramCallback`, `TelegramButton`, `TodoistProject.Id`
- [X] T007 Create `ProjectErrors` in `src/TodoistBot.Application/Todoist/Projects/ProjectErrors.cs`: `ProjectUnavailable` (`projects.project_unavailable`), `ProjectListUnavailable` (`projects.list_unavailable`), `ProjectSaveFailed` (`projects.save_failed`), `ProjectCallbackInvalid` (`projects.callback_invalid`); переиспользовать `TodoistErrors.NotLinked`/`RelinkRequired`/`InsufficientScope`/`RateLimited`, `TaskErrors.*`; `Result`; русские сообщения; без секретов. Принцип VI
- [X] T008 Create `ProjectMessages` in `src/TodoistBot.Application/Todoist/Projects/ProjectMessages.cs`: русские тексты экрана выбора/подтверждения/сброса/пагинации/ошибок/`ProjectUnavailable`/`/link`, подписи кнопок (`Входящие`, `‹ Назад`, `Вперёд ›`, `Сбросить выбор → Входящие`, `✓`, `td:project:noop`); усечение названий; без секретов. FR-025/FR-026
- [X] T009 Extend `ITodoistApiClient` in `src/TodoistBot.Application/Abstractions/ITodoistApiClient.cs`: `CreateTaskAsync(string accessToken, string content, string? projectId, CancellationToken)`; `GetProjectsAsync` без изменений; `TodoistProject` без изменений. `contracts/todoist-projects-api.md`
- [X] T010 Implement `project_id` in `TodoistApiClient.CreateTaskAsync` `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`: `CreateTaskRequest.ProjectId` `[JsonPropertyName("project_id")]`; отправлять только при непустом `projectId`; иначе не отправлять (Inbox); сохранить MVP3-ошибки 400/401→refresh/403/429/`CreationUncertain`, **retry POST отключён**, no silent Inbox; `TodoistTask.ProjectId`. Канон: `data-model.md` `TodoistTask.ProjectId`, `TodoistTask.Id`, `TodoistBinding.Status`
- [X] T011 Create `ProjectSelectionService` in `src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs`: `GetProjectsAsync` (`TodoistTaskAccess`, `TelegramUserId`); сформировать `ProjectSelection`; `SelectedProjectId==null`⇒`ProjectId=<Inbox id>`,`IsInbox`,`ProjectName=«Входящие»`; найти `TodoistProject.Id`; `IsValid`; `ProjectUnavailable` если непустой id не в актуальном списке/недоступен; `ProjectListUnavailable` если `GET /projects` упал; перепроверка принадлежности; переименование не сбрасывает; per-user чтение `User.SelectedProjectId`. Канон: `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TodoistBinding.Status`, `TodoistBinding.TodoistUserId`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`. `Result`. FR-002/FR-004/FR-007/FR-017/FR-018/FR-020/FR-021
- [X] T012 Saving/clearing selection: `ProjectSelectionService` persist `User.SelectedProjectId` через `IUserRepository` (`GetByTelegramUserIdAsync`, `SaveChangesAsync`, только `TelegramUserId`); выбрать `td:project:select` сохраняет только id из актуального списка; `td:project:inbox`/`td:project:reset`→`null`; пусто→`null`; атомарно; `ProjectSaveFailed`; per-user lock выше по стеку; last-wins. Канон: `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`. FR-005/FR-008/FR-015/FR-021/FR-022. Principle II/III
- [X] T013 Register in DI `src/TodoistBot.Bot/`: `ProjectCommandHandler`, `ProjectSelectionCallbackHandler`, `ProjectSelectionService`, `ProjectCallbackData` wiring; добавить `ProjectSelectionCallbackHandler` в `CallbackDispatcher` (`src/TodoistBot.Application/Routing/CallbackDispatcher.cs`, `td:project:*`, `IsProject`); зарегистрировать команду `/project` в `CommandDispatcher` (`src/TodoistBot.Application/Routing/CommandDispatcher.cs`); `/project` в fallback `CallbackDispatcher.FallbackText`. Без изменения транспорта/секретов. Principle I/V

**Checkpoint**: Foundation ready - user story implementation can now begin in parallel

---

## Phase 3: User Story 1 - Выбор проекта и сохранение в профиле (Priority: P1) 🎯 MVP

**Goal**: Пользователь с активной привязкой Todoist открывает `/project`, видит актуальный список своих проектов + «Входящие» + текущий выбор, выбирает один проект; выбор сохраняется per-user постоянно, подтверждается, восстанавливается; чужие проекты недоступны; без привязки — `/link`. (spec US1; FR-001..FR-008, FR-017, FR-021, FR-024, FR-025.)

**Independent Test**: Привязанный пользователь с несколькими проектами открывает `/project`, видит список + «Входящие» + текущий; выбирает X → подтверждение «Выбран проект «X»...»; повторно `/project`, новая сессия, перезапуск → текущий X; другой пользователь → свой выбор, X не виден; без привязки → `/link`, нет вызова Todoist. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T014 [P] [US1] Unit `ProjectCallbackDataTests`: `td:project:*`, `select/inbox/reset/page/noop`, `page` N≥1, некорректные → failure, ≤64 байт, нет секретов, `IsProject`, совпадение `contracts/project-selection.md` in `tests/TodoistBot.UnitTests/Projects/ProjectCallbackDataTests.cs`
- [X] T015 [P] [US1] Unit `ProjectSelectionServiceTests` (выбор): `GetProjectsAsync` маппинг `TodoistProject.Id/Name/IsInbox`, «Входящие», dedup/пустые, текущий `User.SelectedProjectId`, `null`→Inbox, `IsValid`, `ProjectUnavailable`, `ProjectListUnavailable`, per `TelegramUserId`, `TodoistBinding.Status` invalid→`RelinkRequired`, не чужой id in `tests/TodoistBot.UnitTests/Projects/ProjectSelectionServiceTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TodoistBinding.Status`
- [X] T016 [P] [US1] Unit `ProjectCommandHandlerTests`: `/project`, `/project@botname`, без привязки→`/link`, ошибка списка→сообщение+повторить, рендеринг+текущий, не меняет `DialogState`, `Result`, RU, no secrets in `tests/TodoistBot.UnitTests/Projects/ProjectCommandHandlerTests.cs`. Канон `data-model.md` `User.State`, `DialogState`
- [X] T017 [P] [US1] Unit `ProjectSelectionCallbackHandlerTests`: `td:project:select` сохраняет только id из списка, подтверждение, идемпотентность, `ProjectUnavailable`, `ProjectSaveFailed`, `AnswerCallbackAsync`, неизвестный→`ProjectCallbackInvalid`, no secrets in `tests/TodoistBot.UnitTests/Projects/ProjectSelectionCallbackHandlerTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `TelegramUserProfile.TelegramUserId`
- [X] T018 [P] [US1] Integration persistence: миграция + `User.SelectedProjectId` save/read/clear per-`TelegramUserId`, `null`, не секрет, существующие `NULL`, изоляция двух пользователей (Testcontainers PostgreSQL) in `tests/TodoistBot.IntegrationTests/Projects/SelectedProjectPersistenceTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`. Principle II/VII
- [X] T019 [P] [US1] Integration `ProjectSelectionService` + WireMock `GET /api/v1/projects`: постраничность `next_cursor`, `limit=200`, `inbox_project`, 401→refresh, 403, 429, 5xx→`ProjectListUnavailable`, `ProjectUnavailable`, per-user токен, no POST in `tests/TodoistBot.IntegrationTests/Projects/ProjectSelectionServiceTests.cs`. Principle V/VII
- [X] T020 [US1] Unit `/help`,`/start` list `/project` (RU, `/link` при отсутствии привязки); прочее без изменений in `tests/TodoistBot.UnitTests/Projects/ProjectHelpStartTests.cs`. FR-025

### Implementation for User Story 1

- [X] T021 [P] [US1] Create `ProjectCommandHandler` `src/TodoistBot.Application/Todoist/Projects/ProjectCommandHandler.cs`: `ICommandHandler`, `CanHandle(BotCommands.Project)`, `/project@botname`, только `TelegramUserId`, требует активную привязку (`TodoistBinding.Status`, `TodoistErrors.NotLinked`→`/link`, `RelinkRequired`→`/link`), `ProjectSelectionService`, `SendTextWithKeyboardAsync`, `Result`, per-user lock не дублируется. FR-001/FR-017/FR-021. Канон `data-model.md` `TelegramUserProfile.TelegramUserId`, `User.SelectedProjectId`, `TodoistBinding.Status`
- [X] T022 [P] [US1] Create `ProjectSelectionCallbackHandler` `src/TodoistBot.Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs`: `CanHandle(td:project:*)`, `td:project:select`→перепроверка→сохранить `User.SelectedProjectId`, `td:project:inbox`/`td:project:reset`, `td:project:page`, `td:project:noop`, опц. `td:project:close`, `AnswerCallbackAsync`, `TryEditTextWithKeyboardAsync`, `Result`, `ProjectSaveFailed`, `ProjectCallbackInvalid`, per-user lock, no secrets. FR-003/FR-005/FR-006/FR-015/FR-021/FR-022. Канон `data-model.md` `User.SelectedProjectId`, `TelegramCallback`, `TelegramButton`, `TodoistProject.Id`
- [X] T023 [US1] Rendering `ProjectSelectionView` + пагинация в `ProjectCommandHandler`/`ProjectSelectionCallbackHandler` (или `ProjectListRenderer` `src/TodoistBot.Application/Todoist/Projects/ProjectListRenderer.cs`): актуальный список, «Входящие» первым, текущий `✓`, страница `8`, `‹/›`, `td:project:page`, `td:project:noop`, усечение, `TodoistProject.Name`, plain text ≤4096, кнопок ≤10/строку, не терять выбор; редактирование с fallback. FR-002/FR-003/FR-004. Канон `data-model.md` `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`, `ProjectSelection.SelectedProjectId`, `ProjectSelection.ProjectName`, `ProjectSelection.IsInbox`, `ProjectSelection.IsValid`, `TelegramButton`
- [X] T024 [US1] Update `/help` `src/TodoistBot.Application/Commands/Help/` and `/start` `src/TodoistBot.Application/Commands/Start/`: `/project`, RU, `/link`. FR-025
- [X] T025 [US1] `ProjectMessages` finalize `src/TodoistBot.Application/Todoist/Projects/ProjectMessages.cs` (US1): RU success/reset/error, no secrets. FR-006/FR-026

**Checkpoint**: At this point, User Story 1 should be fully functional and testable independently

---

## Phase 4: User Story 2 - Добавление задач в выбранный проект (Priority: P1)

**Goal**: При сохранённом выборе новая задача (`/add <текст>`) создаётся в выбранном проекте, а не во «Входящих»; без выбора — во «Входящих» как MVP3; подтверждение называет проект; правила MVP3 сохранены; выбранный недоступный проект → задача НЕ создаётся, no silent Inbox, no чужой проект. (spec US2; FR-009..FR-014, FR-018.)

**Independent Test**: При X `/add купить молоко` → задача в X, подтверждение «в проекте «X»» + ссылка; без выбора → во «Входящих»; повтор одного действия no-duplicate; выбранный удалённый X → `ProjectUnavailable`, задача не создана; MVP3-поведение `/add`,`/tasks` без регрессий. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T026 [P] [US2] Unit `CreateTaskAsync` `project_id`: `null`/пусто→не отправлять, непустой→`project_id`, 400/401→refresh/403/429/5xx/таймаут/сеть→`Result`, **no retry POST**, no silent Inbox, `TodoistTask.ProjectId`, `content`, `id` in `tests/TodoistBot.UnitTests/Projects/CreateTaskProjectIdTests.cs`. Канон `data-model.md` `TodoistTask.ProjectId`, `TodoistTask.Id`, `TodoistTask.Content`
- [X] T027 [P] [US2] Unit `AddCommandHandler` (фича 004): `/add` читает `User.SelectedProjectId`, проверка актуальности, `project_id`, `ProjectUnavailable`, no silent Inbox, подтверждение с проектом/Inbox, MVP3-правила (500, пустой, `/`, no-duplicate, `CreationUncertain`, 401/403/429, `NotLinked`/`RelinkRequired`) не изменены, `DialogState` не меняется, per-user in `tests/TodoistBot.UnitTests/Tasks/AddCommandHandlerProjectTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `TodoistTask.ProjectId`, `TodoistBinding.Status`
- [X] T028 [P] [US2] Unit `AddMessages.BuildCreated`: `в проекте «X»` / `во «Входящих»`, ссылка/без ссылки, RU, no secrets in `tests/TodoistBot.UnitTests/Tasks/AddMessagesProjectTests.cs`
- [X] T029 [P] [US2] Integration WireMock `POST /api/v1/tasks` + `project_id`: `project_id` отправляется при выбранном, не отправляется без выбора, 400/403/404-проект→`ProjectUnavailable`, 401→refresh, 429, 5xx/таймаут→`CreationUncertain`, no POST retry, no silent Inbox; `GET /projects` предпроверка in `tests/TodoistBot.IntegrationTests/Projects/TaskCreateInProjectTests.cs`. Principle V/VII

### Implementation for User Story 2

- [X] T030 [P] [US2] `AddCommandHandler` `src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs`: под per-user lock прочитать `User.SelectedProjectId`; `ProjectSelectionService` проверить; `CreateTaskAsync(..., projectId, ...)`; `project_id=null`→Inbox; `ProjectUnavailable` no silent Inbox no чужой; `ProjectSaveFailed` не мешает чтению; `CreationUncertain`; не менять прочее MVP3; `Result`; no POST retry. FR-009/FR-010/FR-011/FR-012/FR-018. Канон `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`, `TodoistTask.ProjectId`, `TodoistBinding.Status`
- [X] T031 [US2] `AddMessages.BuildCreated` `src/TodoistBot.Application/Todoist/Tasks/Add/AddMessages.cs`: `Задача создана в проекте «X»:` / `Задача создана во «Входящих»:`, `<title>`, ссылка/отсутствие, RU, no secrets. FR-011. Канон `data-model.md` `TodoistTask.Content`, `TodoistTask.Id`, `ProjectSelection.ProjectName`
- [X] T032 [US2] Reuse `TaskErrors`/`TodoistErrors` + `ProjectErrors` for `/add` `ProjectUnavailable` `src/TodoistBot.Application/Todoist/Tasks/Common/TaskErrors.cs`; не маскировать неуспех; no auto retry. Principle VI. FR-018
- [X] T033 [US2] Ensure `/add` не фильтрует `/tasks`, не меняет существующие задачи; `/tasks`/complete paths untouched `src/TodoistBot.Application/Todoist/Tasks/List/`, `src/TodoistBot.Application/Todoist/Tasks/Complete/`. FR-013/FR-014/FR-024

**Checkpoint**: At this point, User Stories 1 AND 2 should both work independently

---

## Phase 5: User Story 3 - Сброс выбора и возврат во «Входящие» (Priority: P2)

**Goal**: Пользователь может сбросить выбор или выбрать «Входящие»; после сброса задачи создаются во «Входящих»; явное «Входящие» эквивалентно отсутствию выбора; ранее созданные задачи не перемещаются; подтверждение. (spec US3; FR-015, FR-016; `td:project:reset`,`td:project:inbox`.)

**Independent Test**: При X сброс / выбор «Входящие» → подтверждение, текущим «Входящие», `SelectedProjectId=null`; `/add` после сброса → во «Входящих»; задачи в X не перемещены. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T034 [P] [US3] Unit `td:project:reset`/`td:project:inbox`→`null`, подтверждение, текущим «Входящие», эквивалентность, повторный сброс идемпотентен, no secrets, `Result` in `tests/TodoistBot.UnitTests/Projects/ProjectResetTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `TodoistProject.IsInbox`. FR-015/FR-016
- [X] T035 [P] [US3] Unit `/add` после сброса→Inbox, `project_id` не отправляется, ранее созданные не меняются in `tests/TodoistBot.UnitTests/Projects/ResetThenAddTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `TodoistTask.ProjectId`. FR-014/FR-015
- [X] T036 [US3] Integration `td:project:reset` persisted `null`, per-user, reload shows «Входящие» (Testcontainers) in `tests/TodoistBot.IntegrationTests/Projects/ProjectResetPersistenceTests.cs`. Канон `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`. Principle II/VII

### Implementation for User Story 3

- [X] T037 [P] [US3] `td:project:reset` + `td:project:inbox` in `ProjectSelectionCallbackHandler` `src/TodoistBot.Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs`: `SelectedProjectId=null`, per-user save, confirmation, idempotent, no touch tasks. FR-015/FR-016. Канон `data-model.md` `User.SelectedProjectId`
- [X] T038 [P] [US3] Reset button rendering `td:project:reset` (if non-Inbox selected) + «Входящие» `td:project:inbox` `ProjectListRenderer` `src/TodoistBot.Application/Todoist/Projects/ProjectListRenderer.cs`; `ProjectMessages`. FR-015/FR-016
- [X] T039 [US3] `ProjectMessages` reset/inbox wording `src/TodoistBot.Application/Todoist/Projects/ProjectMessages.cs` (RU). FR-016/FR-026

**Checkpoint**: All user stories should now be independently functional (US1–US3); US4 adds robustness

---

## Phase 6: User Story 4 - Актуальный список проектов и понятные ошибки (Priority: P3)

**Goal**: Список всегда актуален из своего аккаунта Todoist; постранично; не ломается при удалении/архивировании/недоступности выбранного проекта, потере привязки, недоступности Todoist; всё понятно RU без секретов; согласованность при параллельных действиях. (spec US4; FR-002/FR-003/FR-017..FR-023, FR-024.)

**Independent Test**: Изменить проекты в Todoist → `/project` актуален; много проектов → пагинация; выбранный недоступен → `ProjectUnavailable`, no silent Inbox; нет привязки → `/link`; Todoist down/таймаут/429 → понятно, выбор не теряется, no duplicates; параллельность одного пользователя согласована. `dotnet test --filter ...US4`.

### Tests for User Story 4 (write first, expect failure)

- [X] T040 [P] [US4] Unit pagination `td:project:page`, актуальный re-fetch, `ProjectListUnavailable`, выбор не теряется, редактирование fallback, длинные названия, лимиты Telegram in `tests/TodoistBot.UnitTests/Projects/ProjectPaginationTests.cs`. FR-003/FR-020
- [X] T041 [P] [US4] Unit `ProjectUnavailable` no silent Inbox no чужой no silent reset; Todoist down/таймаут/429/401/403 RU; no secrets; выбор не теряется in `tests/TodoistBot.UnitTests/Projects/ProjectErrorTests.cs`. FR-018/FR-019/FR-020
- [X] T042 [P] [US4] Unit `ProjectSaveFailed`, no corruption; not-linked→`/link` no Todoist; invalid binding→`RelinkRequired`→`/link`; `TodoistBinding.Status` in `tests/TodoistBot.UnitTests/Projects/ProjectBindingTests.cs`. Канон `data-model.md` `TodoistBinding.Status`, `TodoistBinding.TodoistUserId`. FR-017 + Principle V
- [X] T043 [P] [US4] Concurrency test: per-user serialization, смена выбора + `/add`, повторные клики, last-wins, no duplicate, разные пользователи независимы in `tests/TodoistBot.UnitTests/Projects/ProjectConcurrencyTests.cs` + integration. FR-022 + Principle III. Канон `data-model.md` `User.SelectedProjectId`, `User.TelegramUserId`. SC-008
- [X] T044 [P] [US4] No-secrets test: `User.SelectedProjectId`/`TodoistProject.Id`/`TodoistProject.Name` not secret; callback no tokens; messages no secrets; `TodoistBinding.AccessTokenProtected`/`RefreshTokenProtected` untouched; Serilog masking not weakened in `tests/TodoistBot.UnitTests/Projects/ProjectNoSecretsTests.cs`. FR-023 + Principle V. Канон `data-model.md` `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `User.SelectedProjectId`
- [X] T045 [US4] Integration isolation cross-tenant (`TelegramUserId`), no cross-user project access, no shared Todoist token (Testcontainers + WireMock) in `tests/TodoistBot.IntegrationTests/Projects/ProjectIsolationTests.cs`. FR-021 + Principle II/VII

### Implementation for User Story 4

- [X] T046 [P] [US4] `ProjectSelectionService` robustness: `ProjectListUnavailable`, `ProjectUnavailable`, `ProjectSaveFailed`, `ProjectCallbackInvalid`, no silent Inbox, no silent reset, no secrets, `ProjectErrors` `src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs`. FR-018/FR-019/FR-020. Principle VI
- [X] T047 [P] [US4] Pagination robustness `ProjectListRenderer` `src/TodoistBot.Application/Todoist/Projects/ProjectListRenderer.cs` + `ProjectSelectionCallbackHandler`: `td:project:page`, re-fetch, `ProjectListUnavailable`, no lose selection, edit fallback, noop, limits. FR-003/FR-020
- [X] T048 [P] [US4] Not-linked / invalid binding handling `ProjectCommandHandler`, `ProjectSelectionCallbackHandler`, `AddCommandHandler`, `ProjectSelectionService`: no Todoist call, `NotLinked`→`/link`, `RelinkRequired`→`/link`, `InsufficientScope`, `RateLimited`, `Unavailable`, `OperationTimeout`, `ProjectUnavailable`; `TodoistBinding.Status`. FR-017 + `contracts`. Principle V/VI. Канон `data-model.md` `TodoistBinding.Status`, `TodoistBinding.TodoistUserId`
- [X] T049 [US4] Concurrency: rely on existing `ITelegramUserLock` per-`TelegramUserId`; selection write + `/add` read atomically per user; `ProjectSaveFailed`; no double effect; last-wins; no POST retry `src/TodoistBot.Application/Routing/UpdateRouter.cs`, `ProjectSelectionService`, `AddCommandHandler`. FR-022 + Principle III
- [X] T050 [US4] `/unlink` clears `User.SelectedProjectId=null` on successful unlink `src/TodoistBot.Application/Todoist/Unlink/UnlinkCallbackHandler.cs`; rest of unlink (MVP2 + Principle V) unchanged; `DialogState` reset; selection not cleared on Todoist-unavailable. research R9; FR-024 + V. Канон `data-model.md` `User.SelectedProjectId`, `TodoistBinding.Status`, `TodoistBinding.TodoistUserId`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `TodoistBinding.UnlinkRequestTokenHash`, `TodoistBinding.UnlinkRequestExpiresAtUtc`, `DialogState`
- [X] T051 [US4] `/cancel` does not touch `SelectedProjectId`; `DialogState` unaffected `src/TodoistBot.Application/Routing/DialogStateGuard.cs`. FR-024 + Principle IV. Канон `data-model.md` `User.SelectedProjectId`, `DialogState`

**Checkpoint**: All user stories should now be independently functional

---

## Phase N: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect multiple user stories

- [X] T052 [P] Ensure `CallbackDispatcher` `td:project:*` routing + fallback `/project`, `AnswerCallbackAsync`, no secrets, `Result`, unknown→`ProjectCallbackInvalid` `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`. `contracts/project-selection.md`. Principle IV/VI
- [X] T053 [P] `/help`, `/start`, `/project` wording RU; `/add`,`/tasks`,`/link`,`/unlink`,`/status`,`/cancel` preserved `src/TodoistBot.Application/Commands/`. FR-024/FR-025/FR-026 + конституция (RU)
- [X] T054 [P] Logging Serilog no secrets/no personal data; `project_id`/name not secrets but per-user; no silent fallback; `Result` `src/TodoistBot.*`. Principle V. FR-023
- [X] T055 [P] Unit + integration coverage gate: every constrained `data-model.md` field has citation + test; `dotnet test`; `<Nullable>`, `<TreatWarningsAsErrors>`, no `!`/`#pragma`; isolation `TelegramUserId`; migration `tests/`. Principle VII
- [X] T056 [P] RU user messages for all `ProjectErrors`/`TaskErrors`/`TodoistErrors`, no stack/internal/secrets `src/TodoistBot.Application/Todoist/Projects/`, `contracts/`. Principle VI + RU. FR-026
- [ ] T057 Run `quickstart.md` validation end-to-end (`dotnet build`, `dotnet test`, `dotnet ef database update`, manual Telegram `/project`,`/add`,`/help`,`/start`,`/tasks`,`/unlink`, WireMock) `specs/004-todoist-project-selection/quickstart.md`
- [X] T058 [P] Documentation: note фича 004 `/project`, `User.SelectedProjectId`, `project_id`, уточнение MVP3 Inbox-only, no secrets `README.md`, `specs/004-todoist-project-selection/` (конституция: RU docs); not breaking
- [X] T059 Code cleanup/refactoring `src/TodoistBot.Application/Todoist/Projects/`; no behavior change; no `!`/`#pragma`; Clean+Vertical Slice

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories
- **User Stories (Phase 3+)**: All depend on Foundational phase completion
  - User stories can then proceed in parallel (if staffed)
  - Or sequentially in priority order (P1 → P2 → P3)
  - **US1 (P1)** before US2's persisted-selection read where needed; but US2 independently testable with selection set directly; US3/US4 build on `ProjectSelectionService`/`ProjectCallbackData` but independently testable
- **Polish (Final Phase)**: Depends on all desired user stories being complete

### User Story Dependencies

- **User Story 1 (P1)**: Can start after Foundational (Phase 2) - No dependencies on other stories
- **User Story 2 (P1)**: Can start after Foundational (Phase 2) - May integrate with US1 (`SelectedProjectId`) but independently testable (set `User.SelectedProjectId` directly; no reliance on US1 UI). Reads `User.SelectedProjectId` produced by US1 but does not require US1 implementation.
- **User Story 3 (P2)**: Can start after Foundational (Phase 2) - Depends on `ProjectCallbackData`/`ProjectSelectionService` (Phase 2); independently testable; not blocked by US1/US2
- **User Story 4 (P3)**: Can start after Foundational (Phase 2) - Hardens US1–US3; independently testable

### Within Each User Story

- Tests (if included) MUST be written and FAIL before implementation
- Models before services
- Services before endpoints
- Core implementation before integration
- Story complete before moving to next priority

### Parallel Opportunities

- All Setup tasks marked [P] can run in parallel
- All Foundational tasks marked [P] can run in parallel (within Phase 2) — note T003/T004 order for `User`+migration; T009/T010 contract before impl usage; T011/T012 after T003/T004/T009/T010; T013 last in Phase 2
- Once Foundational phase completes, all user stories can start in parallel (if team capacity allows)
- All tests for a user story marked [P] can run in parallel
- Models within a story marked [P] can run in parallel
- Different user stories can be worked on in parallel by different team members

---

## Parallel Example: User Story 1

```bash
# Launch all tests for User Story 1 together (if tests requested):
Task: "Unit ProjectCallbackDataTests in tests/TodoistBot.UnitTests/Projects/ProjectCallbackDataTests.cs"
Task: "Unit ProjectSelectionServiceTests in tests/TodoistBot.UnitTests/Projects/ProjectSelectionServiceTests.cs"
Task: "Unit ProjectCommandHandlerTests in tests/TodoistBot.UnitTests/Projects/ProjectCommandHandlerTests.cs"
Task: "Integration persistence SelectedProjectPersistenceTests in tests/TodoistBot.IntegrationTests/Projects/SelectedProjectPersistenceTests.cs"

# Launch all models for User Story 1 together:
Task: "ProjectSelectionService in src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs"
Task: "ProjectCommandHandler in src/TodoistBot.Application/Todoist/Projects/ProjectCommandHandler.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational (CRITICAL - blocks all stories)
3. Complete Phase 3: User Story 1
4. **STOP and VALIDATE**: Test User Story 1 independently
5. Deploy/demo if ready

### Incremental Delivery

1. Complete Setup + Foundational → Foundation ready
2. Add User Story 1 → Test independently → Deploy/Demo (MVP!)
3. Add User Story 2 → Test independently → Deploy/Demo
4. Add User Story 3 → Test independently → Deploy/Demo
5. Add User Story 4 → Test independently → Deploy/Demo
6. Each story adds value without breaking previous stories

### Parallel Team Strategy

With multiple developers:

1. Team completes Setup + Foundational together
2. Once Foundational is done:
   - Developer A: User Story 1
   - Developer B: User Story 2
   - Developer C: User Story 3
   - Developer D: User Story 4
3. Stories complete and integrate independently

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Verify tests fail before implementing
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- Avoid: vague tasks, same file conflicts, cross-story dependencies that break independence
- Tests included per project constitution principle VII (not merely speckit-optional)
- `data-model.md` canonical constraints cited per field (`Entity.field`); no contradiction; no restating unchanged constraints
- No `NEEDS CLARIFICATION`; no `[P]` on tasks sharing same file without ordering
