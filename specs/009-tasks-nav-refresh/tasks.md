# Tasks: Навигация по страницам, приглушённый срок и кнопка обновления списка

**Input**: Design documents from `/specs/009-tasks-nav-refresh/`

**Prerequisites**: plan.md (required), spec.md (required for user stories), research.md, data-model.md, contracts/

**Tests**: Included — принцип VII конституции (NON-NEGOTIABLE) требует unit- и интеграционных тестов; пункт шаблона «tests optional» перекрывается конституцией. Стек: `xUnit` + `NSubstitute` + `FluentAssertions`; интеграция `Testcontainers` (PostgreSQL) + `WireMock.Net`. Ограничения: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, без `!`/`#pragma` без обоснования.

**Organization**: Задачи сгруппированы по пользовательским историям (US1–US4; приоритеты P1→P3 из spec.md). **Общие файлы (правки последовательны, не параллельны):**
- `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs` — правят T007 (US1, строка навигации), T014 (US2, приглушённый срок), T019 (US3, строка «Обновить» + `RenderNotice`);
- `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs` — правят T005 (US1), T011 (US2), T024 (US4);
- `src/TodoistBot.Application/Todoist/Tasks/Common/TaskCallbackData.cs` — T002 (foundational, page+refresh);
- `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs` — T004 (US1), T015 (US3).

**Canonical constraints**: Все ограничения полей — в [data-model.md](data-model.md); навигация/обновление и callback — [contracts/tasks-list-navigation.md](contracts/tasks-list-navigation.md); модель rich-сообщения и формат строки — [contracts/telegram-rich-message.md](contracts/telegram-rich-message.md); решения — [research.md](research.md). Пользовательские тексты — на русском; `Result`/`Result<T>` для ожидаемых ошибок (принцип VI); per-`TelegramUserId` изоляция + сериализация (принципы II/III); **новых таблиц/миграций/команд/endpoint-ов/пакетов нет**; `PageSize` = 20 без изменений; прежние спецификации/конституция не редактируются; Domain не меняется.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Include exact file paths in descriptions

## Path Conventions

- Single solution at repo root; source `src/`, tests `tests/`.
- Срез `/tasks`: `src/TodoistBot.Application/Todoist/Tasks/{Common,List,Complete}/`; абстракции `src/TodoistBot.Application/Abstractions/`; маршрутизация `src/TodoistBot.Application/Routing/`; DI `src/TodoistBot.Application/DependencyInjection.cs`; тексты команд `src/TodoistBot.Application/Commands/`; Bot-транспорт `src/TodoistBot.Bot/Messaging/`.
- Tests: `tests/TodoistBot.UnitTests/{Tasks,Commands,Tenancy}/`, `tests/TodoistBot.IntegrationTests/`.
- **Никаких** новых проектов, пакетов, миграций, команд/`BotCommands`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Проверить baseline и подтвердить существующие точки расширения; фича локализована в существующих слоях.

- [X] T001 Verify `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; `dotnet build -c Release` + `dotnet test -c Release` baseline зелёный без предупреждений. Подтвердить точки расширения: `TelegramRichMessage`/`TelegramRichText`/`TelegramRichBold`/`TelegramRichAction`, `RichMessageHtmlBuilder`, `TaskCallbackData`, `TaskListView`/`TaskListItem`, `TaskListRenderer.Render`, `TasksCommandHandler`, `TasksPageCallbackHandler`, `CallbackDispatcher`, `Application/DependencyInjection.cs`, `TasksMessages`, `HelpMessages`/`StartMessages`, `MemoryTaskListViewStore`. Цитаты `data-model.md` `TelegramRichMessage`, `TaskCallbackData`, `TaskListView`, `TaskListItem`, `TaskListSnapshot`; research R-01…R-12; spec FR-001…FR-027.

**Checkpoint**: Baseline green; ничего нового не скаффолдить.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Общие низкоуровневые примитивы (callback-данные и тексты), используемые более чем одной историей.

**⚠️ CRITICAL**: US1 и US3 не начинать до завершения этой фазы; US2 от этой фазы не зависит

- [X] T002 [P] `TaskCallbackData` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskCallbackData.cs`: добавить `PagePrefix = "td:tasks:page:"`, `BuildPage(int index ≥ 0)` / `TryParsePage(string, out int)` / `IsPage(string)`; `Refresh = "td:tasks:refresh"` / `IsRefresh(string)`. Сохранить `More`/`IsMore` как legacy (`More → PageIndex + 1`), `done`/`reopen` без изменений; все значения ≤ 64 байт, без секретов. Цитаты `data-model.md` `TaskCallbackData` (`page`, `refresh`, `more`); research R-01/R-02/R-08; контракт `contracts/tasks-list-navigation.md` §2. (Блокирует US1, US3.)
- [X] T003 [P] `TasksMessages` в `src/TodoistBot.Application/Todoist/Tasks/List/TasksMessages.cs`: добавить `FirstPage = "Это первая страница."`, `Refreshed = "Список обновлён."`, `RefreshFailed = "Не удалось обновить список. Отправьте /tasks, чтобы обновить."`; `LastPage`/`PageUpdated`/`PageFailed`/`EmptyInProject` не менять; RU, без секретов. Цитаты `data-model.md` `TasksMessages.FirstPage`, `TasksMessages.Refreshed`, `TasksMessages.RefreshFailed`. (Блокирует US1, US3.)

**Checkpoint**: Callback-данные и тексты готовы — US1/US3 can begin

---

## Phase 3: User Story 1 - Переход назад по страницам списка (Priority: P1) 🎯 MVP

**Goal**: «‹ Назад» рядом с «Показать ещё»; первая страница без «назад», последняя без «Показать ещё»; переход на один шаг по тому же списку; сообщение обновляется на месте. (spec US1; FR-001…FR-006, FR-024.)

**Independent Test**: проект с >20 задачами → первая страница только «Показать ещё»; средняя — обе; последняя — только «‹ Назад»; пролистать вперёд N и назад N → тот же состав/порядок/счётчики, без повторов; новое сообщение не отправляется. quickstart T1–T2. `dotnet test --filter ...US1`.

### Tests for User Story 1 (write first, expect failure)

- [X] T004 [P] [US1] Unit `TaskCallbackDataTests` в `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs`: `BuildPage`/`TryParsePage` (0, положительные, `index < 0` → исключение; пустое/нечисловое/отрицательное → `false`), `IsPage`; legacy `More`/`IsMore` по-прежнему распознаётся. Цитаты `data-model.md` `TaskCallbackData` (`page`, `more`); контракт `contracts/tasks-list-navigation.md` §2.
- [X] T005 [P] [US1] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: при 45 задачах (PageSize 20) первая страница — «Показать ещё» без «‹ Назад»; средняя — обе; последняя — «‹ Назад» без «Показать ещё»; одна страница — ни одной; callback-данные страниц равны `td:tasks:page:<N>`; fallback содержит кнопки навигации. Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`, `TaskCallbackData` (`page`); контракт §1.
- [X] T006 [P] [US1] Unit `TasksPageCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/TasksPageCallbackHandlerTests.cs`: переход вперёд/назад меняет `PageIndex` и перерисовывает тот же `MessageId`; клампинг к `[0, totalPages-1]`; краевой/устаревший target == текущей странице → ответ `TasksMessages.FirstPage`/`TasksMessages.LastPage` без перерисовки; устаревший/чужой снимок → `ViewExpired` (сети к Todoist нет); ошибка edit → `PageFailed`, `PageIndex` не меняется; legacy `td:tasks:more` → следующая страница. Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.MessageId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.Items`, `TasksMessages.FirstPage`, `TasksMessages.LastPage`, `TasksMessages.PageUpdated`; контракт §3.

### Implementation for User Story 1

- [X] T007 [US1] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: вычислить `totalPages = max(1, ceil(Items.Count / PageSize))` и `safePage = clamp(PageIndex, 0, totalPages-1)`; в строку кнопок навигации добавить «‹ Назад» → `TaskCallbackData.BuildPage(safePage-1)` при `safePage > 0` и «Показать ещё» → `TaskCallbackData.BuildPage(safePage+1)` при `safePage < totalPages-1`; счётчики заголовка — от `safePage`; в fallback — те же кнопки навигации. (Depends T002.) Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskManagementOptions.PageSize`, `TaskCallbackData` (`page`), `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; research R-01/R-07; контракт §1.
- [X] T008 [US1] `TasksPageCallbackHandler` в `src/TodoistBot.Application/Todoist/Tasks/List/TasksPageCallbackHandler.cs`: заменить относительный «Показать ещё» на навигацию по абсолютной странице — парсить `TryParsePage` (или legacy `IsMore` → `PageIndex+1`), клампить к `[0, totalPages-1]`; при совпадении с текущей — ответ `TasksMessages.FirstPage`/`TasksMessages.LastPage` без редактирования; иначе `Render(view { PageIndex = target })` → `TryEditRichMessageAsync(тот же MessageId)` → `Save` → `PageUpdated`; проверки `MessageId`/снимка/аккаунта и обработку ошибки edit сохранить. (Depends T002, T003, T007.) Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`, `TasksMessages.FirstPage`, `TasksMessages.LastPage`, `TasksMessages.PageUpdated`; research R-01/R-02; контракт §3.
- [X] T009 [US1] Integration `TaskListTests` в `tests/TodoistBot.IntegrationTests/TaskListTests.cs`: WireMock отдаёт >20 задач; навигация «вперёд N → назад N» возвращает тот же состав/порядок/счётчики; сообщение редактируется (новое не отправляется). (Depends T007/T008.) Цитаты `data-model.md` `TaskListView.PageIndex`, `TaskListView.Items`, `TaskListView.MessageId`.

**Checkpoint**: US1 testable independently (двунаправленная навигация).

---

## Phase 4: User Story 2 - Срок задачи не сливается с названием (Priority: P1)

**Goal**: Срок (дата/«Без срока») — второстепенным стилем (`<i>`), отличным от названия; название — главный акцент (жирное для `P1`/`P2`). (spec US2; FR-007…FR-011, FR-021.)

**Independent Test**: строка задачи → срок в `TelegramRichMuted` (`<i>`), название — `TelegramRichBold`/`TelegramRichText`; разделитель ` · ` сохранён; fallback читаем. quickstart T3. `dotnet test --filter ...US2`.

### Tests for User Story 2 (write first, expect failure)

- [X] T010 [P] [US2] Unit `RichMessageHtmlBuilderTests` в `tests/TodoistBot.UnitTests/Tasks/RichMessageHtmlBuilderTests.cs`: `TelegramRichMuted` рендерится как `<i>…</i>`; пользовательский текст внутри экранируется (`&`, `<`, `>`); существующие `<b>`/`<tg-button>` не меняются. Цитаты `data-model.md` `TelegramRichMuted`, `TelegramRichText`, `TelegramRichBold`; контракт `contracts/telegram-rich-message.md` §1.
- [X] T011 [P] [US2] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: строка задачи содержит инлайн `TelegramRichMuted` со сроком и `TelegramRichBold`/`TelegramRichText` с названием, разделитель ` · `; для `P1`/`P2` название жирное, срок — нет; «Без срока» тоже `Muted`. Цитаты `data-model.md` `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TelegramRichMuted`, `RenderedTaskList.Message`; контракт §2.

### Implementation for User Story 2

- [X] T012 [P] [US2] `TelegramRichMessage.cs` в `src/TodoistBot.Application/Abstractions/TelegramRichMessage.cs`: добавить `public sealed record TelegramRichMuted(string Text) : ITelegramRichInline;` (второстепенный срок); прочие элементы не менять. Цитаты `data-model.md` `TelegramRichMuted`, `TelegramRichText`, `TelegramRichBold`; research R-03.
- [X] T013 [US2] `RichMessageHtmlBuilder.BuildHtml` в `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs`: обработать `case TelegramRichMuted muted: html.Append("<i>").Append(EscapeText(muted.Text)).Append("</i>");`; экранирование как у прочих инлайнов. (Depends T012.) Цитаты `data-model.md` `TelegramRichMuted`; research R-03; контракт §1.
- [X] T014 [US2] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: разбить строку на отдельные инлайны — `[отступ?] [чекбокс-действие] " " [TelegramRichBold|TelegramRichText](название) " · " [TelegramRichMuted](срок)`; в fallback-тексте оставить `[отступ]⬜/☑️ <название> · <срок>` (срок не выделять жирным). (Depends T012; sequenced after T007 — общий файл `TaskListRenderer.cs`.) Цитаты `data-model.md` `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.IsBold`, `TelegramRichMuted`, `TelegramRichBold`, `TelegramRichText`, `RenderedTaskList.Message`, `RenderedTaskList.Fallback`; research R-03/R-04; контракт §2/§3.

**Checkpoint**: US2 testable independently (приглушённый срок).

---

## Phase 5: User Story 3 - Кнопка «Обновить список» (Priority: P1)

**Goal**: Кнопка «🔄 Обновить» на всех страницах; нажатие заново грузит задачи текущего проекта и редактирует **то же** сообщение; пусто → уведомление; ошибка → список сохраняется. (spec US3; FR-012…FR-019.)

**Independent Test**: `/tasks` → изменить задачи на стороне Todoist → «🔄 Обновить» → сообщение обновилось на месте, новых сообщений нет; пусто → `/add`/`/project`; ошибка → список цел. quickstart T4–T6. `dotnet test --filter ...US3`.

### Tests for User Story 3 (write first, expect failure)

- [X] T015 [P] [US3] Unit `TaskCallbackDataTests` в `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs`: `IsRefresh("td:tasks:refresh")` истинно, прочие — ложно; значение ≤ 64 байт; без секретов. Цитаты `data-model.md` `TaskCallbackData` (`refresh`); контракт `contracts/tasks-list-navigation.md` §2.
- [X] T016 [P] [US3] Unit `TasksRefreshCallbackHandlerTests` в `tests/TodoistBot.UnitTests/Tasks/TasksRefreshCallbackHandlerTests.cs`: обновление вызывает `TryEditRichMessageAsync` с тем же `MessageId` и **не** вызывает `SendRichMessageAsync`/`SendTextWithKeyboardAsync`; снимок перезаписывается (новые `Items`, `PageIndex` клампится); пусто → `RenderNotice` + `EmptyInProject`, снимок удаляется; ошибка загрузки → ответ RU, список не перерисовывается; чужой аккаунт/устаревший снимок → `ViewExpired`. Цитаты `data-model.md` `TaskListView.MessageId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListSnapshot.Items`, `TaskListSnapshot.ProjectFilterId`, `TaskListSnapshot.ProjectName`, `TaskListSnapshot.IsInbox`, `TasksMessages.Refreshed`, `TasksMessages.RefreshFailed`; контракт §4.
- [X] T017 [US3] Integration `TaskListTests` в `tests/TodoistBot.IntegrationTests/TaskListTests.cs`: `/tasks`, затем WireMock меняет состав задач; «🔄 Обновить» показывает актуальный состав в том же сообщении; число сообщений не растёт. (Depends T019/T020/T021.) Цитаты `data-model.md` `TaskListView.MessageId`, `TaskListSnapshot.Items`.

### Implementation for User Story 3

- [X] T018 [US3] `TaskListLoader` — новый файл `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListLoader.cs` (`LoadAsync(TelegramUserId, TodoistAccessContext, CancellationToken) → Result<TaskListSnapshot>`); вынести логику `TasksCommandHandler.LoadTasksAsync` (задачи + проекты, эффективный проект, `TaskProjectFilter`, `renderer.MapAndSort`); `TasksCommandHandler` в `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs` перевести на loader (поведение `/tasks` не меняется). (Depends T001.) Цитаты `data-model.md` `TaskListSnapshot.Items`, `TaskListSnapshot.ProjectFilterId`, `TaskListSnapshot.ProjectName`, `TaskListSnapshot.IsInbox`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`; research R-06.
- [X] T019 [US3] `TaskListRenderer.Render` в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`: добавить строку с кнопкой «🔄 Обновить» → `TaskCallbackData.Refresh` (всегда, rich + fallback); добавить `RenderedTaskList RenderNotice(string text)` (один параграф + fallback, без кнопок) для пустого списка после обновления. (Depends T002, T007; sequenced after T014 — общий файл `TaskListRenderer.cs`.) Цитаты `data-model.md` `TaskCallbackData` (`refresh`), `RenderedTaskList.Message`, `RenderedTaskList.Fallback`, `TaskManagementOptions.PageSize`; research R-05; контракт §1.
- [X] T020 [US3] `TasksRefreshCallbackHandler` — новый файл `src/TodoistBot.Application/Todoist/Tasks/List/TasksRefreshCallbackHandler.cs`: `CanHandle = TaskCallbackData.IsRefresh`; снимок по `(TelegramUserId, MessageId)`; в `TodoistTaskAccess.ExecuteAsync` сверить аккаунт снимка и загрузить `TaskListLoader.LoadAsync`; ошибка → RU-ответ (MapError), без перерисовки; пусто → `RenderNotice(EmptyInProject)` + `Remove` снимка; иначе `newView` (обновлённые `Items`/проект, `CreatedAtUtc = now`, `PageIndex` клампится) → `TryEditRichMessageAsync(тот же MessageId)` → `Save` → `Refreshed`. (Depends T002, T003, T018, T019.) Цитаты `data-model.md` `TaskListView.MessageId`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListSnapshot.Items`, `TaskListSnapshot.ProjectName`, `TaskListSnapshot.IsInbox`, `TasksMessages.Refreshed`, `TasksMessages.RefreshFailed`, `TasksMessages.EmptyInProject`; research R-05; контракт §4.
- [X] T021 [US3] `CallbackDispatcher` в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs` и `src/TodoistBot.Application/DependencyInjection.cs`: зарегистрировать `TasksRefreshCallbackHandler` (специфичный до ловушки) и `TaskListLoader`; маршрутизировать `IsRefresh` на новый обработчик. (Depends T020.) Контракт §1; research R-09.

**Checkpoint**: US3 testable independently (обновление на месте).

---

## Phase 6: User Story 4 - Устойчивость и совместимость (Priority: P3)

**Goal**: Пусто/ошибки/изоляция/fallback и справка согласованы; граничные случаи навигации/обновления не ломают список. (spec US4; FR-016, FR-019, FR-024, FR-025, FR-026.)

**Independent Test**: граничные случаи (одна страница, крайние страницы, истёкший снимок, ошибка/лимит/таймаут Todoist, длинные значения, чужой пользователь, fallback) → корректное RU-поведение; `/help`/`/start` отражают навигацию, обновление и приглушённый срок. quickstart T7–T12.

### Tests for User Story 4

- [X] T022 [P] [US4] Isolation `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs` + `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: навигация/обновление изолированы per-user; чужой `MessageId`/аккаунт → `ViewExpired`/`NotInView`; секретов нет. Цитаты `data-model.md` `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`, `TaskListView.TodoistAccountId`.
- [X] T023 [P] [US4] Unit `HelpCommandHandlerTests`/`StartCommandHandlerTests` в `tests/TodoistBot.UnitTests/Commands/`: тексты отражают навигацию назад/вперёд, кнопку «Обновить» и приглушённый срок; RU. (Depends T025.)
- [X] T024 [P] [US4] Unit `TaskListRendererTests` в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`: fallback содержит кнопки навигации и «Обновить»; длинные название/срок не ломают разметку и привязку; `RenderNotice` корректен. Цитаты `data-model.md` `TaskListItem.Title`, `TaskListItem.DueText`, `TaskManagementOptions.MaxTitleLength`, `RenderedTaskList.Fallback`; контракт `contracts/telegram-rich-message.md` §3.
- [X] T025 [P] [US4] `HelpMessages` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs` и `StartMessages` в `src/TodoistBot.Application/Commands/Start/StartMessages.cs`: дополнить упоминанием навигации назад/вперёд, кнопки «🔄 Обновить» и второстепенного срока; прочие формулировки сохранить; RU; без секретов. (spec FR-026; research R-10.)
- [X] T026 [US4] Integration isolation `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`: два пользователя независимо листают/обновляют списки; чужое сообщение не перелистывается/не обновляется. (Depends T008/T020/T022.) Цитаты `data-model.md` `TaskListView.OwnerTelegramUserId`, `TaskListView.MessageId`.

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Финальная консолидация

- [X] T027 [P] Documentation reconciliation (без правки прежних фич): `README.md` отражает навигацию назад/вперёд, приглушённый срок и кнопку «Обновить»; подтвердить, что `plan.md`, `research.md`, `data-model.md`, `contracts/*`, spec FR-027 фиксируют переопределение постраничности (было «только Показать ещё»), дополнение формата строки приглушённым сроком и новую кнопку «Обновить»; поправок конституции нет; новых пакетов/миграций нет.
- [X] T028 [P] Full `dotnet test -c Release` (unit + integration при `RUN_INTEGRATION_TESTS=1`); analyzers/nullable без предупреждений; скан на секреты; подтвердить отсутствие изменений вне `Application/{Abstractions,Commands,Routing,DependencyInjection.cs,Todoist/Tasks}`, `Bot/Messaging/RichMessageHtmlBuilder.cs`, tests, specs/009. (Depends all.)
- [X] T029 Run quickstart validation `specs/009-tasks-nav-refresh/quickstart.md` сценарии T1–T12 на живом боте; проверить, что каждый constrained `data-model.md`-field имеет цитату; убедиться в отсутствии `NEEDS CLARIFICATION`. (Depends T028.)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей — старт немедленно.
- **Foundational (Phase 2)**: зависит от Setup — блокирует US1 и US3.
- **User Stories (Phase 3+)**: US1 → US2 → US3 последовательно по общему `TaskListRenderer.cs` (и `TaskListRendererTests.cs`); US2 не зависит от Foundational (только Setup); US4 — после US1–US3.
- **Polish (Phase 7)**: после всех историй.

### Concrete blocking

- T002 → T007 → T008 → T009 (US1).
- T003 → T008; T003 → T020 (US3).
- T005/T006 зависят от T002; T004 от T002.
- T007 → T014 (общий `TaskListRenderer.Render`).
- T012 → T013, T012 → T014 (US2).
- T014 → T019 (общий `TaskListRenderer.Render`).
- T002 → T019; T018 независим от T007–T014.
- T018/T019 → T020 → T021; T019/T020/T021 → T017.
- T008/T020 → T026; T025 → T023.
- `TaskListRenderer.cs`: T007 → T014 → T019 — **строго последовательно**.
- `TaskListRendererTests.cs`: T005 → T011 → T024 — **последовательно**.
- `TaskCallbackDataTests.cs`: T004 → T015 — **последовательно**.

### Parallel Opportunities

- Phase 1: T001.
- Phase 2: T002 ∥ T003 (разные файлы).
- US1: T004 ∥ T005 ∥ T006 (разные файлы).
- US2: T010 ∥ T011 (разные файлы); T012 ∥ (подготовка) → T013/T014.
- US3: T015 ∥ T016 ∥ T018 (разные файлы); T017 после T019–T021.
- US4: T022 ∥ T023 ∥ T024 ∥ T025 (разные файлы).
- Polish: T027 ∥ T028; T029 после T028.

---

## Parallel Example: User Story 1

```bash
# Тесты US1 (разные файлы):
Task: "Unit callback-страниц в tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs"
Task: "Unit навигации рендера в tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs"
Task: "Unit обработчика страниц в tests/TodoistBot.UnitTests/Tasks/TasksPageCallbackHandlerTests.cs"
```

## Parallel Example: User Story 3

```bash
# Разные файлы:
Task: "Unit refresh callback в tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs"
Task: "Unit обработчика обновления в tests/TodoistBot.UnitTests/Tasks/TasksRefreshCallbackHandlerTests.cs"
Task: "TaskListLoader в src/TodoistBot.Application/Todoist/Tasks/Common/TaskListLoader.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 Setup → 2. Phase 2 Foundational (callback + тексты) → 3. Phase 3 US1 (навигация назад) — 4. **STOP and VALIDATE**: quickstart T1–T2.

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. +US1 (навигация назад) → test → demo (MVP)
3. +US2 (приглушённый срок) → test → demo
4. +US3 (кнопка «Обновить») → test → demo
5. +US4 (устойчивость/справка/isolation) → test → demo
6. +Polish (README, full test, quickstart)

### Suggested MVP scope

US1 (двунаправленная навигация) — самый маленький независимый инкремент. US2 и US3 — тоже P1 (прямые запросы пользователя); рекомендуется сразу после US1, так как вместе покрывают исходный запрос целиком.

---

## Constrained-field citations (data-model.md)

Every constrained field below has an explicit `data-model.md` + `Entity.field` citation in at least one implementing task (T001–T029); no unresolved references. No new persisted constrained fields introduced; nothing new stored in DB.

- `TelegramRichMuted`, `TelegramRichText`, `TelegramRichBold`, `TelegramRichAction`
- `TaskListSnapshot.Items`, `TaskListSnapshot.ProjectFilterId`, `TaskListSnapshot.ProjectName`, `TaskListSnapshot.IsInbox`
- `TaskCallbackData` (`page`, `refresh`, `more`)
- `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListView.ProjectFilterId`, `TaskListView.ProjectName`, `TaskListView.IsInbox`
- `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.IsBold`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TaskListItem.Depth`
- `TaskManagementOptions.PageSize`, `TaskManagementOptions.MaxTitleLength`
- `TasksMessages.FirstPage`, `TasksMessages.LastPage`, `TasksMessages.PageUpdated`, `TasksMessages.Refreshed`, `TasksMessages.RefreshFailed`, `TasksMessages.EmptyInProject`
- `RenderedTaskList.Message`, `RenderedTaskList.Fallback`

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Каждая история завершается самостоятельно проверяемым инкрементом (quickstart)
- Проверить, что тесты падают до реализации; коммит после задачи/логической группы
- Не менять Domain, `TaskProjectFilter`, `CompleteTaskCallbackHandler`, `TaskManagementOptions.PageSize` (20), прежние спецификации; `TaskCallbackData.done/reopen` не менять
- Избегать: расплывчатых задач, конфликтов по одному файлу (`TaskListRenderer.cs`, `TaskListRendererTests.cs`, `TaskCallbackDataTests.cs` — последовательно), кросс-стори зависимостей, ломающих независимость
