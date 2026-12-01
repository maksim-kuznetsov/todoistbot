# Data Model: Дерево вложенных задач и увеличенная страница списка (фича 008)

**Feature**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Research**: [research.md](./research.md)

## 1. Постоянное хранилище

Фича **не вводит** новых таблиц, полей БД и EF Core-миграций. Источник истины — Todoist (как в MVP 3); снимок списка — краткоживущий in-memory (`ITaskListViewStore`). Меняются только **представление списка** (дерево + отступ) и **размер порции** по умолчанию. Новых хранимых сущностей нет; `ParentId` используется лишь при построении дерева и в снимок в виде отдельного поля не сохраняется (в снимке — уже развёрнутые элементы с `Depth`).

## 2. Внешний read-model задачи (изменено)

### 2.1. `TodoistTask` (изменено)

`Application/Abstractions/TodoistTask.cs`.

| Поле | Тип | Обязательно | Описание |
|------|-----|-------------|----------|
| `Id` | string (opaque) | да | Стабильный идентификатор Todoist; используется в `callback_data`, не отображается |
| `Content` | string | да | Название задачи |
| `ProjectId` | string? | нет | Проект задачи; `null` ⇒ «Входящие» (фича 005) |
| `Priority` | int (1–4) | да | Приоритет API (4 — наивысший) |
| `Due` | `TodoistDue?` | нет | Срок |
| `Checked` | bool | да | Задача завершена |
| `IsDeleted` | bool | да | Задача удалена |
| `AddedAt` | `DateTimeOffset?` | нет | Дата создания (ключ «новые выше») |
| **`ParentId`** | string? | **нет** | **НОВОЕ:** идентификатор родительской задачи (`parent_id`); `null` — верхний уровень |

**Инварианты**: `Id` непустой; `ParentId` нормализуется (пустое/отсутствующее → `null`); `ParentId == Id` трактуется как «нет родителя» (R-02).

### 2.2. Источник данных

`TodoistApiClient.TaskDto` получает `[JsonPropertyName("parent_id")] public string? ParentId`; `MapTask` пробрасывает его в `TodoistTask`. Прочие поля/логика без изменений.

## 3. Представление задачи в списке (изменено)

### 3.1. `TaskListItem` (изменено)

`Application/Todoist/Tasks/Common/TaskListView.cs`.

| Поле | Тип | Обязательно | Описание |
|------|-----|-------------|----------|
| `TaskId` | string (opaque) | да | Стабильный идентификатор; `callback_data` |
| `Title` | string | да | Название; нормализуется и обрезается до `MaxTitleLength` при отображении |
| `DueText` | string | да | Срок «Сегодня»/«Завтра»/дата[/время]/«Без срока» |
| `DueSortKey` | DateTime? | нет | Ключ сортировки по сроку |
| `IsBold` | bool | да | `true` для `P1`/`P2` (фича 007) |
| `PrioritySortKey` | int | да | Вторичный ключ порядка (при равенстве) |
| `IsCompleted` | bool | да | Завершено в этом просмотре → `☑️` и возврат |
| **`Depth`** | int | **да** | **НОВОЕ:** уровень вложенности, 0 — корень; задаёт отступ |

**Инварианты**:

- `Depth >= 0`; корни имеют `Depth == 0`.
- `Depth` подзадачи = `Depth` родителя + 1 (до кэпа отображения, см. §5), но не более `MaxIndentDepth` при рендере.
- Порядок `Items` — результат обхода дерева «в глубину» (R-02); при пагинации не пересортировывается.
- `IsBold == true` ⟺ `PrioritySortKey ≤ 2`; отступ на это не влияет.

### 3.2. `TaskListView` (без изменений)

`(OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items, ProjectFilterId, ProjectName, IsInbox)` — сохраняется. Снимок содержит уже развёрнутое дерево (`Items` с `Depth`); не источник истины; не хранится в БД.

## 4. Алгоритм построения дерева (`TaskListRenderer.MapAndSort`)

Вход — уже отфильтрованный набор активных задач (`TaskProjectFilter.FilterByProject`).

```text
1. candidates : id -> Candidate{ TaskId, Title, DueText, DueSortKey, IsBold, PrioritySortKey, AddedAt, ParentId }
2. hasPresentParent(c) = ParentId ≠ null ∧ c ∈ candidates ∧ ParentId ≠ c.TaskId
3. roots = [ c | ¬hasPresentParent(c) ]        // детерминированно, сортируются CompareCandidates
4. children : parentId -> [ дети ]
5. visited = {} ; result = []
6. for root in sorted(roots): dfs(root, 0)
7. // циклы/самородитель: узлы, не достигнутые из корней
   unvisited = candidates \ visited, sorted(CompareCandidates)
   for node in unvisited: dfs(node, 0)
8. dfs(node, depth):
     if node ∈ visited: return
     visited.add(node)
     result.add(TaskListItem(..., Depth = depth))
     for child in sorted(children[node]): dfs(child, depth + 1)
```

**Свойства**:

- Задачи не теряются: каждая либо в поддереве корня, либо добавлена в шаге 7.
- Циклы безопасны: `visited` прерывает обход; порядок детерминирован.
- Порядок соседей — `CompareCandidates` (срок ↑ → без срока новые ↓; равенство — `PrioritySortKey`, название, `TaskId`).
- Сложность — O(n log n) (сортировки) по числу отфильтрованных задач.

## 5. Конфигурация

`Application/Configuration/TaskManagementOptions.cs`:

| Параметр | Значение | Описание |
|----------|----------|----------|
| `PageSize` | **20** (было 10) | Задач на страницу; меньше страниц (spec FR-008) |
| `ViewLifetimeMinutes` | 15 | Без изменений |
| `MaxContentLength` | 500 | Без изменений |
| `MaxTitleLength` | 120 | Без изменений |
| `OverallTimeoutSeconds` | 15 | Без изменений |
| **`TreeIndentSize`** | **2** | **НОВОЕ:** неразрывных пробелов `\u00A0` на уровень отступа |
| **`MaxIndentDepth`** | **5** | **НОВОЕ:** максимальная видимая глубина отступа (задача/действие сохраняются) |

`appsettings.json`: `"Tasks": { "PageSize": 20, ... }`.

## 6. Формат страницы (представление)

**Заголовок** (без изменений): `Проект «X».` / `Задачи: N. Показаны X–Y.`

**Строка задачи**:

```text
[<indent>][⬜|☑️] <название> · <срок>
```

- `<indent>` — `\u00A0` × (`min(Depth, MaxIndentDepth)` × `TreeIndentSize`) перед чекбоксом; у корней отсутствует.
- `<название>` — нормализовано, обрезано до `MaxTitleLength`; **жирное** для `P1`/`P2`, обычное для `P3`/`P4`.
- `⬜` (`td:tasks:done:<id>`) — активная; `☑️` (`td:tasks:reopen:<id>`) — завершённая в снимке.

**Порядок**: дерево «в глубину»; соседи — по правилам фич 006/007 (R-03). Единый порядок на всех страницах.

**Пагинация**: развёрнутое дерево режется на порции `PageSize` (по умолчанию 20); блок-строка «Показать ещё» (`td:tasks:more`), если есть следующая страница. Ветка может продолжиться на следующей странице (R-05).

## 7. Состояния и переходы

Новых состояний FSM нет.

- **Завершение**: `⬜` → `CallbackDispatcher` → `CompleteTaskCallbackHandler` → проверка по снимку владельца → `POST /tasks/{id}/close` → `IsCompleted = true` → перерисовка (`☑️`). Родитель остаётся видимым; подзадачи — под ним (R-07/R-12).
- **Возврат**: `☑️` → тот же обработчик → `POST /tasks/{id}/reopen` → `IsCompleted = false` → перерисовка (`⬜`); место в дереве сохраняется.
- Идемпотентность/устаревшие/чужие — как MVP 3/фича 007.

## 8. Что удаляется/добавляется/меняется

| Сущность | Было (фича 007) | Стало (фича 008) |
|----------|-----------------|------------------|
| `TodoistTask` | без родителя | + `ParentId` (`parent_id`) |
| `TaskListItem` | плоский элемент | + `Depth` (уровень вложенности) |
| `MapAndSort` | плоская сортировка | построение дерева + обход «в глубину» |
| Строка | `⬜/☑️ <название> · <срок>` | `[отступ]⬜/☑️ <название> · <срок>` |
| `PageSize` | 10 | 20 |
| Опции | — | + `TreeIndentSize`, + `MaxIndentDepth` |
| БД/миграции/команды/endpoint-ы/пакеты | — | без изменений |
