# Phase 0 Research: Строка задачи — чекбокс вместо эмодзи (фича 007)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже. Решения принимаются поверх фактического кода после фичи 006: `TaskListRenderer`, `TaskListView`/`TaskListItem`, `TelegramRichMessage`, `RichMessageHtmlBuilder`, `TaskCallbackData`, `CompleteTaskCallbackHandler`, `ITodoistApiClient`/`TodoistApiClient`, `UpdateRouter`/`CallbackDispatcher`, конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/007-task-checkbox-format/spec.md` (FR-001…FR-018, US1–US4, SC-001…SC-006, Assumptions).
- Фича 006: `specs/006-task-list-format/*` (нейтральная модель rich-сообщения, инлайн-действие `✅`, порядок, fallback, контракты).
- MVP 3: `specs/003-todoist-task-management/*` (семантика завершения, идемпотентность, ошибки).
- Код: `src/TodoistBot.Application/Todoist/Tasks/**`, `src/TodoistBot.Application/Abstractions/{TelegramRichMessage,ITodoistApiClient}.cs`, `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs`, `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`.
- Todoist API v1 — Tasks: `POST /api/v1/tasks/{id}/close` и `POST /api/v1/tasks/{id}/reopen` (закрытие/возврат задачи).

---

## R-01. Приоритет: жирный вместо эмодзи

**Decision**: Убрать `PriorityEmoji` из строки. Приоритет отображается **жирным начертанием названия** для `P1`/`P2`; `P3`/`P4` — обычным текстом. В `TaskListItem` поле `PriorityEmoji` (`string`) заменяется на `IsBold` (`bool`), вычисляемое из `prioritySortKey <= 2`. `PrioritySortKey` (`5 - apiPriority`) сохраняется как **вторичный** ключ порядка.

**Rationale**: spec FR-002/FR-003; прямой запрос пользователя («приоритет надо убрать, если он высокий то делай жирный»). Жирный не занимает места в строке и не конфликтует с чекбоксом.

**Alternatives considered**: оставить эмодзи — отклонено (просьба убрать); `P1`/`P2` + эмодзи — отклонено (дублирование); курсив/цвет для `P3` — не просили, усложняет.

## R-02. Чекбокс как единственное действие строки

**Decision**: Действие-чекбокс — инлайн `TelegramRichAction` в начале строки: `⬜` для активной задачи (завершение) и `☑️` для завершённой в снимке (возврат). Номер строки убирается. Строка: `⬜/☑️ Название · Срок`.

**Rationale**: spec FR-001/FR-004/FR-005; пользователь предложил «просто чекбокс». Единый элемент передаёт и состояние, и действие.

**Alternatives considered**: чекбокс текстом + отдельная кнопка — отклонено (дублирование); `✅`/`✔` — отклонено (просьба заменить).

## R-03. Возврат задачи: `reopen` и общий toggle-обработчик

**Decision**: `☑️` инициирует `POST /api/v1/tasks/{id}/reopen`. Завершение и возврат обслуживает **один** `CompleteTaskCallbackHandler`: `CanHandle` принимает `done` и `reopen`; парсинг определяет целевое состояние (`targetCompleted`); вызов идёт в `CloseAsync` или `ReopenAsync`. Проверка принадлежности (`TaskListView.OwnerTelegramUserId` + `TodoistAccountId`) и per-user сериализация сохраняются.

**Rationale**: spec FR-005…FR-008; обе операции — одно доменное изменение статуса, общий конвейер снижает риск и объём диффа.

**Alternatives considered**: отдельный `ReopenTaskCallbackHandler` — отклонено (дублирование конвейера); отдельный снимок — отклонено (тот же `TaskListView`).

## R-04. Callback-данные

**Decision**: Добавить `TaskCallbackData.BuildReopen`/`TryParseReopen` с префиксом `td:tasks:reopen:` рядом с существующим `td:tasks:done:`. Формат и валидация `taskId` (`[A-Za-z0-9_-]`, 1–40) и лимит 64 байта — общие. `TaskCallbackData.More` не меняется.

**Rationale**: spec FR-007; разные префиксы позволяют обработчику различить направление без дополнительного состояния; секретов в данных нет.

**Alternatives considered**: один префикс + флаг направления в данных — отклонено (лишняя кодировка); хранить состояние в снимке — не нужно (направление выводимо из самой кнопки).

## R-05. Ошибки возврата

**Decision**: Добавить `TaskErrors.ReopenFailed` (`tasks.reopen_failed`) и `TaskErrors.ReopenUncertain` (`tasks.reopen_uncertain`) с RU-сообщениями. `TodoistApiClient` использует их для `reopen` (400 → `ReopenFailed`, прочие не-успешные → `ReopenUncertain`, 404 → `TaskNotFound`, 401/403/429 — общие). Маппинг ошибок в обработчике — direction-aware (`MapError(error, completed)`).

**Rationale**: spec FR-008/FR-014; пользователь получает корректное сообщение про «возврат», а не про «выполнение».

**Alternatives considered**: переиспользовать `CompletionFailed/Uncertain` — отклонено (сообщения вводили бы в заблуждение).

## R-06. Жирный в нейтральной модели и HTML

**Decision**: В `TelegramRichMessage` добавить `TelegramRichBold(string Text) : ITelegramRichInline`. `RichMessageHtmlBuilder` рендерит его как `<b>` + экранированный текст + `</b>`. Прочие правила экранирования (`&`, `<`, `>`, `"`) сохраняются.

**Rationale**: spec FR-015; принцип I — Application не должен зависеть от `Telegram.Bot`; HTML-теги `b` — деталь Telegram.

**Alternatives considered**: флаг `Bold` на `TelegramRichText` — допустимо, но отдельный инлайн чище и расширяем; `<strong>` — эквивалент, выбран короткий `<b>`.

## R-07. Fallback при недоступности rich-сообщений

**Decision**: Как в 006, при `ApiRequestException` отправляется plain-текст + inline-клавиатура. Кнопки действий — `⬜ <название>` (завершение) и `☑️ <название>` (возврат), название обрезается (`FallbackButtonTitleLimit = 40`); «Показать ещё» — без изменений. Возврат недоступен только там, где строка отрисована как `☑️`, т. е. после завершения в этом же сообщении.

**Rationale**: spec FR-016/SC-005; деградация должна сохранять обе операции.

**Alternatives considered**: пронумерованные «Выполнить N» — отклонено (просьба убрать нумерацию).

## R-08. Порядок, пагинация, заголовок, изоляция — без изменений

**Decision**: Порядок (`TaskListRenderer.CompareCandidates`) сохраняется полностью («со сроком ↑ → без срока (новые ↓); при равенстве — `P1`→`P4`, затем название, затем `TaskId`). Пагинация, заголовок, фильтрация по проекту, `UpdateRouter`/`ITelegramUserLock`/`CallbackDispatcher` не меняются.

**Rationale**: spec FR-009…FR-013; минимальный диф; формат не влияет на порядок и набор задач.

**Alternatives considered**: менять сортировку под новый формат — не требуется.

## R-09. Тексты справки

**Decision**: `/help` (`HelpMessages`) и `/start` (`StartMessages`) обновляются: описать чекбокс `⬜/☑️` (завершить/вернуть) и жирный приоритет `P1`/`P2`; порядок упоминается как прежде.

**Rationale**: spec FR-017.

## R-10. Тест-стратегия (принцип VII)

**Decision**:

- **Unit**: `MapAndSort` — `IsBold` для API `priority` 4/3 (P1/P2) и не-жирный для 2/1; `Render` — строка без номера/эмодзи, `TelegramRichAction` `⬜` с `td:tasks:done:<id>` для активных и `☑️` с `td:tasks:reopen:<id>` для завершённых, наличие `TelegramRichBold` для высокого приоритета и его отсутствие для обычного; `TaskCallbackData` — round-trip/валидация `reopen`; `CompleteTaskCallbackHandler` — `reopen` успех, «уже активна», 404 (состояние не меняется), 429, чужая задача, разница аккаунтов; `RichMessageHtmlBuilder` — `<b>` и экранирование; fallback-подписи `⬜/☑️ <название>`; `/help`,`/start`.
- **Integration**: завершение через `⬜` и возврат через `☑️` end-to-end (`POST /close`, `POST /reopen`), обновление сообщения, пагинация, изоляция per-user, отсутствие секретов.
- Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования; без изменения бизнес-логики без тестов.

**Rationale**: принцип VII; покрыть новые ветки (жирный, чекбоксы, возврат, fallback), не сломав 003–006.

## R-11. Что сохраняется и что переопределяется

**Decision**: Переопределяются для `/tasks` только: фича 006 FR-004/FR-005 (приоритет-эмодзи перед названием → жирный для `P1`/`P2`) и фича 006 FR-010/FR-011 (эмодзи-действие `✅` → чекбокс `⬜/☑️` с возвратом); MVP 3 FR-015/FR-017 в части раскладки действия. Сохраняются: только активные задачи; порядок 006; порция 10 + «Показать ещё»; заголовок; завершение (принадлежность/идемпотентность); фильтрация по проекту; ошибки `Result` + RU; per-user изоляция/сериализация; без секретов и постоянной копии задач. Прежние спецификации этой командой не редактируются (spec FR-018).

**Rationale**: spec FR-018; минимальный диф; обратная совместимость кроме явно зафиксированного изменения формата строки.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 ([data-model.md](./data-model.md), [contracts/task-row-checkbox.md](./contracts/task-row-checkbox.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md), [quickstart.md](./quickstart.md)):

- **I PASS** — `TelegramRichBold` в Application, HTML `<b>` — в Bot; слои не нарушены.
- **II PASS** — `⬜/☑️` под `TelegramUserId` + персональной привязкой; проверка принадлежности по снимку.
- **III PASS** — async + `CancellationToken`; per-user lock; идемпотентность close/reopen.
- **IV PASS** — новых шагов FSM нет; неожиданное состояние → RU-сообщение.
- **V PASS** — экранирование пользовательского текста; `callback_data` без секретов; логи без PII.
- **VI PASS** — `Result` для close/reopen и редактирования; fallback.
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration запланированы; миграции не требуются.
- **Governance PASS** — поправок конституции не нужно; переопределение для `/tasks` зафиксировано (R-11, spec FR-018); Complexity Tracking пуст.

**Result: PASS.**
