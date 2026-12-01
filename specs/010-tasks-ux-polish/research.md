# Phase 0 Research: UX-полировка списка — компактный срок, кнопки в один ряд, чистый чат после /add (фича 010)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже. Решения приняты поверх фактического кода после фичи 009: `TaskListRenderer`, `TaskListView`/`TaskListItem`, `ITaskListViewStore`/`MemoryTaskListViewStore`, `AddCommandHandler`, `ProjectSelectionService`, `TaskListLoader`, `TodoistTaskAccess`, `TelegramRichMessage`/`RichMessageHtmlBuilder`, `TelegramMessageSender`, `UpdateRouter`/`CommandContext`/`IBotUpdateRouter`, `LongPollingService`, конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/010-tasks-ux-polish/spec.md` (FR-001…FR-028, US1–US4, SC-001…SC-006, Assumptions).
- Фичи 006–009: `specs/006-task-list-format/*` … `specs/009-tasks-nav-refresh/*` (формат строки, чекбокс, дерево/порция, навигация/обновление, `TelegramRichMuted`).
- MVP 3 / фича 004/005: `specs/003-todoist-task-management/*`, `specs/004-todoist-project-selection/*`, `specs/005-task-list-project-filter/*` (создание и подтверждение задачи, выбор проекта).
- Код: `src/TodoistBot.Application/Todoist/Tasks/**`, `src/TodoistBot.Application/Abstractions/*`, `src/TodoistBot.Application/Routing/{CommandContext,UpdateRouter}.cs`, `src/TodoistBot.Bot/Messaging/{RichMessageHtmlBuilder,TelegramMessageSender}.cs`, `src/TodoistBot.Bot/Polling/LongPollingService.cs`, `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`.
- Telegram Bot API (Rich messages): HTML-теги `b`, `i`, `u`, `s`, `code`, `mark`, `sub`, `sup`, `tg-spoiler`; теги цвета/размера шрифта **отсутствуют**; есть `<sub>`/`<sup>` (меньший кегль). `deleteMessage`: «Bots can delete incoming messages in private chats».

---

## R-01. Компактный срок: инлайн `TelegramRichMuted` → `<sub>`

**Decision**: Маппинг `TelegramRichMuted` в `RichMessageHtmlBuilder` меняется с `<i>…</i>` на `<sub>…</sub>` (меньший кегль). Нейтральная модель (`TelegramRichMuted`) и `TaskListRenderer` **не меняются** — срок уже выводится этим инлайном. Экранирование внутри `<sub>` сохраняется как для прочих инлайнов.

**Rationale**: spec FR-001/FR-004/FR-005. Rich message не поддерживает цвет и размер шрифта как атрибут; единственные инлайн-теги, дающие **меньший** кегль, — `<sub>`/`<sup>`. Решение «срок меньше» (а не «другого цвета») соответствует формулировке пользователя «изменить цвет … **либо** уменьшить шрифт». Смена только в Bot-слое сохраняет транспортную нейтральность (принцип I).

**Alternatives considered**: `<sup>` — тоже меньше, но приподнимает базовую линию (равноценно, выбран `<sub>` по умолчанию); `<mark>` — подсветка, делает текст **заметнее** (противоположно цели); `<code>` — моноширинный, выглядит чужеродно; `<i>` (как в 009) — не уменьшает кегль, а именно это просит пользователь; цвет — не поддерживается; отклонено.

## R-02. Кнопки одним рядом

**Decision**: `TaskListRenderer.Render` формирует **одну** строку кнопок управления: `[‹ Назад]` (при `safePage > 0`), `[Показать ещё]` (при `safePage < totalPages-1`), `[🔄 Обновить]` (всегда) — в этом порядке, одним `TelegramRichButtonRow`. В plain-fallback те же кнопки кладутся **одной** строкой `IReadOnlyList<TelegramButton>` (после строк кнопок-задач). Семантика кнопок и callback-данные (фича 009) не меняются.

**Rationale**: spec FR-007…FR-011. «Один уровень» = один ряд (на скриншоте «Назад» и «Обновить» стоят друг под другом). Ряд из ≤ 3 кнопок укладывается в лимит rich message (≤ 8 кнопок в строке) и в лимит inline-клавиатуры.

**Alternatives considered**: оставить отдельные строки, но выровнять — не решает запрос; объединять только «Назад»+«Обновить» — несогласованно на разных страницах; отклонено.

## R-03. Проброс `MessageId` входящего сообщения

**Decision**: `IBotUpdateRouter.RouteMessageAsync` получает параметр `long? messageId`; `UpdateRouter` кладёт его в `CommandContext.MessageId` (новое позиционное поле с `default = null`). `LongPollingService` передаёт `message.MessageId`.

**Rationale**: spec FR-012. Чтобы удалить сообщение с командой, нужен его `MessageId`; сейчас он теряется на входе. `TelegramCallback.MessageId` уже существует — добавляем симметрию для сообщений.

**Alternatives considered**: положить `MessageId` в `TelegramUserProfile` — смешивает профиль и сообщение; отдельный overload `RouteMessageAsync` — дублирование; отклонено.

## R-04. Удаление сообщения: `ITelegramMessageSender.TryDeleteMessageAsync`

**Decision**: В `ITelegramMessageSender` добавляется `Task<Result> TryDeleteMessageAsync(TelegramUserId, int messageId, CancellationToken)`; `TelegramMessageSender` реализует через `DeleteMessage(chatId, messageId)`, ожидаемые `ApiRequestException` → `Result.Failure` (исключение не пробрасывается наверх). В `AddCommandHandler` удаление команды **best-effort**: результат не влияет на основной сценарий и не показывается пользователю.

**Rationale**: spec FR-012, Assumptions. В приватном чате бот может удалять входящие сообщения (`deleteMessage`); ограничения (48 ч, права) не должны ломать `/add`.

**Alternatives considered**: удалять через `ITelegramBotClient` напрямую из Application — нарушает слои; бросать исключение при ошибке — противоречит принципу VI; отклонено.

## R-05. «Открытый список»: `ITaskListViewStore.GetLatestAsync`

**Decision**: В `ITaskListViewStore` добавляется `Task<Result<TaskListView>> GetLatestAsync(TelegramUserId, CancellationToken)`. `MemoryTaskListViewStore` ведёт in-memory индекс `latestMessageByUser` (`ConcurrentDictionary<long,long>`): `SaveAsync` обновляет индекс, `GetAsync` при истечении/чужом владельце чистит запись индекса, `RemoveAsync` — тоже; `GetLatestAsync` берёт последний `MessageId` и делегирует в `GetAsync` (проверка срока/владельца сохраняется).

**Rationale**: spec FR-013/FR-014/FR-015. `/add` должен найти последнее сообщение списка пользователя, чтобы обновить/удалить его. Индекс не выходит за пределы существующего in-memory-хранилища, не добавляет таблиц/миграций и не нарушает принцип II (ключ — `TelegramUserId`).

**Alternatives considered**: постоянное хранение `MessageId` в `User` — требует миграции и противоречит «краткоживущему снимку»; перебор ключей `IMemoryCache` — `IMemoryCache` не поддерживает сканирование; отдельный singleton-реестр — лишняя сущность рядом с уже существующим хранилищем; отклонено.

## R-06. `/add`: обновление или замена открытого списка

**Decision**: новый `AddTaskListRefresher` (срез `Tasks/Add`) с методом `RefreshAsync(TelegramUserId, CancellationToken)`:
1. `latest = viewStore.GetLatestAsync(userId)`; нет/истёк → выход (списка нет).
2. В `TodoistTaskAccess.ExecuteAsync` (per-user lock, свой токен, общий таймаут): сверить `view.TodoistAccountId` с `access.TodoistUserId` (иначе — выход) и загрузить `TaskListLoader.LoadAsync(...)` — задачи **текущего** эффективного проекта.
3. Ошибка загрузки → выход (список не трогаем, best-effort).
4. Пусто → `RenderNotice(EmptyInProject)` → `TryEditRichMessageAsync(тот же MessageId)` → `RemoveAsync` снимка.
5. Иначе → `newView` (`Items`/проект обновлены, `CreatedAtUtc = now`, `PageIndex` клампится) → `Render` → `TryEditRichMessageAsync(тот же MessageId)`; успех → `SaveAsync(newView)`.
6. Ошибка редактирования → `TryDeleteMessageAsync(старый MessageId)` + `SendRichMessageAsync(rendered)` + `SaveAsync(newView with { MessageId = sent.MessageId })` — «удалить устаревший и показать новый».

`AddCommandHandler` вызывает `RefreshAsync` в конце успешного сценария; сама очистка (шаг удаления команды) — в начале `HandleAsync`.

**Rationale**: spec FR-013…FR-020. Обновление в том же сообщении (как кнопка «Обновить» 009) даёт «обновить открытый список»; вырожденный случай (нельзя отредактировать) закрывается заменой — «удалить устаревший и показать новый». Локализация в отдельном сервисе сохраняет читаемость `AddCommandHandler`.

**Alternatives considered**: вставить созданную задачу в существующий снимок без перезагрузки — хрупко (сортировка/дерево/сроки), риск расхождения с Todoist; отправить новый список без удаления старого — оставляет дубликат; переиспользовать `TasksRefreshCallbackHandler` — завязан на `TelegramCallback` и другую обработку ошибок (answer callback); отклонено.

## R-07. Fallback и текст

**Decision**: механизм plain-fallback не меняется (plain-текст + inline-клавиатура, без `parse_mode`). Строка задачи fallback остаётся `[отступ]⬜/☑️ <название> · <срок>` (срок не выделяется жирным), но кнопки управления — одной строкой (R-02). «Компактность» срока в fallback частично недостижима технически; требование FR-005/FR-011 трактуется как сохранение визуальной вторичности срока (разделитель, без жирного) и единственная строка управления.

**Rationale**: spec FR-005/FR-011; смена fallback на HTML `parse_mode` расширила бы диф на общий транспорт и потребовала экранирования во всех сценариях.

**Alternatives considered**: HTML `parse_mode` в fallback — расширяет риск и не входит в запрос; отклонено.

## R-08. Тексты справки

**Decision**: `HelpMessages`/`StartMessages` дополняются кратким упоминанием, что после `/add` бот убирает сообщение с командой и обновляет открытый список, а срок показан компактно. Прочие формулировки сохраняются (spec FR-027).

**Rationale**: spec FR-027; пользователь должен понимать, почему исчезает его сообщение с командой.

**Alternatives considered**: не менять справку — поведение удаления выглядит неожиданным; подробно расписывать — избыточно.

## R-09. Тест-стратегия (принцип VII)

**Decision**:
- **Unit** (`RichMessageHtmlBuilderTests`): `TelegramRichMuted` → `<sub>…</sub>`; экранирование `&`, `<`, `>` внутри `<sub>`; `<b>`/`<tg-button>` не изменились.
- **Unit** (`TaskListRendererTests`): rich — одна строка кнопок с `[‹ Назад] [Показать ещё] [🔄 Обновить]` (первая/средняя/последняя/одна страница); fallback — те же кнопки одной строкой; срок остаётся `TelegramRichMuted`.
- **Unit** (`AddCommandHandlerTests`): удаление команды при успехе и при отказе (есть `MessageId`); нет `MessageId` → удаления нет; при открытом списке вызывается обновление (edit того же `MessageId`); нет списка → обновления нет; ошибка edit → `TryDeleteMessageAsync` + `SendRichMessageAsync`; ошибка загрузки → список не трогается.
- **Unit** (`MemoryTaskListViewStoreTests`): `GetLatestAsync` — нет снимка → провал; после `SaveAsync` возвращает последний; истечение/`RemoveAsync` → провал; изоляция владельца.
- **Unit** (`UpdateRouterTests`, `StartCommandHandlerTests`): новая сигнатура `RouteMessageAsync(..., messageId)` и `CommandContext.MessageId`; тексты.
- **Unit** (`TaskTestContext`, `FakeTaskListViewStore`): стаб `TryDeleteMessageAsync`, `GetLatestAsync`, конструктор `AddRefresher`, `Context(text, messageId)`.
- **Integration** (`TaskCreateTests`, `RecordingTelegramMessageSender`): `/tasks` затем `/add` — команда удалена, список обновлён в том же сообщении, число сообщений не растёт; ошибка удаления не ломает `/add`.
- Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования.

**Rationale**: принцип VII; покрыть новые ветки, не сломав MVP 3 и фичи 004–009.

## R-10. Что сохраняется и что переопределяется

**Decision**: Переопределяются только: (1) стиль срока в `/tasks` — дополнительно **уменьшается** (`<sub>`); (2) раскладка элементов управления — **один ряд**; (3) сценарий `/add` — добавляются удаление сообщения с командой и обновление/замена открытого списка. Сохраняются: только активные задачи эффективного проекта; дерево/порядок 006–008; чекбоксы и семантика завершения/возврата; навигация и кнопка «Обновить» фичи 009; заголовок; ошибки `Result` + RU; per-user изоляция/сериализация; без секретов и постоянной копии задач. Прежние спецификации не редактируются (spec FR-028).

**Rationale**: spec FR-028; минимальный диф; обратная совместимость кроме явно зафиксированных изменений.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 ([data-model.md](./data-model.md), [contracts/task-list-presentation.md](./contracts/task-list-presentation.md), [contracts/add-chat-cleanup.md](./contracts/add-chat-cleanup.md), [quickstart.md](./quickstart.md)):

- **I PASS** — срок/кнопки/очистка в Application, HTML `<sub>`/`<tg-button-row>` и удаление — в Bot; `TelegramRichMuted` — нейтральный инлайн; Domain не меняется.
- **II PASS** — `GetLatestAsync`, обновление и удаление в контексте `TelegramUserId`; чужой снимок/сообщение недоступны.
- **III PASS** — обновление и удаление async + `CancellationToken` под per-user lock; неудачное удаление безопасно.
- **IV PASS** — новых шагов FSM нет; неожиданные действия → RU-сообщение.
- **V PASS** — `MessageId` не секрет; HTML из нейтральной модели; логи без PII/содержимого задач.
- **VI PASS** — ошибки удаления/загрузки/обновления через `Result`/best-effort.
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration запланированы; миграции не требуются.
- **Governance PASS** — поправок конституции не нужно; переопределение зафиксировано (R-10, spec FR-028); Complexity Tracking пуст.

**Result: PASS.**
