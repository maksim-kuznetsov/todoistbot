# Data Model: Навигация по страницам, приглушённый срок и кнопка обновления (фича 009)

**Feature**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Research**: [research.md](./research.md)

## 1. Постоянное хранилище

Фича **не вводит** новых таблиц, полей БД и EF Core-миграций. Источник истины — Todoist; снимок списка — краткоживущий in-memory (`ITaskListViewStore`, `IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`). Меняются только **представление строки** (приглушённый срок), **элементы управления** (навигация, обновление) и добавляется перезагрузка снимка под тем же `MessageId`. Новых хранимых сущностей нет; `PageIndex` и фильтр проекта уже присутствуют в снимке.

## 2. Нейтральная модель rich-сообщения (изменено)

`Application/Abstractions/TelegramRichMessage.cs`.

| Элемент | HTML (Bot-слой) | Назначение |
|---------|-----------------|-----------|
| `TelegramRichText(text)` | экранированный текст | Обычный текст |
| `TelegramRichBold(text)` | `<b>…</b>` | Название задачи `P1`/`P2` |
| **`TelegramRichMuted(text)`** | **`<i>…</i>`** | **НОВОЕ:** второстепенный срок (дата/«Без срока») |
| `TelegramRichAction(label, data, style)` | `<tg-button …>` | Инлайн-действие-чекбокс |
| `TelegramRichParagraph(inlines)` | `<p>…</p>` | Параграф |
| `TelegramRichButtonRow(buttons)` | `<tg-button-row …>` | Блок-строка кнопок |

**Инварианты**:

- `TelegramRichMuted` — обычный инлайн; текст экранируется как и любой другой (`&`, `<`, `>`).
- Модель остаётся транспортно-нейтральной: HTML (`<i>`) формирует только `RichMessageHtmlBuilder` (принцип I).

## 3. Представление задачи в списке (без структурных изменений)

`Application/Todoist/Tasks/Common/TaskListView.cs`.

### 3.1. `TaskListItem` (без изменений)

`(TaskId, Title, DueText, DueSortKey, IsBold, PrioritySortKey, IsCompleted, Depth)` — сохраняется. Приглушение срока — **решение рендера**, а не хранимое поле (аналогично жирному приоритету, который вычисляется из `PrioritySortKey` на этапе рендера). Новых полей не требуется.

### 3.2. `TaskListView` (без изменений)

`(OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items, ProjectFilterId, ProjectName, IsInbox)` — сохраняется. `PageIndex` — 0-based; при обновлении снимок перезаписывается под тем же `MessageId` с обновлёнными `Items`, `CreatedAtUtc` и клампленным `PageIndex`.

## 4. Общая загрузка списка (новое)

`Application/Todoist/Tasks/Common/TaskListLoader.cs`.

```text
public sealed record TaskListSnapshot(
    IReadOnlyList<TaskListItem> Items,
    string? ProjectFilterId,
    string ProjectName,
    bool IsInbox);

TaskListLoader.LoadAsync(TelegramUserId, TodoistAccessContext access, CancellationToken)
    -> Result<TaskListSnapshot>
```

Поведение (перенесено из `TasksCommandHandler.LoadTasksAsync`):

```text
1. tasksTask = apiClient.GetActiveTasksAsync(access.AccessToken); projectsTask = apiClient.GetProjectsAsync(...)
2. оба успешны (иначе Result.Failure с ошибкой)
3. selectedProjectId = projectSelection.GetSelectedProjectIdAsync(userId)
4. эффективный проект: нет выбора / Inbox → «Входящие» (inboxId); иначе — проект по id,
   отсутствие → ProjectUnavailable (без silent fallback)
5. filtered = TaskProjectFilter.FilterByProject(tasks, projects, isInbox ? null : effectiveId, inboxId)
6. Items = renderer.MapAndSort(filtered)   // дерево, обход «в глубину» (фича 008)
7. → TaskListSnapshot(Items, ProjectFilterId, ProjectName, IsInbox)
```

**Инварианты**: вызывается внутри `TodoistTaskAccess.ExecuteAsync` (свой токен, общий таймаут, per-user lock); не расширяет доступ; не сохраняет копию задач.

## 5. Алгоритм навигации и обновления

### 5.1. Рендер страницы (`TaskListRenderer.Render`)

```text
total = Items.Count
pageSize = max(1, options.PageSize)          // 20
totalPages = max(1, ceil(total / pageSize))
safePage = clamp(view.PageIndex, 0, totalPages-1)
page = Items.Skip(safePage*pageSize).Take(pageSize)
```

- Заголовок: `Проект «X».` / `Задачи: N. Показаны X–Y.` (без изменений; `X`/`Y` — от `safePage`).
- Строка: `[отступ?] [чекбокс-действие] " " [Bold|Text](название) " · " [Muted](срок)`.
- Кнопки-строки:
  - навигация (если `safePage > 0` — «‹ Назад» → `td:tasks:page:<safePage-1>`; если `safePage < totalPages-1` — «Показать ещё» → `td:tasks:page:<safePage+1>`);
  - «🔄 Обновить» → `td:tasks:refresh` (всегда).
- `RenderNotice(text)` — уведомление (пустой список после обновления): один параграф + fallback, без кнопок.

### 5.2. Навигация (`TasksPageCallbackHandler`)

```text
data: td:tasks:more (legacy → target = PageIndex+1) | td:tasks:page:<N>
1. нет MessageId → ViewExpired
2. снимок по (TelegramUserId, MessageId); нет/истёк → ViewExpired
3. аккаунт снимка ≠ аккаунт пользователя → Remove + ViewExpired
4. totalPages = ceil(Items.Count / PageSize); target = clamp(N, 0, totalPages-1)
5. target == PageIndex → ответ «Это первая страница»/«Это все задачи» (без перерисовки)
6. иначе → Render(view { PageIndex = target }); TryEditRichMessageAsync(тот же MessageId); Save; ответ «Страница обновлена»
```

### 5.3. Обновление (`TasksRefreshCallbackHandler`)

```text
data: td:tasks:refresh
1. нет MessageId → ViewExpired
2. снимок по (TelegramUserId, MessageId); нет/истёк → ViewExpired
3. через TodoistTaskAccess.ExecuteAsync:
     аккаунт снимка ≠ аккаунт токена → ViewExpired
     snapshot = TaskListLoader.LoadAsync(...)     // текущий эффективный проект
4. ошибка загрузки → ответ RU (MapError); текущее сообщение НЕ перерисовывается
5. Items пусто → RenderNotice(TasksMessages.EmptyInProject(projectName, isInbox));
     TryEditRichMessageAsync(тот же MessageId); Remove снимка; ответ «Список обновлён»
6. иначе → totalPages = ceil(Items.Count/PageSize);
     newView = view { Items, ProjectFilterId, ProjectName, IsInbox,
                      PageIndex = clamp(view.PageIndex, 0, totalPages-1),
                      CreatedAtUtc = now };
     Render(newView); TryEditRichMessageAsync(тот же MessageId); Save(newView); ответ «Список обновлён»
```

**Инварианты**: новое сообщение не отправляется (только `EditMessageText` существующего `MessageId`); число сообщений списка в чате не растёт (SC-004).

## 6. Callback-данные (изменено)

`Application/Todoist/Tasks/Common/TaskCallbackData.cs`.

| Маркер | Значение | Назначение |
|--------|----------|-----------|
| done | `td:tasks:done:<taskId>` | Завершить задачу (без изменений) |
| reopen | `td:tasks:reopen:<taskId>` | Вернуть задачу (без изменений) |
| **page** | **`td:tasks:page:<N>`** | **НОВОЕ:** переход на абсолютную страницу `N` (0-based) |
| **refresh** | **`td:tasks:refresh`** | **НОВОЕ:** обновить список на месте |
| more | `td:tasks:more` | legacy-алиас «следующая страница» (R-02) |

**Инварианты**: `N ≥ 0`; все значения ≤ 64 байт; без секретов/содержимого задач; принадлежность проверяется при обработке.

## 7. Тексты (изменено)

`Application/Todoist/Tasks/List/TasksMessages.cs`:

| Константа | Значение | Назначение |
|-----------|----------|-----------|
| `LastPage` | «Это все задачи.» | Существует; ответ на «вперёд» с последней страницы |
| **`FirstPage`** | **«Это первая страница.»** | **НОВОЕ:** ответ на «назад» с первой страницы |
| `PageUpdated` | «Страница обновлена.» | Существует; ответ на переход |
| **`Refreshed`** | **«Список обновлён.»** | **НОВОЕ:** успешное обновление |
| **`RefreshFailed`** | **«Не удалось обновить список. Отправьте /tasks, чтобы обновить.»** | **НОВОЕ:** ошибка обновления |

## 8. Формат страницы (представление)

```text
Проект «<Актуальное имя проекта | Входящие>».
Задачи: <N>. Показаны <X>–<Y>.

[<отступ>][⬜|☑️] <название> · <срок>          ← срок приглушён (<i>)
...
[‹ Назад]            [Показать ещё]             ← по необходимости
[🔄 Обновить]                                   ← всегда
```

- `<срок>` — «Сегодня»/«Завтра»/`дд.мм.гггг`[ `ЧЧ:ММ`]/«Без срока», второстепенным стилем.
- Навигация: «‹ Назад» только при `safePage > 0`; «Показать ещё» только при `safePage < totalPages-1`.
- «🔄 Обновить» — на всех страницах.

## 9. Состояния и переходы

Новых состояний FSM нет.

- **Навигация**: `td:tasks:page:<N>` → `TasksPageCallbackHandler` → перерисовка страницы `N` (тот же `MessageId`).
- **Обновление**: `td:tasks:refresh` → `TasksRefreshCallbackHandler` → перезагрузка задач проекта → перерисовка и перезапись снимка (тот же `MessageId`).
- **Завершение/возврат**: без изменений (фича 007/008).
- Идемпотентность/устаревшие/чужие — как MVP 3/фича 007; навигация идемпотентна за счёт абсолютной страницы.

## 10. Что удаляется/добавляется/меняется

| Сущность | Было (фича 008) | Стало (фича 009) |
|----------|-----------------|------------------|
| Нейтральная модель | `Text`, `Bold`, `Action` | + `Muted` (→ `<i>`) |
| Строка | `⬜/☑️ <название> · <срок>` | `… · <срок>` со `срок` = `Muted` |
| Кнопки списка | только «Показать ещё» | + «‹ Назад», + «🔄 Обновить» |
| Callback-данные | `more` | + `page:<N>`, + `refresh` |
| Загрузка списка | в `TasksCommandHandler` | вынесена в `TaskListLoader` |
| Обновление | нет | `TasksRefreshCallbackHandler` (edit того же сообщения) |
| `PageSize` | 20 | 20 (без изменений) |
| БД/миграции/команды/endpoint-ы/пакеты | — | без изменений |
