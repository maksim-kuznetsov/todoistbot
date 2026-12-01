# Phase 0 Research: Кнопка «Добавить» в списке и добавление задачи в том же сообщении (фича 011)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже; открытых вопросов нет. Решения приняты поверх фактического кода после фичи 010: `TaskListRenderer`, `TaskCallbackData`, `TaskListView`/`ITaskListViewStore`/`MemoryTaskListViewStore`, `TaskListRefresher`, `TaskListLoader`, `TodoistTaskAccess`, `AddCommandHandler`, `ProjectSelectionService`, `TaskContentValidator`, `DialogStateGuard`/`DialogStateGuardMessages`, `CallbackDispatcher`, `UpdateRouter`/`CommandContext`, `User`/`DialogState`/`IUserRepository`, `ITelegramMessageSender`/`TelegramMessageSender`, `HelpMessages`/`StartMessages`, конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/011-tasks-add-button/spec.md` (FR-001…FR-031, US1–US4, SC-001…SC-007, Assumptions; Q1=A, Q2=B).
- Фичи 006–010: `specs/006-task-list-format/*` … `specs/010-tasks-ux-polish/*` (формат строки, чекбокс, дерево/порция, навигация/обновление, компактный срок/один ряд/авто-восстановление, `GetLatestAsync`/`RefreshLatestAsync`/`RebuildAsync`).
- MVP 3 / фичи 004/005: `specs/003-todoist-task-management/*`, `specs/004-todoist-project-selection/*`, `specs/005-task-list-project-filter/*` (создание и подтверждение задачи, выбор проекта).
- Код: `src/TodoistBot.Application/Todoist/Tasks/**`, `src/TodoistBot.Application/Routing/**`, `src/TodoistBot.Application/Commands/**`, `src/TodoistBot.Application/Abstractions/*`, `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs`, `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`, `src/TodoistBot.Domain/Enums/DialogState.cs`.
- Telegram Bot API: `answerCallbackQuery` (toast при `text`; модальное окно при `show_alert=true`) — **только показ, ввода не принимает**; `deleteMessage` — «Bots can delete incoming messages in private chats»; Rich Messages — `<tg-button>`/`<tg-button-row>`, `<sub>`/`<b>`.

---

## R-01. Кнопка «➕ Добавить» в ряду управления

**Decision**: `TaskListRenderer.Render` добавляет в **существующий** ряд управления (фича 010) кнопку `[➕ Добавить]` с callback `td:tasks:add` — **после** «🔄 Обновить». Та же кнопка добавляется в **единственную** строку управления plain-fallback. В `TaskCallbackData` вводится `public const string Add = "td:tasks:add"` и `IsAdd(data)`. Порядок ряда: `[‹ Назад]` (при `PageIndex>0`) → `[Показать ещё]` (при наличии следующей) → `[🔄 Обновить]` → `[➕ Добавить]`.

**Rationale**: spec FR-001…FR-003, US1. Пользователь просит «добавить кнопку добавить рядом с обновить»; ряд уже существует (фича 010), поэтому кнопка просто дописывается. Callback ≤64 байт, без секретов, детерминирован (FR-029). Ряд из ≤4 кнопок укладывается в лимит rich-message (≤8) и inline-клавиатуры.

**Alternatives considered**: отдельная строка для «Добавить» — противоречит «рядом с обновить» и фиче 010 (один ряд); отдельный callback-префикс `td:add` — несогласованно с `td:tasks:*`; отклонено.

## R-02. Попап: переиспользование `AnswerCallbackAsync` (тост)

**Decision**: Нажатие «➕ Добавить» подтверждается **попапом** через существующий `ITelegramMessageSender.AnswerCallbackAsync(callbackId, text)` (Bot-слой → `AnswerCallbackQuery(text: …)` — тост). Текст подсказки формирует Application (`AddMessages`). Модальный вариант (`show_alert=true`) не вводится: тоста достаточно, а расширение транспорта не требуется.

**Rationale**: spec FR-014…FR-017, US3. Попапы уже используются для навигации/обновления/чекбоксов; механизм есть. Попап — **только показ**, поэтому текст задачи собирается через FSM (R-03/R-04). Транспортно-нейтрально: Application формирует текст, Bot выбирает вид (FR-016).

**Alternatives considered**: добавить `showAlert`-перегрузку — лишний диф транспорта без пользы; показывать подсказку обычным сообщением — засоряет чат и противоречит «в том же окне»; отклонено.

## R-03. Состояние диалога: существующий `DialogState.AwaitingTaskText`

**Decision**: Используется **уже существующее** `DialogState.AwaitingTaskText = 2` (значение enum и колонка `Users.State` строкой ≤64 уже есть). Нажатие «➕ Добавить» устанавливает `User.State = AwaitingTaskText` и сохраняет (`IUserRepository.SaveChangesAsync`). Никаких новых полей/таблиц/миграций.

**Rationale**: spec FR-004/FR-020, принцип IV (FSM персистентен в БД). Значение было «зарезервировано для следующих инкрементов» (spec 001/002) — теперь используется по назначению. `UserRegistrationService` состояние не перезаписывает.

**Alternatives considered**: новый `DialogState` — избыточно, значение уже есть; хранить состояние в памяти — нарушает принцип IV; отклонено.

## R-04. Маршрутизация текста: ветка `AwaitingTaskText` в `DialogStateGuard`

**Decision**: `DialogStateGuard.HandleAsync` получает ветку `DialogState.AwaitingTaskText` → `HandleAwaitingTaskTextAsync`:
- `context.Command == /cancel` → очистить target, сбросить состояние (`ResetStateAsync`), отправить RU-сообщение об отмене, вернуть `Success`.
- `context.Command is not null` (другая команда) → очистить target, сбросить состояние, вернуть `null` (команда обрабатывается обычным диспетчером).
- иначе (обычный текст, включая пустой) → вызвать `AddTaskFromListService.HandleAsync(context, ct)`, вернуть `Success`.

`AddTaskFromListService` — новый сервис среза `Tasks/Add`; guard получает его как зависимость.

**Rationale**: spec FR-005/FR-018/FR-019, US2/US4. Guard — существующая точка перехвата ожидающих состояний (перед `CommandDispatcher`); текст без команды иначе попал бы в `UnknownMessageHandler`. Разделение «FSM-переходы в guard, создание задачи в сервисе» сохраняет читаемость и слои.

**Alternatives considered**: обрабатывать текст в `UnknownMessageHandler` — ловушка не знает про FSM; отдельный `ICommandHandler` — `CanHandle` завязан на команду, а текст команды не имеет; отклонено.

## R-05. Целевое сообщение списка: `ITaskAddTargetStore` (in-memory, per-user)

**Decision**: Новый порт `ITaskAddTargetStore` (Application) с `SetAsync(userId, messageId)`, `TakeAsync(userId)` (получить и очистить), `ClearAsync(userId)`; реализация `MemoryTaskAddTargetStore` (Infrastructure, `ConcurrentDictionary<long,long>`, singleton). Нажатие «➕ Добавить» кладёт в него `callback.MessageId` (сообщение списка). `AddTaskFromListService` берёт target и очищает его после обработки; `/cancel` и смена команды — `ClearAsync`.

**Rationale**: spec FR-004/FR-008/FR-012. Чтобы при **устаревшем снимке** удалить старое сообщение и показать свежее в том же месте, нужен `MessageId` сообщения списка — его даёт callback. Снимок и target — краткоживущие и in-memory (как `ITaskListViewStore`); target не переживает перезапуск, что согласуется с деградацией «сообщение неизвестно → подтверждение» (FR-012). Ключ — `TelegramUserId` (принцип II). После каждого добавления target очищается, поэтому последующие тексты используют `RefreshLatestAsync` (актуальный индекс снимка) — синхронизация не нужна.

**Alternatives considered**: только `RefreshLatestAsync` (без target) — проще, но при **полностью истёкшем** снимке индекс очищен, и старое сообщение не удаляется (нарушает FR-008); хранить `MessageId` в `User` — миграция и противоречие «краткоживущему снимку»; положить target в `ITaskListViewStore` — смешивает два разных краткоживущих состояния; отклонено.

## R-06. Создание задачи из списка и обновление того же сообщения

**Decision**: `AddTaskFromListService.HandleAsync(context, ct)`:
1. `TaskContentValidator.Validate(context.Text)`; пусто/длинно → RU-сообщение, **режим сохраняется** (повтор), выход.
2. `ProjectSelectionService.ResolveTargetForCreateAsync` (эффективный проект, no silent Inbox, фича 004); ошибка → RU-сообщение, режим сохраняется, выход.
3. `TodoistTaskAccess.ExecuteAsync` + `ITodoistApiClient.CreateTaskAsync` (как `/add`); ошибка → RU-сообщение, режим сохраняется, выход.
4. Удалить сообщение с текстом задачи (`context.MessageId`) через `TryDeleteMessageAsync` (best-effort; ошибка проглатывается) — FR-007.
5. Обновить список: `refreshed = TaskListRefresher.RefreshLatestAsync(userId)`; если `false` и есть target → `TaskListRefresher.RebuildAsync(userId, target)` (устаревший снимок: свежий список в том же сообщении, при нередактируемости — замена без дубликатов) — FR-006/FR-008.
6. Если список не обновлён (нет открытого списка) → подтверждение создания (как `/add`, MVP 3/фича 004) — FR-011.
7. Режим сохраняется (Q2: B) — можно отправлять задачи подряд; выход — `/cancel`.

**Rationale**: spec FR-005…FR-013, US2. Шаги 1–3 и 6 повторяют `/add` (переиспользуются существующие сервисы, без дублирования бизнес-логики); шаги 4–5 добавляют «в том же окне». `RefreshLatestAsync`/`RebuildAsync` уже реализуют «обновить/заменить открытый список» (фича 010).

**Alternatives considered**: встроить созданную задачу в снимок без перезагрузки — хрупко (сортировка/дерево/сроки); вынести общий `TaskCreationService` для `/add` и списка — возможно, но увеличивает диф и риск регрессии `/add`; на этом инкременте переиспользуются существующие сервисы точечно; отклонено (при необходимости — рефакторинг в следующем инкременте).

## R-07. Удаление сообщения с текстом задачи

**Decision**: `AddTaskFromListService` удаляет входящее сообщение с текстом (`context.MessageId`) через существующий `TryDeleteMessageAsync` (best-effort). Ошибка удаления не показывается и не влияет на создание/обновление.

**Rationale**: spec FR-007, Assumptions. Симметрично очистке команды `/add` (фича 010). В приватном чате бот может удалять входящие сообщения.

**Alternatives considered**: не удалять — чат засоряется текстами задач; отклонено.

## R-08. Проверка привязки при нажатии «➕ Добавить»

**Decision**: `TasksAddCallbackHandler` перед активацией режима читает привязку (`ITodoistBindingRepository.GetByTelegramUserIdAsync`) и, если её нет или она `Invalid`, отвечает попапом с RU-сообщением (`NotLinked`/`RelinkRequired`) и **не** активирует режим. При активной привязке — устанавливает `AwaitingTaskText`, target и показывает попап-подсказку.

**Rationale**: spec edge case «привязка недействительна/отсутствует — состояние добавления не активируется». Проверка — дешёвое чтение БД (без сети); полноценная проверка токена произойдёт при создании.

**Alternatives considered**: не проверять в callback, а сообщать об ошибке при вводе текста — активирует бесполезный режим; вызывать `TodoistTaskAccess.GetContextAsync` — может инициировать refresh токена (сеть) на нажатии кнопки; отклонено.

## R-09. Пустое состояние списка

**Decision**: При пустом списке `TasksCommandHandler` и `TaskListRenderer.RenderNotice` показывают сообщение об отсутствии задач **с кнопками** `[➕ Добавить] [🔄 Обновить]` (plain-клавиатура), чтобы добавлять задачи без команды. Кнопка «Добавить» на пустом сообщении работает тем же сценарием (target = это сообщение; при вводе текста `RefreshLatestAsync` не находит снимок → `RebuildAsync(target)` показывает свежий список в том же месте).

**Rationale**: spec Assumptions («кнопка доступна и при пустом списке»), US1. Убирает необходимость печатать `/add` в самом частом сценарии «список пуст».

**Alternatives considered**: оставить пустое состояние без кнопок — противоречит смыслу фичи; отклонено.

## R-10. Тексты справки

**Decision**: `HelpMessages`/`StartMessages` дополняются кратким упоминанием, что задачу можно добавить кнопкой «➕ Добавить» прямо из списка `/tasks` (текст — следующим сообщением, `/cancel` — отмена). Прочие формулировки сохраняются (spec FR-030).

**Rationale**: spec FR-030; пользователь должен знать про кнопку и про то, что его следующее сообщение станет текстом задачи.

**Alternatives considered**: не менять справку — новый режим ввода выглядит неожиданным; подробно расписывать — избыточно.

## R-11. Тест-стратегия (принцип VII)

**Decision**:
- **Unit** (`TaskCallbackDataTests`): `td:tasks:add`, `IsAdd`, отсутствие ложных срабатываний.
- **Unit** (`TaskListRendererTests`): rich — ряд `[‹ Назад] [Показать ещё] [🔄 Обновить] [➕ Добавить]` (первая/средняя/последняя/одна страница); fallback — та же строка; пустое состояние — кнопки «Добавить»/«Обновить».
- **Unit** (`TasksAddCallbackHandlerTests`): активная привязка → состояние `AwaitingTaskText`, target=MessageId, попап-подсказка; нет привязки/`Invalid` → попап-ошибка, состояние не меняется; нет `MessageId` → RU-сообщение.
- **Unit** (`AddTaskFromListServiceTests`): успех → создание в проекте, удаление текста, `RefreshLatestAsync` (in-place); устаревший снимок → `RebuildAsync(target)`; нет списка → подтверждение; пустой/длинный текст → RU, режим сохранён; ошибка проекта/создания → RU, список не тронут; `FailSave`/ошибка edit → замена без дублей.
- **Unit** (`DialogStateGuardTests`): `AwaitingTaskText` + текст → делегирование в сервис; + `/cancel` → сброс + очистка target + RU; + другая команда → сброс + `null`.
- **Unit** (`MemoryTaskAddTargetStoreTests`): `Set`/`Take` (с очисткой)/`Clear`; изоляция по пользователю.
- **Unit** (`TaskTestContext`, `FakeTaskAddTargetStore`): новые сервисы и стабы.
- **Integration** (`TasksAddFromListTests`, `RecordingTelegramMessageSender`): `/tasks` → «➕ Добавить» → текст → задача в том же сообщении, текст удалён, число сообщений не растёт; ошибка удаления не ломает сценарий.
- Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования.

**Rationale**: принцип VII; покрыть новые ветки, не сломав MVP 3 и фичи 004–010.

## R-12. Что сохраняется и что переопределяется

**Decision**: Переопределяется только: (1) ряд управления `/tasks` — добавляется «➕ Добавить»; (2) добавляется новый сценарий создания задачи из списка (FSM `AwaitingTaskText` + попап + in-place обновление + удаление текста). Сохраняются: только активные задачи эффективного проекта; дерево/порядок 006–008; чекбоксы и семантика завершения/возврата; навигация/обновление 009 и компактный срок/один ряд/авто-восстановление 010; команда `/add`; заголовок; ошибки `Result` + RU; per-user изоляция/сериализация; без секретов и постоянной копии задач. Прежние спецификации не редактируются (spec FR-031).

**Rationale**: spec FR-031; минимальный диф; обратная совместимость кроме явно зафиксированных изменений.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 ([data-model.md](./data-model.md), [contracts/tasks-add-button.md](./contracts/tasks-add-button.md), [contracts/add-from-list.md](./contracts/add-from-list.md), [quickstart.md](./quickstart.md)):

- **I PASS** — кнопка/сценарий/FSM-ветка в Application; попап (тост), удаление и HTML — в Bot; `ITaskAddTargetStore` — порт в Application, реализация в Infrastructure; Domain не меняется.
- **II PASS** — состояние, target и обновление списка в контексте `TelegramUserId`; target per-user; чужое сообщение не обновляется/не удаляется.
- **III PASS** — создание/обновление/удаление async + `CancellationToken` под per-user lock; повторные нажатия/тексты идемпотентны; неудачное удаление безопасно.
- **IV PASS** — используется существующий `AwaitingTaskText`; переходы явные; неожиданный шаг → RU-сообщение.
- **V PASS** — `MessageId`/target не секрет; попап/HTML из нейтральной модели; логи без PII/содержимого задач.
- **VI PASS** — ошибки валидации/проекта/создания/загрузки/удаления через `Result`/best-effort.
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration запланированы; миграции не требуются.
- **Governance PASS** — поправок конституции не нужно; переопределение зафиксировано (R-12, spec FR-031); Complexity Tracking пуст.

**Result: PASS.**
