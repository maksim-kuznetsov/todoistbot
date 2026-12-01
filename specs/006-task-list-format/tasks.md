# Tasks: Формат списка задач: компактные строки, приоритет-эмодзи, сортировка по новизне и кнопка в строке

**Input**: Design documents from `/specs/006-task-list-format/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE: «изменение бизнес-логики без соответствующих тестов MUST NOT проходить ревью») требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Пишутся первыми и должны падать до реализации. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US5; приоритеты P1→P3 из spec.md) для независимой реализации и проверки. US1–US4 — фасеты одного формата и редактируют общий файл `TaskListRenderer` **последовательно** (не параллельно); US5 — устойчивость/compatibility.

**Canonical constraints**: Все ограничения полей — в [data-model.md](data-model.md); формат списка — [contracts/task-list-rendering.md](contracts/task-list-rendering.md); модель rich-сообщения — [contracts/telegram-rich-message.md](contracts/telegram-rich-message.md); решения — [research.md](research.md). Не дублируем текст ограничений: указываем `data-model.md` + `Entity.field` в реализующей задаче. Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/пакетов нет**; **меняются только представление и порядок `/tasks`** (spec FR-023); прежние спецификации/конституция не редактируются.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US5)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,List,Complete}/`; абстракции `src/TodoistBot.Application/Abstractions/`; Bot-транспорт `src/TodoistBot.Bot/Messaging/`; HTTP-клиент Todoist `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,TestDoubles}/`, `tests/TodoistBot.IntegrationTests/` + `tests/TodoistBot.IntegrationTests/Infrastructure/`.
- **Никаких** новых проектов, пакетов, миграций `src/TodoistBot.Migrations.Postgres/`, новых команд/`BotCommands`, новых callback-действий (`TaskCallbackData` сохраняется).

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и доступность нужных возможностей; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in `Directory.Build.props`, `src/**/*.csproj`, `tests/**/*.csproj`; `dotnet restore` + `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить существующие основания: `TaskListRenderer` + `RenderedTaskList`, `TaskListView`/`TaskListItem`, `TaskCallbackData.More`/`BuildDone`, `ITelegramMessageSender` + `TelegramMessageSender`, `TasksCommandHandler`, `TasksPageCallbackHandler`, `CompleteTaskCallbackHandler`, `TodoistTask`/`TodoistDue`, `TodoistApiClient`, `TaskManagementOptions`, `ProjectMessages.InboxName`. Фича 006 **не** добавляет внешних зависимостей/проектов/пакетов/миграций/команд. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListView.Items`, `TodoistTask.Id`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`.
- [X] T002 [P] Подтвердить механизмы без новых зависимостей: Todoist API v1 `GET /api/v1/tasks` (схема `ItemSyncView`) возвращает `added_at` («дата и время создания задачи»); `Telegram.Bot` 22.10.5 (Bot API 10.5) предоставляет `InputRichMessage`, `RichMessageButton`, `RichBlockButtons`, `RichMessageButtonStyle`, `TelegramBotClientExtensions.SendRichMessage(...)` и `EditMessageText(..., InputRichMessage richMessage, ...)`; состояние по умолчанию даёт callback с `message` (есть `MessageId`). Решения — `research.md` R-01/R-10/R-14; контракт `contracts/telegram-rich-message.md`. Цитаты `data-model.md` `TodoistTask.AddedAt`, `TelegramRichMessage`, `TelegramButtonStyle`.

**Checkpoint**: Baseline green; механизмы подтверждены; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Нейтральная модель rich-сообщения и расширение порта отправки — общий контракт представления, от которого зависят US1–US5.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [X] T003 [P] Создать транспортно-нейтральную модель в `src/TodoistBot.Application/Abstractions/TelegramRichMessage.cs`: `TelegramRichMessage(IReadOnlyList<TelegramRichParagraph> Paragraphs, IReadOnlyList<TelegramRichButtonRow> ButtonRows)`, `TelegramRichParagraph(IReadOnlyList<ITelegramRichInline> Inlines)`, интерфейс `ITelegramRichInline`, реализации `TelegramRichText(string Text)` и `TelegramRichAction(string Label, string CallbackData, TelegramButtonStyle Style)`, `TelegramRichButtonRow(IReadOnlyList<TelegramRichButton> Buttons)`, `TelegramRichButton(string Label, string CallbackData, TelegramButtonStyle Style)`. Модель **не** содержит типов `Telegram.Bot`/HTML (принцип I). Цитаты `data-model.md` `TelegramRichMessage`, `TelegramRichParagraph`, `ITelegramRichInline`, `TelegramRichText`, `TelegramRichAction`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TelegramRichButtonRow`, `TelegramRichButton`, `TelegramRichButton.CallbackData`; контракт `contracts/telegram-rich-message.md` §2.
- [X] T004 [P] Создать перечисление `TelegramButtonStyle` (`Default`, `Primary`, `Success`, `Danger`, `Link`) в `src/TodoistBot.Application/Abstractions/TelegramButtonStyle.cs`. Цитата `data-model.md` `TelegramButtonStyle`; контракт §2.
- [X] T005 Расширить порт `src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs`: добавить `Task<TelegramSentMessage> SendRichMessageAsync(TelegramUserId, TelegramRichMessage, IReadOnlyList<IReadOnlyList<TelegramButton>>? keyboard, CancellationToken)` и `Task<Result> TryEditRichMessageAsync(TelegramUserId, int messageId, TelegramRichMessage, CancellationToken)`; существующие методы сохранить без изменений (используются `/project`, `/link`, `/status`, `/unlink`, ошибками). (Depends on T003, T004.) Контракт §1. Цитаты `data-model.md` `TelegramRichMessage`, `TelegramButtonStyle`.

**Checkpoint**: Foundation ready — user story implementation can now begin

---

## Phase 3: User Story 1 - Компактная строка задачи без проекта (Priority: P1) 🎯 MVP (часть)

**Goal**: Строка задачи в `/tasks` не содержит название проекта; заголовок по-прежнему называет проект и счётчики. (spec US1; FR-001, FR-002, FR-003, FR-016, FR-019.)

**Independent Test**: `/tasks` → ни одна строка не содержит проект; заголовок называет проект и счётчики; длинное название не ломает строку. `dotnet test --filter ...US1`; quickstart S1.

### Tests for User Story 1 (write first, expect failure)

- [X] T006 [P] [US1] Unit `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: строка/параграф задачи **не содержит** название проекта; `TaskListRenderer.MapAndSort(tasks)` без карты имён проектов; заголовок сохраняет проект и счётчики; `TaskManagementOptions.MaxTitleLength` и обрезка длинного названия. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListView.Items`, `TaskListView.ProjectName`, `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`; контракт §1.1–§1.2.
- [X] T007 [US1] Integration `TaskListTests`/`TasksFilteredByProjectTests` in `tests/TodoistBot.IntegrationTests/`: `/tasks` (WireMock `GET /api/v1/tasks` + `GET /api/v1/projects`) → строки без проекта, заголовок с проектом/счётчиками; per-user; фильтр проекта не сломан. (Depends T006/T010.) Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListView.ProjectName`, `TaskListView.Items`, `ProjectMessages.InboxName`.

### Implementation for User Story 1

- [X] T008 [US1] `TaskListView.TaskListItem` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: удалить `ProjectName`; остальные поля `TaskListItem`/`TaskListView` не менять. Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityEmoji`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`.
- [X] T009 [US1] `TaskListRenderer.MapAndSort` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: убрать параметр `projectNames` и `ResolveProjectName`; строка задачи — без проекта; заголовок (`Проект «X».` / `Задачи: N. Показаны X–Y.`) сохранить. (Depends T008.) Цитаты `data-model.md` `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName` (удалено), `TaskListView.ProjectName`, `TaskListView.Items`.
- [X] T010 [US1] `TasksCommandHandler` in `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`: обновить вызов `_renderer.MapAndSort(filtered)` (без словаря имён); заголовок берёт `ProjectName`/`IsInbox` из `TaskListView` (фича 005) без изменений. (Depends T009.) Цитаты `data-model.md` `TaskListView.ProjectName`, `TaskListView.IsInbox`, `ProjectMessages.InboxName`.

**Checkpoint**: US1 testable independently (строка без проекта).

---

## Phase 4: User Story 2 - Приоритет-эмодзи перед названием (Priority: P1)

**Goal**: Приоритет отображается цветным эмодзи **перед названием**; два эмодзи (приоритет и действие) не стоят рядом; текстовых `P1–P4` нет. (spec US2; FR-004, FR-005.)

**Independent Test**: `/tasks` с задачами P1–P4 → эмодзи `🔴/🟠/🔵/⚪` перед названием, без `P1–P4`; действие ✅ в конце. quickstart S2. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T011 [P] [US2] Unit `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: `TaskListItem.PriorityEmoji` = 🔴/🟠/🔵/⚪ для API `priority` 4/3/2/1 (cite `data-model.md` `TaskListItem.PriorityEmoji`, `TaskListItem.PrioritySortKey`); эмодзи стоит **перед** названием; `P1–P4` в строке отсутствуют; одинаковый приоритет → одинаковый эмодзи. Контракт §1.2.
- [X] T012 [US2] Integration `TaskListTests` in `tests/TodoistBot.IntegrationTests/`: `/tasks` отображает эмодзи приоритета перед названием, `P1–P4` не выводятся. (Depends T011/T014.) Цитаты `data-model.md` `TaskListItem.PriorityEmoji`, `TaskListItem.Title`.

### Implementation for User Story 2

- [X] T013 [US2] `TaskListView.TaskListItem` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`: переименовать `PriorityLabel` → `PriorityEmoji` (тип `string`). (Depends T009.) Цитата `data-model.md` `TaskListItem.PriorityEmoji`.
- [X] T014 [US2] `TaskListRenderer` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: маппинг приоритета в эмодзи (`P1`→🔴, `P2`→🟠, `P3`→🔵, `P4`→⚪; `prioritySortKey = 5 - apiPriority` сохраняется) в одном месте; в строке вывести **эмодзи перед названием** (`N. <эмодзи> <название> · <срок>`), текстовую метку `P1–P4` не выводить. (Depends T013.) Цитаты `data-model.md` `TaskListItem.PriorityEmoji`, `TaskListItem.PrioritySortKey`, `TodoistTask.Priority`, `TaskManagementOptions.MaxTitleLength`; контракт §1.2.
- [X] T015 [US2] Повторный прогон `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs` — приоритет-эмодзи и позиция перед названием; отсутствие `P1–P4`; одинаковый приоритет → одинаковый эмодзи. (Depends T014.) Цитаты `data-model.md` `TaskListItem.PriorityEmoji`, `TaskListItem.Title`.

**Checkpoint**: US2 testable independently (приоритет-эмодзи перед названием).

---

## Phase 5: User Story 3 - Сортировка: срок выше, затем новые (Priority: P1)

**Goal**: Сначала задачи со сроком (по возрастанию срока), затем без срока (по убыванию даты создания, самая новая выше); при равенстве — `P1`→`P4`, затем название; задача без `added_at` — в конце группы. (spec US3; FR-006…FR-009a.)

**Independent Test**: набор с задачами со сроком и без, разные `added_at` → порядок «со сроком ↑ → без срока (новые ↓); равенство → важность → название»; без `added_at` — в конце. quickstart S3. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T016 [P] [US3] Unit `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: порядок «со сроком ↑ → без срока (по `TodoistTask.AddedAt` ↓)»; задача со сроком выше более новой без срока; равенство срока/даты → `PrioritySortKey` ↑, затем название; `AddedAt == null` → в конце группы; одинаковый результат на соседних страницах. Цитаты `data-model.md` `TodoistTask.AddedAt`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`, `TaskListItem.Title`; контракт §1.5.
- [X] T017 [P] [US3] Integration `TaskListTests` in `tests/TodoistBot.IntegrationTests/TaskListTests.cs`: WireMock отдаёт `added_at`; `/tasks` порядок end-to-end (срок ↑ → новые ↓); отсутствие `added_at` не ломает порядок/выдачу. Цитаты `data-model.md` `TodoistTask.AddedAt`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`.

### Implementation for User Story 3

- [X] T018 [US3] `TodoistTask` in `src/TodoistBot.Application/Abstractions/TodoistTask.cs`: добавить `DateTimeOffset? AddedAt`. (Depends T001.) Цитата `data-model.md` `TodoistTask.AddedAt`.
- [X] T019 [US3] `TodoistApiClient` in `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`: добавить `added_at` в `TaskDto` (`DateTimeOffset?`) и маппинг в `MapTask` → `TodoistTask.AddedAt` (отсутствие/некорректное значение → `null`). (Depends T018.) Цитата `data-model.md` `TodoistTask.AddedAt`; contract §1.5.
- [X] T020 [US3] `TaskListRenderer.CompareItems`/`MapAndSort` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: порядок «наличие срока → срок ↑ → `AddedAt` ↓ (null в конец группы) → `PrioritySortKey` ↑ → название → `TaskId`». (Depends T014, T018.) Цитаты `data-model.md` `TodoistTask.AddedAt`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`, `TaskListItem.TaskId`, `TaskListItem.Title`; контракт §1.5.

**Checkpoint**: US3 testable independently (порядок).

---

## Phase 6: User Story 4 - Эмодзи-действие завершения в строке задачи (Priority: P1)

**Goal**: `/tasks` отправляется как Telegram Rich Message; у каждой активной задачи — инлайн-эмодзи ✅ с `callback_data` `td:tasks:done:<taskId>` в её строке; «Показать ещё» — кнопка-строка; завершение/пагинация редактируют rich-сообщение; при недоступности rich — деградация к plain-тексту с клавиатурой. (spec US4; FR-010…FR-015.)

**Independent Test**: `/tasks` → rich-сообщение, по одному ✅ на задачу (без «Выполнить N»); нажатие завершает именно свою задачу; «Показать ещё» работает; fallback. quickstart S4/S9. `dotnet test --filter ...US4`.

### Tests for User Story 4 (write first, expect failure)

- [X] T021 [P] [US4] Unit `RichMessageHtmlBuilderTests` in `tests/TodoistBot.UnitTests/Tasks/RichMessageHtmlBuilderTests.cs` (new): нейтральная модель → HTML (`<p>`, `<tg-button type="callback_data" data="…" style="link">✅</tg-button>`, `<tg-button-row>`); экранирование `&`, `<`, `>`, `"`; стили; отсутствие секретов/URL в данных; лимиты не нарушаются. (Depends T003/T004/T023.) Цитаты `data-model.md` `TelegramRichMessage`, `TelegramRichAction.CallbackData`, `TelegramRichAction.Label`, `TelegramButtonStyle`, `TelegramRichButtonRow`; контракт `contracts/telegram-rich-message.md` §2–§3.
- [X] T022 [P] [US4] Unit `TaskListRendererTests` in `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: `Render` → `RenderedTaskList.Message` (`TelegramRichMessage`): ровно одно инлайн-действие на активную задачу с `callback_data` `td:tasks:done:<TaskId>` и `Label` = ✅, отсутствие `Выполнить N`, «Показать ещё» как `TelegramRichButtonRow` при наличии следующей страницы, глобальная нумерация, завершённая задача без действия (отметка отличается от ✅), обрезка названия. (Depends T003/T020.) Цитаты `data-model.md` `RenderedTaskList.Message`, `RenderedTaskList.FallbackText`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TelegramRichButtonRow`, `TaskListItem.TaskId`, `TaskListItem.IsCompleted`, `TaskManagementOptions.PageSize`; контракт §1.2/§2/§1.3.
- [X] T023 [P] [US4] Unit handlers `TasksCommandHandlerTests`/`TasksPageCallbackHandlerTests`/`CompleteTaskCallbackHandlerTests` in `tests/TodoistBot.UnitTests/Tasks/`: отправка/редактирование rich-сообщения; идемпотентность; `TaskErrors.ViewExpired`/`TaskErrors.NotInView`/`TaskErrors.TaskNotFound`; деградация при ошибке rich (`telegram.edit_failed`) без потери подтверждения; сохранение `TaskListView.*` в снимке. (Depends T003–T005.) Цитаты `data-model.md` `TelegramRichMessage`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.Items`, `TaskListItem.IsCompleted`; контракт `contracts/task-list-rendering.md` §4.
- [X] T024 [US4] Integration `TaskCompletionTests` in `tests/TodoistBot.IntegrationTests/TaskCompletionTests.cs`: завершение через инлайн-действие (WireMock `POST /api/v1/tasks/{id}/close` + Testcontainers) — закрывается ровно одна задача; сообщение обновляется (исчезает/помечается, действие убирается); устаревшее/повторное нажатие безопасно; без секретов. (Depends T026–T028.) Цитаты `data-model.md` `TelegramRichAction.CallbackData`, `TaskListItem.IsCompleted`, `TaskListView.MessageId`; контракт §2/§4.

### Implementation for User Story 4

- [X] T025 [US4] `TelegramMessageSender` in `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs`: реализовать `SendRichMessageAsync` (`SendRichMessage` с `InputRichMessage { Html = ... }`, вернуть `MessageId`) и `TryEditRichMessageAsync` (`EditMessageText` c `richMessage`, ожидаемые ошибки → `Result`); при `ApiRequestException` — fallback к `SendTextWithKeyboardAsync`/`TryEditTextWithKeyboardAsync`. (Depends T005/T026.) Контракт `contracts/telegram-rich-message.md` §3/§4.
- [X] T026 [P] [US4] `RichMessageHtmlBuilder` in `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs` (new): нейтральная модель → HTML с экранированием (`&`→`&amp;`, `<`→`&lt;`, `>`→`&gt;`, `"`→`&quot;`); fallback-билдер (plain-текст + `IReadOnlyList<IReadOnlyList<TelegramButton>>` с «Выполнить N»/«Показать ещё»). (Depends T003/T004.) Контракт §2.
- [X] T027 [US4] `TaskListRenderer.Render` + `RenderedTaskList` in `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: вернуть `RenderedTaskList(TelegramRichMessage Message, string FallbackText)`; параграф на задачу (`N. <эмодзи> <название> · <срок>` + инлайн `TelegramRichAction("✅", TaskCallbackData.BuildDone(TaskId), Link)`), `TelegramRichButtonRow` с «Показать ещё» (`TaskCallbackData.More`) при наличии страницы; заголовок сохранить; завершённая задача — без действия, отдельная отметка. (Depends T003/T013/T020.) Цитаты `data-model.md` `RenderedTaskList.Message`, `RenderedTaskList.FallbackText`, `TelegramRichMessage`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TelegramRichButtonRow`, `TelegramRichButton`, `TelegramButtonStyle`, `TaskListItem.TaskId`, `TaskListItem.IsCompleted`, `TaskListView.Items`, `TaskListView.PageIndex`, `TaskManagementOptions.PageSize`; контракт §1–§3.
- [X] T028 [US4] Handler wiring in `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`, `src/.../Tasks/List/TasksPageCallbackHandler.cs`, `src/.../Tasks/Complete/CompleteTaskCallbackHandler.cs`: `/tasks` — `_messageSender.SendRichMessageAsync(...)`; «Показать ещё»/завершение — `TryEditRichMessageAsync(...)` + существующая fallback-ветка подтверждения; семантика завершения (`TodoistTaskAccess`, проверка по снимку, `POST /close`, `with { IsCompleted = true }`, per-user lock) не меняется. (Depends T025–T027.) Цитаты `data-model.md` `RenderedTaskList.Message`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`, `TaskListView.OwnerTelegramUserId`, `TaskListItem.IsCompleted`; контракт §4.
- [X] T029 [US4] Test doubles `tests/TodoistBot.IntegrationTests/Infrastructure/RecordingTelegramMessageSender.cs` и `tests/TodoistBot.UnitTests/TestDoubles/TestDoubles.cs`: реализовать новые методы `ITelegramMessageSender` (запись rich-сообщений и правок, `FailEdits`), сохранить существующее поведение. (Depends T005.) Цитаты `data-model.md` `TelegramRichMessage`, `RenderedTaskList.Message`.

**Checkpoint**: US4 testable independently (инлайн-действие + rich-сообщение + fallback).

---

## Phase 7: User Story 5 - Устойчивость и совместимость формата (Priority: P3)

**Goal**: Изменения формата/порядка не ломают сценарии `/tasks`: пусто, длинные значения, отсутствие `added_at`, ошибки/недоступность Todoist, изоляция, отсутствие секретов, деградация. (spec US5; FR-016…FR-022.)

**Independent Test**: набор отказов/границ (пусто, длинные значения, нет/недействительная привязка, ошибка/таймаут/лимит Todoist, задача без `added_at`, чужой пользователь, fallback) → корректное поведение и понятное RU-сообщение. quickstart S7/S9. `dotnet test --filter ...US5`.

### Tests for User Story 5 (write first, expect failure)

- [X] T030 [P] [US5] Unit edge cases `TaskListRendererTests`/`CompleteTaskCallbackHandlerTests`/`TasksPageCallbackHandlerTests` in `tests/TodoistBot.UnitTests/Tasks/`: пустой список → сообщение MVP 3 + `/add`/`/project`; длинные название/срок корректны; неизвестный `TodoistTask.Priority` → безопасный эмодзи; `AddedAt == null`; устаревшее/повторное действие; `Result`+RU; без секретов. Цитаты `data-model.md` `TaskListItem.PriorityEmoji`, `TodoistTask.AddedAt`, `TaskListItem.IsCompleted`, `TaskManagementOptions.MaxTitleLength`, `ProjectMessages.InboxName`.
- [X] T031 [P] [US5] Unit isolation/privacy `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.UnitTests/Logging/SensitiveDataDestructuringPolicyTests.cs`: формат/порядок/действия изолированы по `User.TelegramUserId`; нельзя завершить чужое; в callback/логах нет токенов/секретов/содержимого; `TelegramRichAction.CallbackData` не содержит секретов. Цитаты `data-model.md` `TelegramRichAction.CallbackData`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TodoistTask.Content`; контракт §5.
- [X] T032 [US5] Integration failure/degradation `tests/TodoistBot.IntegrationTests/TaskFailureTests.cs` + `TaskListTests.cs` + `TaskLogsPrivacyTests.cs`: нет привязки → `/link` без Todoist; 401→refresh→`RelinkRequired`; 403→`InsufficientScope`; 429/5xx/timeout → понятное RU; пустой список; fallback при недоступности rich; нет частичного списка/секретов; порядок и фильтр не теряются. (Depends T024/T028.) Цитаты `data-model.md` `TodoistTask.AddedAt`, `TaskListView.*`, `Result`.

**Checkpoint**: All user stories should now be independently functional

---

## Phase 8: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect multiple user stories

- [X] T033 [P] Update `/help` `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` + `/start` `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: `/tasks` показывает активные задачи проекта-эмодзи приоритета перед названием, завершение — нажатием эмодзи в строке, порядок «со сроком выше; внутри — новые выше»; RU; без секретов. (spec FR-022.)
- [X] T034 [P] Unit tests for `/help`,`/start` `tests/TodoistBot.UnitTests/Commands/HelpCommandHandlerTests.cs`, `tests/TodoistBot.UnitTests/Commands/StartCommandHandlerTests.cs`: тексты отражают формат и порядок; RU; `/link`; ничего лишнего. (Depends T033.)
- [X] T035 [P] Documentation reconciliation (без правки прежних фич): подтвердить `contracts/task-list-rendering.md`, `contracts/telegram-rich-message.md`, `plan.md`, `research.md` R-13/R-14/R-15, spec **FR-023** фиксируют переопределение MVP3-FR-010/FR-012/FR-015/FR-017 + фича005-FR-007/FR-008; поправок конституции нет; новых пакетов/миграций/полей БД нет. `specs/006-task-list-format/`.
- [X] T036 [P] Full `dotnet test -c Release`; analyzers/nullable без предупреждений; отсутствие `!`/`#pragma` без обоснования; скан на секреты; подтвердить отсутствие изменений вне `Application/Todoist/Tasks`, `Application/Abstractions`, `Infrastructure/Todoist/TodoistApiClient.cs`, `Bot/Messaging`, `Commands/{Help,Start}`, tests, specs/006. (Depends all.)
- [ ] T037 Run quickstart validation `specs/006-task-list-format/quickstart.md` scenarios S1–S9 + `dotnet test --filter`; проверить контракты; проверить, что каждый constrained `data-model.md`-field имеет цитату в задачах; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T036.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует все истории.
- **User Stories (Phase 3+)**: зависят от Foundational; US1→US2→US3→US4 последовательно (общий файл `TaskListRenderer`, разные аспекты; не параллелить); US5 — после US1–US4.
- **Polish (Phase 8)**: после всех историй.

### Concrete blocking

- T003/T004 → T005; T003/T004 → T021/T026/T027; T005 → T025/T029.
- T008 (TaskListView) → T009 (MapAndSort без проекта) → T010/T013; T013 → T014 → T020 → T027.
- T018 → T019 → T020 → T027.
- T025/T026/T027 → T028 → T024; T028 → T032.
- US1–US4 правки `TaskListRenderer` — строго последовательно (T009 → T014 → T020 → T027).

### Within Each User Story

- Tests (T006/T007, T011/T012, T016/T017, T021–T024, T030–T032) пишутся первыми и должны падать.
- Models/abstractions → renderer/transport → handler wiring → integration.
- Story complete before moving to the next priority.

### Parallel Opportunities

- Phase 1: T002 ∥ T001.
- Phase 2: T003 ∥ T004; T005 после них.
- US4: T021 ∥ T022 ∥ T023; T025 ∥ T026.
- Polish: T033 ∥ T035 ∥ T036 (после историй); T034 после T033.
- Разные истории — разными людьми **нельзя** параллелить из-за общего `TaskListRenderer`; параллелить можно только тесты и независимые файлы.

---

## Parallel Example: User Story 4

```text
# Tests first (parallel, different files):
T021 RichMessageHtmlBuilderTests ; T022 renderer→rich tests ; T023 handler rich/fallback tests

# Then implementation:
T025 TelegramMessageSender (rich) ; T026 RichMessageHtmlBuilder ; T027 TaskListRenderer.Render ; T028 handler wiring
```

---

## Implementation Strategy

### MVP First

1. Phase 1 Setup → 2. Phase 2 Foundational → 3. Phase 3 US1 (нет проекта) + Phase 4 US2 (эмодзи перед названием) + Phase 5 US3 (порядок) дают уже полезный формат/порядок в текущем (plain) варианте; 4. Phase 6 US4 (rich + инлайн ✅) завершает целевой формат; 5. **STOP and VALIDATE** quickstart S1–S9.

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. +US1 (нет проекта) → test → demo
3. +US2 (приоритет перед названием) → test → demo
4. +US3 (порядок срок/новизна) → test → demo
5. +US4 (rich-сообщение + инлайн ✅ + fallback) → test → demo
6. +US5 (устойчивость) → test → demo
7. +Polish (help/start, docs, full test, quickstart)

### Parallel Team Strategy

Setup + Foundational вместе; затем US1→US2→US3→US4 последовательно (общий renderer), тесты и независимые файлы — параллельно; US5 и Polish — в конце.

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T037); no unresolved references. No new constrained fields introduced beyond `TodoistTask.AddedAt`; nothing new persisted.

- `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistTask.AddedAt`
- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName` (удалено), `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityEmoji`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TelegramRichMessage`, `TelegramRichParagraph`, `ITelegramRichInline`, `TelegramRichText`, `TelegramRichAction`, `TelegramRichAction.Label`, `TelegramRichAction.CallbackData`, `TelegramRichButtonRow`, `TelegramRichButton`, `TelegramRichButton.CallbackData`, `TelegramButtonStyle`, `RenderedTaskList.Message`, `RenderedTaskList.FallbackText`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`, `TaskManagementOptions.ViewLifetimeMinutes`
- `ProjectMessages.InboxName`, `TodoistErrors.*`, `TaskErrors.*`, `Result`

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- US1–US4 — фасеты одного формата; правки `TaskListRenderer` последовательны (не параллельны), тесты независимы
- Verify tests fail before implementing
- Commit after each task or logical group (RU commit messages per constitution)
- Stop at any checkpoint to validate story independently
- Tests required by constitution VII; "tests optional" in speckit template is overridden
