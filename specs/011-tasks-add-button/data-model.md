# Data Model: Кнопка «Добавить» в списке и добавление задачи в том же сообщении (фича 011)

**Feature**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Research**: [research.md](./research.md)

## 1. Постоянное хранилище

Фича **не вводит** новых таблиц, полей БД и EF Core-миграций.

- Состояние диалога — существующая колонка `Users.State` (`HasConversion<string>()`, ≤64). Значение `DialogState.AwaitingTaskText = 2` **уже существует** в enum и хранится строкой; миграция не требуется.
- Источник истины — Todoist; снимок списка остаётся краткоживущим in-memory (`ITaskListViewStore`, `IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`).
- Целевое сообщение списка для цикла добавления — новый **in-memory** `ITaskAddTargetStore` (per-user `MessageId`); не переживает перезапуск (как и снимок). Собственной копии задач нет.

## 2. Кнопка «➕ Добавить» и callback-данные

`Application/Todoist/Tasks/Common/TaskCallbackData.cs` (дополнение к фиче 009/010):

| Маркер | Значение | Назначение |
|--------|----------|-----------|
| add | `td:tasks:add` | Нажатие кнопки «➕ Добавить» в списке |

```text
public const string Add = "td:tasks:add";
public static bool IsAdd(string data) => string.Equals(data, Add, StringComparison.Ordinal);
```

**Инварианты**: `callback_data` детерминирован, ≤64 байт, без секретов и содержимого задач (FR-029). Прочие маркеры (`done`/`reopen`/`page`/`refresh`/`more`) не меняются.

## 3. Целевое сообщение списка: `ITaskAddTargetStore` (новое)

`Application/Todoist/Tasks/Common/ITaskAddTargetStore.cs`; реализация `Infrastructure/Caching/MemoryTaskAddTargetStore.cs` (`ConcurrentDictionary<long,long>`, singleton).

```text
Task SetAsync(TelegramUserId telegramUserId, long messageId, CancellationToken cancellationToken)
Task<long?> TakeAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)   // получить и очистить
Task ClearAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
```

**Инварианты**:

- Ключ — `TelegramUserId`; хранится только `MessageId` сообщения списка (не секрет, не содержимое задачи).
- In-memory, не переживает перезапуск; отсутствие записи → `null` (деградация: подтверждение без «мёртвых» кнопок, FR-012).
- `SetAsync` вызывается на нажатии «➕ Добавить»; `TakeAsync` — при обработке текста; `ClearAsync` — при `/cancel`/смене команды.
- Никакой доступ к чужому target невозможен (принцип II).

## 4. Состояние диалога и переходы (FSM)

`Domain/Enums/DialogState.cs` — **без изменений**; используется `AwaitingTaskText`.

| Из состояния | Событие | В состояние | Действие |
|--------------|---------|-------------|----------|
| `None` | нажатие «➕ Добавить» (при активной привязке) | `AwaitingTaskText` | попап-подсказка; `target = MessageId` |
| `None` | нажатие «➕ Добавить» (нет/`Invalid` привязки) | `None` | попап с RU-ошибкой; режим не активируется |
| `AwaitingTaskText` | обычный текст | `AwaitingTaskText` | `AddTaskFromListService`: создать задачу, обновить список; режим сохраняется (Q2: B) |
| `AwaitingTaskText` | `/cancel` | `None` | очистить target; RU-сообщение об отмене |
| `AwaitingTaskText` | другая команда | `None` | очистить target; команда обрабатывается обычным диспетчером |
| `AwaitingTaskText` | пустой/слишком длинный текст | `AwaitingTaskText` | RU-сообщение; режим сохраняется (повтор) |
| `AwaitingTaskText` | ошибка проекта/создания | `AwaitingTaskText` | RU-сообщение; режим сохраняется (повтор/`/cancel`) |

**Инварианты**: переходы детерминированы; состояние персистентно (`User.State`, БД); неожиданный шаг → RU-сообщение (принцип IV). Хранилище состояния — не статическое поле в памяти процесса.

## 5. Поток создания задачи из списка (новое)

`Application/Todoist/Tasks/Add/AddTaskFromListService.cs`.

```text
HandleAsync(CommandContext context, CancellationToken ct):
1. validated = TaskContentValidator.Validate(context.Text)
     пусто/длинно → SendTextAsync(RU); keep state; return.
2. target = ProjectSelectionService.ResolveTargetForCreateAsync(userId)
     ошибка → SendTextAsync(RU); keep state; return.
3. execution = TodoistTaskAccess.ExecuteAsync(userId, CreateTaskAsync(access, validated, projectId))
     ошибка → SendTextAsync(RU); keep state; return.
4. TryDeleteMessageAsync(userId, context.MessageId)            // best-effort, ошибка проглатывается
5. refreshed = TaskListRefresher.RefreshLatestAsync(userId)
     если false и addTarget = ITaskAddTargetStore.TakeAsync(userId) не null
        → TaskListRefresher.RebuildAsync(userId, addTarget)    // устаревший снимок: свежий список в том же сообщении
6. если список не обновлён → подтверждение создания (как /add, MVP 3/фича 004)
7. keep state = AwaitingTaskText                               // Q2: B
```

**Инварианты**:

- Нормальный случай: новое сообщение-список **не** отправляется; число сообщений списка не растёт (SC-003).
- Устаревший снимок: `RebuildAsync` показывает свежий список в том же сообщении; при нередактируемости — удаляет старое и отправляет новое (без дубликатов, фича 010).
- Нет открытого списка → подтверждение; список не навязывается (FR-011/FR-012).
- Все операции — в контексте `TelegramUserId`; создание — своим токеном (принцип II); ожидаемые ошибки — через `Result` (принцип VI).

## 6. Нажатие «➕ Добавить» (новое)

`Application/Todoist/Tasks/Add/TasksAddCallbackHandler.cs`.

```text
HandleAsync(TelegramUserProfile profile, TelegramCallback callback, CancellationToken ct):
1. callback.MessageId is null → AnswerCallbackAsync(ViewExpired); return.
2. binding = ITodoistBindingRepository.GetByTelegramUserIdAsync(userId)
     null / Invalid → AnswerCallbackAsync(NotLinked/RelinkRequired); return.   // режим не активируется
3. user = IUserRepository.GetByTelegramUserIdAsync(userId); user.State = AwaitingTaskText; SaveChangesAsync.
4. ITaskAddTargetStore.SetAsync(userId, callback.MessageId).
5. AnswerCallbackAsync(callback.Id, AddMessages.AddPrompt).                    // попап-подсказка
```

**Инварианты**: попап — только показ (ввода не принимает); состояние и target — per-user; повторное нажатие идемпотентно (переустанавливает то же состояние/target).

## 7. Представление списка (изменено)

`Application/Todoist/Tasks/Common/TaskListRenderer.cs`. Меняется только **ряд управления** (добавляется «➕ Добавить») и пустое состояние.

```text
Проект «<Актуальное имя проекта | Входящие>».
Задачи: <N>. Показаны <X>–<Y>.

[<отступ>][⬜|☑️] <название> · <срок>
...
[‹ Назад] [Показать ещё] [🔄 Обновить] [➕ Добавить]     ← один ряд управления
```

- «‹ Назад» — только при `PageIndex > 0`; «Показать ещё» — только при наличии следующей; «🔄 Обновить» и «➕ Добавить» — всегда. `PageSize = 20`.
- Пустое состояние (`RenderNotice`/`TasksCommandHandler`): текст об отсутствии задач + кнопки `[➕ Добавить] [🔄 Обновить]`.
- Fallback: plain-текст `[отступ]⬜/☑️ <название> · <срок>` + **одна** строка управления теми же кнопками.
- Callback-данные строк-задач и навигации — без изменений.

## 8. Тексты (изменено)

- `Application/Todoist/Tasks/Add/AddMessages.cs`: `AddPrompt` (попап-подсказка), `AddCancelled` (отмена), тексты пустого/длинного текста (или переиспользование `TaskErrors`).
- `Application/Routing/DialogStateGuardMessages.cs`: тексты ветки `AwaitingTaskText` (если не вынесены в `AddMessages`).
- `Application/Commands/Help/HelpMessages.cs`, `Application/Commands/Start/StartMessages.cs`: упоминание кнопки «➕ Добавить» и режима ввода.
- `TasksMessages`/`TaskMessages` по существу не меняются.

## 9. Что изменяется

| Сущность | Было (фича 010) | Стало (фича 011) |
|----------|-----------------|------------------|
| Ряд управления `/tasks` | `[‹ Назад] [Показать ещё] [🔄 Обновить]` | + `[➕ Добавить]` (rich и fallback) |
| Пустой список | текст без кнопок | текст + `[➕ Добавить] [🔄 Обновить]` |
| `TaskCallbackData` | `done/reopen/page/refresh/more` | + `add` (`td:tasks:add`) |
| `DialogState` | `AwaitingTaskText` не используется | используется как режим добавления |
| `ITaskAddTargetStore` | — | НОВОЕ (in-memory, per-user `MessageId`) |
| `TasksAddCallbackHandler` | — | НОВОЕ (нажатие кнопки) |
| `AddTaskFromListService` | — | НОВОЕ (текст → задача → in-place) |
| `DialogStateGuard` | `AwaitingTaskText` → unexpected | ветка `AwaitingTaskText` (текст/отмена/команда) |
| БД/миграции/`/add`/дерево/порядок/чекбоксы/навигация/обновление | — | без изменений |
