# Data Model: Строка задачи — чекбокс вместо эмодзи (фича 007)

**Feature**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Research**: [research.md](./research.md)

## 1. Постоянное хранилище

Фича **не вводит** новых таблиц, полей БД и EF Core-миграций. Источник истины — Todoist (как в MVP 3); снимок списка — краткоживущий in-memory (`ITaskListViewStore`). Меняется только **представление строки** и добавляется операция **возврата** задачи. Новых хранимых сущностей нет.

## 2. Представление задачи в списке

### 2.1. `TaskListItem` (изменено)

Элемент краткоживущего снимка списка (`Application/Todoist/Tasks/Common/TaskListView.cs`).

| Поле | Тип | Обязательно | Описание |
|------|-----|-------------|----------|
| `TaskId` | string (opaque) | да | Стабильный идентификатор Todoist; используется в `callback_data`, не отображается |
| `Title` | string | да | Название задачи; нормализуется и обрезается до `MaxTitleLength` при отображении |
| `DueText` | string | да | Срок: «Сегодня»/«Завтра»/дата[/время]/«Без срока» — как MVP 3 |
| `DueSortKey` | DateTime? | нет | Ключ сортировки по сроку (без изменений) |
| ~~`PriorityEmoji`~~ | — | **удалено** | Эмодзи приоритета больше не отображается (spec FR-002) |
| `IsBold` | bool | да | Признак «высокий приоритет»: `true` для `P1`/`P2` (внутренние ключи 1/2); задаёт жирное начертание названия (FR-003) |
| `PrioritySortKey` | int | да | Ключ важности (`5 - apiPriority`); **вторичный** ключ порядка (при равенстве) |
| `IsCompleted` | bool | да | Признак «завершено в этом просмотре»; задаёт `☑️` и действие возврата (FR-006) |

**Инварианты**:

- `TaskId` — непустой, `[A-Za-z0-9_-]`, ≤ 40 символов (существующая проверка `TaskCallbackData`).
- `IsBold == true` ⟺ `PrioritySortKey ≤ 2` (P1/P2); соответствие стабильно (R-01).
- `Title`/`DueText` при попадании в HTML экранируются (`&`, `<`, `>`; `"` в атрибутах); в модели хранится «сырой» нормализованный текст.
- Порядок `Items` уже отсортирован (R-08) и при пагинации не пересортировывается.

### 2.2. Соответствие приоритета (UI ↔ API)

| UI | `IsBold` | `PrioritySortKey` | API `priority` | Смысл |
|----|----------|-------------------|----------------|-------|
| Жирный | true | 1 | 4 | срочный (наивысший) |
| Жирный | true | 2 | 3 | высокий |
| Обычный | false | 3 | 2 | средний |
| Обычный | false | 4 | 1 | обычный (низший) |

Приоритет (`PrioritySortKey`) — вторичный ключ порядка (применяется при равенстве основных ключей, затем название). В строке отображается только эффект `IsBold`.

### 2.3. `TaskListView` (без изменений)

`(OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items, ProjectFilterId, ProjectName, IsInbox)` — сохраняется как есть. Снимок не источник истины; не хранится в БД.

## 3. Нейтральная модель насыщенного сообщения (`Application/Abstractions`)

Транспортно-независимое представление (введено фичей 006); фича 007 **дополняет** его жирным текстом.

```text
TelegramRichMessage
├── Paragraphs : IReadOnlyList<TelegramRichParagraph>
│     └── Inlines : IReadOnlyList<ITelegramRichInline>
│           ├── TelegramRichText(Text)                        — обычный текст (экранируется)
│           ├── TelegramRichBold(Text)                        — НОВОЕ: полужирный текст → HTML <b>…</b>
│           └── TelegramRichAction(Label, CallbackData, Style) — инлайн-кнопка-действие
└── ButtonRows : IReadOnlyList<TelegramRichButtonRow>
      └── Buttons : IReadOnlyList<TelegramRichButton(Label, CallbackData, Style)>

TelegramRichFallback(Text, ButtonRows)   — plain-представление для деградации
enum TelegramButtonStyle { Default, Primary, Success, Danger, Link }
```

**Правила**:

- `TelegramRichAction.Label` для чекбокса = `⬜` (завершение) или `☑️` (возврат); стиль = `Link`.
- `TelegramRichAction.CallbackData` = `td:tasks:done:<taskId>` или `td:tasks:reopen:<taskId>` (1–64 байта, без секретов/содержимого).
- `TelegramRichBold.Text` содержит название **вместе со сроком** (`<название> · <срок>`) для `P1`/`P2`; иначе строка — `TelegramRichText`.
- `ButtonRows` — до одной строки с «Показать ещё» (`td:tasks:more`).
- `TelegramRichFallback` — plain-текст (`⬜/☑️ <название> · <срок>`) + кнопки `⬜/☑️ <название>` и «Показать ещё».
- Модель не содержит HTML/telegram-специфики; конвертация в HTML — в Bot-слое.

## 4. `RenderedTaskList` (без структурных изменений)

```text
RenderedTaskList
├── Message : TelegramRichMessage     — содержимое страницы (заголовок, строки-чекбоксы, «Показать ещё»)
└── Fallback : TelegramRichFallback   — plain-текст + inline-клавиатура для деградации
```

## 5. Страница списка (формат)

**Заголовок** (как MVP 3/фича 005): `Проект «X».` / `Задачи: N. Показаны X–Y.`

**Строка задачи** (пример): `[⬜|☑️] <название> · <срок>` — чекбокс-действие в начале, без номера и без эмодзи приоритета. **Жирным** выделено название для `P1`/`P2`. `TaskListItem.IsCompleted = false` → `⬜` (`td:tasks:done:<id>`); `true` → `☑️` (`td:tasks:reopen:<id>`).

**Порядок** (FR-010, без изменений): со сроком ↑ → без срока (новые ↓); при равенстве — `P1`→`P4`, затем название; одинаков на всех страницах.

**Пагинация**: блок-строка «Показать ещё», если есть следующая страница.

## 6. Состояния и переходы

Новых состояний FSM нет.

- **Завершение**: нажатие `⬜` → `CallbackDispatcher` → `CompleteTaskCallbackHandler` → проверка по снимку владельца → `POST /tasks/{id}/close` → `IsCompleted = true` → перерисовка (`☑️`).
- **Возврат**: нажатие `☑️` → тот же обработчик → проверка по снимку → `POST /tasks/{id}/reopen` → `IsCompleted = false` → перерисовка (`⬜`).
- Идемпотентность: `⬜` по уже завершённой → `AlreadyCompleted` (без вызова Todoist); `☑️` по активной → `AlreadyActive`. `ViewExpired`/`NotInView`/`TaskNotFound` — как MVP 3.

## 7. Что удаляется/переименовывается

| Было (фича 006) | Стало (фича 007) |
|-----------------|------------------|
| `TaskListItem.PriorityEmoji` (🔴…⚪) | `TaskListItem.IsBold` (bool) |
| Строка `N. <эмодзи> <название> · <срок> [✅]` | Строка `⬜/☑️ <название> · <срок>` |
| Инлайн-действие `✅` (`td:tasks:done:<id>`) | Чекбокс `⬜/☑️` (`td:tasks:done:<id>` / `td:tasks:reopen:<id>`) |
| Действие только «завершить» | «завершить» (`close`) и «вернуть» (`reopen`) |
| `RenderedTaskList.Fallback` с «Выполнить N» | Fallback-кнопки `⬜/☑️ <название>` |
| Завершённая задача без действия (`✔ … (выполнено)`) | Завершённая задача с действием `☑️` (возврат) |
