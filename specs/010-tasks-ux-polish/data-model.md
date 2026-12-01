# Data Model: UX-полировка списка — компактный срок, кнопки в один ряд, чистый чат после /add (фича 010)

**Feature**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Research**: [research.md](./research.md)

## 1. Постоянное хранилище

Фича **не вводит** новых таблиц, полей БД и EF Core-миграций. Источник истины — Todoist; снимок списка остаётся краткоживущим in-memory (`ITaskListViewStore`, `IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`). Добавляется только **in-memory-индекс** «последнее сообщение списка пользователя» внутри того же хранилища (не переживает перезапуск, как и сам снимок). Собственной копии задач по-прежнему нет.

## 2. Нейтральная модель rich-сообщения (только маппинг Bot-слоя)

`Application/Abstractions/TelegramRichMessage.cs` — структура модели **не меняется**; фича 009 уже ввела `TelegramRichMuted` для срока.

| Элемент | HTML (Bot-слой) было | HTML (Bot-слой) стало | Назначение |
|---------|----------------------|------------------------|-----------|
| `TelegramRichText(text)` | экранированный текст | без изменений | Обычный текст |
| `TelegramRichBold(text)` | `<b>…</b>` | без изменений | Название задачи `P1`/`P2` |
| `TelegramRichMuted(text)` | `<i>…</i>` | **`<sub>…</sub>`** | Срок (дата/«Без срока») — компактный, второстепенный |
| `TelegramRichAction(label, data, style)` | `<tg-button …>` | без изменений | Инлайн-действие-чекбокс |
| `TelegramRichParagraph(inlines)` | `<p>…</p>` | без изменений | Параграф |
| `TelegramRichButtonRow(buttons)` | `<tg-button-row …>` | без изменений | Блок-строка кнопок |

**Инварианты**:

- `TelegramRichMuted` — обычный инлайн; текст экранируется как и любой другой (`&`, `<`, `>`).
- Модель остаётся транспортно-нейтральной: `<sub>` формирует только `RichMessageHtmlBuilder` (принцип I).
- `<sub>` — единственный «уменьшающий» инлайн в rich-message (цвет/размер как атрибут не поддерживаются, R-01).

## 3. Представление задачи и снимок (без структурных изменений)

`Application/Todoist/Tasks/Common/TaskListView.cs`. Поля не меняются, ограничения — как в [фиче 009](../009-tasks-nav-refresh/data-model.md).

### 3.1. `TaskListItem` (без изменений)

`(TaskId, Title, DueText, DueSortKey, IsBold, PrioritySortKey, IsCompleted, Depth)`. Компактность срока — **решение рендера**, а не хранимое поле.

### 3.2. `TaskListView` (без изменений)

`(OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items, ProjectFilterId, ProjectName, IsInbox)`. `MessageId` — идентификатор сообщения-списка в Telegram (ключ снимка); `PageIndex` — 0-based; при обновлении снимок перезаписывается под тем же (или новым, при замене) `MessageId` с обновлёнными `Items`, `CreatedAtUtc` и клампленным `PageIndex`.

### 3.3. `ITaskListViewStore` (изменено)

`Application/Todoist/Tasks/Common/TaskListView.cs`.

```text
Task<Result<TaskListView>> GetAsync(TelegramUserId, long messageId, CancellationToken)   // без изменений
Task<Result>               SaveAsync(TaskListView, CancellationToken)                   // без изменений (обновляет latest-индекс)
Task                       RemoveAsync(TelegramUserId, long messageId, CancellationToken)// без изменений (чистит latest-индекс при совпадении)
Task<Result<TaskListView>> GetLatestAsync(TelegramUserId, CancellationToken)             // НОВОЕ
```

**Инварианты**:

- `GetLatestAsync` возвращает **только** снимок владельца (`OwnerTelegramUserId == TelegramUserId`) и **только не истёкший** (та же проверка `CreatedAtUtc + ViewLifetimeMinutes`, что и в `GetAsync`); иначе `Result.Failure(ViewExpired)`.
- Никакой снимок другого пользователя вернуть нельзя (принцип II).
- `MessageId > 0`; индекс не сериализуется и не переживает перезапуск.

## 4. Входящее сообщение команды (изменено)

`Application/Routing/CommandContext.cs`.

```text
public sealed record CommandContext(
    TelegramUserId TelegramUserId,
    string? Text,
    User User,
    long? MessageId = null);   // НОВОЕ: MessageId входящего сообщения (для удаления команды)
```

**Инварианты**: `MessageId` — идентификатор сообщения пользователя в Telegram (целое > 0) либо `null` (источник без идентификатора); содержимое команды по-прежнему не логируется целиком (только имя команды).

## 5. Обновление/перестройка сообщения списка (новое)

`Application/Todoist/Tasks/Common/TaskListRefresher.cs` (вынесен из среза `Add`, чтобы использовать в кнопке «Обновить», действиях на устаревшем списке и `/add`).

```text
Task<bool> RefreshLatestAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
Task<Result> RefreshAsync(TelegramUserId telegramUserId, TaskListView view, CancellationToken cancellationToken)
Task<Result> RebuildAsync(TelegramUserId telegramUserId, long messageId, CancellationToken cancellationToken)
```

Поведение (общее ядро `ReloadAndShowAsync`):

```text
1. В TodoistTaskAccess.ExecuteAsync:
     expectedAccountId ≠ null и view.TodoistAccountId ≠ access.TodoistUserId → Failure(ViewExpired).
     snapshot = TaskListLoader.LoadAsync(userId, access)   // задачи ТЕКУЩЕГО эффективного проекта
2. Ошибка/лимит/таймаут загрузки → Failure(error) (текущий список не трогаем).
3. snapshot.Items пусто → RenderNotice(TasksMessages.EmptyInProject(projectName, isInbox));
     TryEditRichMessageAsync(messageId); успех → RemoveAsync(messageId), Success.
4. Иначе → totalPages = max(1, ceil(Items.Count / PageSize)); PageSize = 20;
     newView = (userId, accountId, messageId, PageIndex = clamp(pageIndex, 0, totalPages-1), now,
                Items, ProjectFilterId, ProjectName, IsInbox);
     Render(newView) → TryEditRichMessageAsync(messageId); успех → SaveAsync(newView), Success.
5. Ошибка редактирования → TryDeleteMessageAsync(messageId)
     + SendRichMessageAsync(rendered) → SaveAsync(newView with { MessageId = sent.MessageId }), Success.
```

- `RefreshLatestAsync` = `GetLatestAsync` (последний открытый список) + `RefreshAsync`; используется `/add`.
- `RefreshAsync(view)` сохраняет страницу снимка и проверяет аккаунт; `RebuildAsync(messageId)` берёт страницу 0 и не требует снимка (для устаревших кнопок, где известен только `MessageId` из callback).

**Инварианты**:

- Новое сообщение-список не отправляется, кроме шага 5 (замена устаревшего); в норме число сообщений списка не растёт (SC-004).
- Для `/add` метод best-effort: любая ошибка не пробрасывается и не меняет результат создания задачи.
- `TaskListSnapshot` (из [фичи 009](../009-tasks-nav-refresh/data-model.md)) не меняется: `(Items, ProjectFilterId, ProjectName, IsInbox)`.

## 6. Управление списком (представление, изменено)

`Application/Todoist/Tasks/Common/TaskListRenderer.cs`.

Формат страницы (изменены только строка срока и раскладка кнопок):

```text
Проект «<Актуальное имя проекта | Входящие>».
Задачи: <N>. Показаны <X>–<Y>.

[<отступ>][⬜|☑️] <название> · <срок>          ← срок компактный (<sub>)
...
[‹ Назад] [Показать ещё] [🔄 Обновить]         ← одна строка управления
```

- `<срок>` — «Сегодня»/«Завтра»/`дд.мм.гггг`[ `ЧЧ:ММ`]/«Без срока», `TelegramRichMuted` (Bot → `<sub>`).
- Одна строка управления: «‹ Назад» только при `safePage > 0`; «Показать ещё» только при `safePage < totalPages-1`; «🔄 Обновить» — всегда. `PageSize = 20`.
- Callback-данные (`td:tasks:page:<N>`, `td:tasks:refresh`, `td:tasks:done/reopen:<id>`, legacy `td:tasks:more`) — без изменений (фича 009).
- Fallback: plain-текст `[отступ]⬜/☑️ <название> · <срок>` + одна строка управления теми же кнопками.

## 7. Callback-данные (без изменений)

Из фичи 009; фича 010 новых callback не вводит. `TaskCallbackData` остаётся прежним.

| Маркер | Значение | Назначение |
|--------|----------|-----------|
| done/reopen | `td:tasks:done:<id>` / `td:tasks:reopen:<id>` | Завершить/вернуть |
| page | `td:tasks:page:<N>` | Перейти на страницу |
| refresh | `td:tasks:refresh` | Обновить на месте |
| more | `td:tasks:more` | legacy-алиас |

## 8. Тексты (изменено)

`Application/Commands/Help/HelpMessages.cs`, `Application/Commands/Start/StartMessages.cs` — краткое упоминание, что `/add` убирает сообщение с командой и обновляет открытый список, а срок в `/tasks` показан компактнее. `TasksMessages`/`TaskMessages`/`AddMessages` по существу не меняются.

## 9. Состояния и переходы

Новых состояний FSM нет.

- **Компактный срок**: без переходов — только маппинг `<sub>` в Bot-слое.
- **Один ряд кнопок**: без переходов — только раскладка.
- **`/add`**: сообщение-команда → удаление (best-effort); открытый список → `TryEditRichMessageAsync` (тот же `MessageId`); при неудаче → `DeleteMessage` + `SendRichMessageAsync` (новый `MessageId`).
- **Идемпотентность/устаревшие/чужие** — как MVP 3/фичи 007–009; повторный `/add` безопасно обновляет актуальный список.

## 10. Что изменяется

| Сущность | Было (фича 009) | Стало (фича 010) |
|----------|-----------------|------------------|
| Маппинг срока | `TelegramRichMuted` → `<i>` | `TelegramRichMuted` → `<sub>` |
| Кнопки списка | навигация и «Обновить» в разных строках | одна строка `[‹ Назад] [Показать ещё] [🔄 Обновить]` (rich и fallback) |
| `CommandContext` | `(TelegramUserId, Text, User)` | + `MessageId` |
| `IBotUpdateRouter.RouteMessageAsync` | `(profile, text, ct)` | + `long? messageId` |
| `ITelegramMessageSender` | без удаления | + `TryDeleteMessageAsync` |
| `ITaskListViewStore` | `Get/Save/Remove` | + `GetLatestAsync` |
| `/add` | подтверждение | + удаление команды + обновление/замена открытого списка |
| `PageSize`/callback/БД/миграции/команды/endpoint-ы/пакеты | — | без изменений |
