# Data Model: Список задач зависит от выбранного проекта (фича 005)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md) | **Date**: 2026-12-01

## Принципы

- **Ничего нового не сохраняется.** Нет новых полей, таблиц, EF-миграций, кэшей-источников истины. Фича переиспользует уже существующее per-user `User.SelectedProjectId` (фича 004) и эфемерный app-level снимок `TaskListView`.
- **Источник истины — Todoist.** Задачи и проекты не дублируются в собственном постоянном хранилище; список запрашивается заново при открытии `/tasks`; снимок `TaskListView` краткоживущий и не авторитетен. (MVP3-FR-016, spec FR-010, SC-010.)
- **Изоляция per-user.** Все данные привязаны к `TelegramUserId`; выбор проекта per-user; обращения к Todoist только персональной привязкой; нельзя показать/отфильтровать по чужому. (принцип II, spec FR-023/FR-024.)
- **Секретов нет.** `SelectedProjectId`, `ProjectId`, `ProjectName` не секреты; токены/refresh-token не в сообщениях/логах/callback/snapshot; callback ≤64 байт без содержимого задач. (принцип V, spec FR-024/FR-025.)

## Сущности

### Пользователь (профиль) — существующий, без изменений

`TodoistBot.Domain.Entities.User`, ключ `TelegramUserId`. Фича 005 не добавляет полей.

| Поле | Тип | Описание |
|------|-----|----------|
| `TelegramUserId` | `long` | Идентификатор пользователя Telegram; граница изоляции (принцип II). |
| `SelectedProjectId` | `string?` | **Фича 004.** Стабильный id выбранного проекта Todoist; `null`/пусто = «Входящие»; явный id Inbox эквивалентен `null`; per-user; не секрет; **источник эффективного проекта для фильтрации `/tasks`**; очищается при успешном `/unlink`; не меняется этой фичей. |
| `State` | `DialogState` | FSM; `/tasks` не меняет; `/cancel` не трогает выбор. |

### Эффективный проект (производное, не хранится отдельно)

Вычисляется на лету из `User.SelectedProjectId` + актуального `GET /projects`. Соответствует `ProjectSelection` фичи 004 (`SelectedProjectId`, `ProjectId`, `ProjectName`, `IsInbox`, `IsValid`) и `ProjectTarget`; переиспользуется `ProjectSelectionService`.

| Поле | Тип | Описание |
|------|-----|----------|
| `SelectedProjectId` | `string?` | Сохранённый выбор (нормализованный); `null`=«Входящие». |
| `ProjectId` | `string` | id эффективного проекта (Inbox → id Inbox или пусто, если не определён). |
| `ProjectName` | `string` | Актуальное название (Inbox → «Входящие»); для заголовка. |
| `IsInbox` | `bool` | Эффективный проект — «Входящие». |
| `IsValid` | `bool` | id найден в актуальном **своём** списке; иначе → `ProjectUnavailable`, no silent-fallback. |

**Правила (spec FR-002…FR-005, FR-018; research R1/R4/R5):**
- `null`/whitespace `SelectedProjectId` → Inbox.
- `SelectedProjectId == Inbox.Id` → Inbox (фича 004).
- Непустой `SelectedProjectId`, не Inbox, не найден в актуальном своём `GET /projects` → `ProjectUnavailable`; выбор **не** сбрасывается; ничего не показывается.
- Переименование проекта не меняет id → фильтр не сбрасывается; имя отображается актуальным.
- Выбор читается под per-user lock внутри `TodoistTaskAccess.ExecuteAsync`, согласованно с задачами/проектами.

### Проект Todoist — внешняя, только читается

`TodoistProject(Id, Name, IsInbox)`. Источник правды — Todoist (`GET /api/v1/projects`, все страницы); только свои активные проекты; Inbox системный, всегда доступен. Не сохраняется. Используется для: резолва эффективного проекта; проверки принадлежности; id Inbox; актуального имени; определения «неизвестный проект» (→ задача не показывается); имени в выводе. Длинные имена обрезаются для показа; фильтр по id. (spec FR-003/FR-004/FR-022; фича 004.)

### Задача Todoist — внешняя, только читается (+ завершение MVP3)

`TodoistTask(Id, Content, ProjectId, Priority, Due, Checked, IsDeleted)`. Источник правды — Todoist (`GET /api/v1/tasks`, все страницы, только активные). Не сохраняется в собственном постоянном хранилище. Содержимое/название задачи не меняются этой фичей; `ProjectId` не меняется этой фичей.

**Участие в отфильтрованном списке (spec FR-001/FR-003/FR-006; research R3/R4):**
- Исключаются: `Checked`, `IsDeleted`, пустой `Id`, пустые задачи/дубликаты.
- Принадлежит эффективному проекту X ⇔ `ProjectId == X.ProjectId` (ordinal).
- При эффективном Inbox ⇔ `ProjectId` пустой/`null` **или** `ProjectId == Inbox.Id`.
- `ProjectId` непустой, но не в актуальном своём списке проектов → **не показывается**; не считается Inbox; чужое недоступно.

**Отображаемые поля (MVP3-FR-010/FR-015, без изменений):** `Id`, `Content`, проект (актуальное имя / «Входящие»; обрезка), срок («Сегодня»/«Завтра»/дд.мм.гггг[ + время]; «Без срока»; пояс Todoist), приоритет `P1`–`P4`. Порядок MVP3-FR-012 внутри отфильтрованного набора. Для завершения используется `Id` + принадлежность аккаунту; выбор проекта при завершении не ограничивает (spec FR-012/FR-013; фича 004 FR-013).

### Просмотр списка (отфильтрованный снимок) — краткоживущий, не источник истины

`TaskListView`, app-level, per-user, `ITaskListViewStore`, TTL `TaskManagementOptions.ViewLifetimeMinutes` (по умолчанию 15 мин), привязка к `MessageId`, владельцу и `TodoistAccountId`. Хранит **отфильтрованный** набор `TaskListItem`, применённую страницу `PageIndex`, и данные о применённом фильтре для заголовка/согласованности. Не сохраняется в БД как копия задач; не источник истины; не секреты; не часть FSM. (spec FR-010/FR-015; research R6; MVP3 «Просмотр списка».)

Текущие поля `TaskListView(OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items)`. Расширяется служебными полями фильтра (не меняя смысл существующих):

| Доп. поле (предложение реализации) | Тип | Описание |
|-----------------------------------|-----|----------|
| `ProjectFilterId` | `string?` | id эффективного проекта (Inbox → id Inbox/`null`); для согласованности снимка; не секрет. |
| `ProjectName` | `string` | Имя показываемого проекта/«Входящие» для заголовка на всех страницах. |
| `IsInbox` | `bool` | Эффективный проект — Inbox. |

`TaskListItem` (запись внутри `TaskListView.Items`, MVP3, без изменений):

| Поле | Тип | Описание |
|------|-----|----------|
| `TaskId` | `string` | Стабильный id задачи Todoist; в callback (не секрет, но per-user; перепроверяется); без содержимого. |
| `Title` | `string` | Название задачи для показа (обрезается `TaskManagementOptions.MaxTitleLength`); **не сохраняется в БД**. |
| `ProjectName` | `string` | Имя проекта задачи/`ProjectMessages.InboxName`; не меняется фичей; **не сохраняется в БД**. |
| `DueText` | `string` | Читаемый срок/«Без срока»; **не сохраняется в БД**. |
| `DueSortKey` | `DateTime?` | Ключ сортировки срока; внутренний; **не сохраняется в БД**. |
| `PriorityLabel` | `string` | `P1`–`P4`. |
| `PrioritySortKey` | `int` | Ключ сортировки важности (P1→P4). |
| `IsCompleted` | `bool` | Помечается при «Выполнить»; завершённое не предлагается повторно. |

**Поведение снимка:** пагинация `PageIndex` + `PageSize`(10) по отфильтрованному `Items`; счётчики по `Items.Count`; «Показать ещё» если есть ещё; без повторов; смена выбора после открытия не переписывает открытое сообщение и не расширяет набор; новый `/tasks` — новый снимок по актуальному выбору; устаревшие/неизвестные callback → `ViewExpired`/`NotInView`; `TodoistAccountId` перепроверяется; `IsCompleted` в снимке при «Выполнить»; завершённая задача не предлагается повторно.

### `TaskManagementOptions` — существующая конфигурация, без изменений

`src/TodoistBot.Application/Configuration/TaskManagementOptions.cs`; секция `Tasks`. Фича 005 не меняет; секретов нет.

| Поле | Тип | Значение/ограничение |
|------|-----|----------------------|
| `PageSize` | `int` | Размер порции списка; по умолчанию `10`; отфильтрованный набор. |
| `ViewLifetimeMinutes` | `int` | TTL краткоживущего снимка `TaskListView`; по умолчанию `15`. |
| `MaxContentLength` | `int` | Предел длины названия задачи при создании (`/add`, MVP3); по умолчанию `500`; **фича 005 `/tasks` не меняет**. |
| `MaxTitleLength` | `int` | Обрезка названия задачи для показа; по умолчанию `120`. |
| `OverallTimeoutSeconds` | `int` | Общий таймаут операции с Todoist (`TodoistTaskAccess`); по умолчанию `15`. |

### `ITaskListViewStore` — существующий интерфейс, без изменений

`src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs`; `MemoryTaskListViewStore`. `GetAsync(TelegramUserId, MessageId, ...)`, `SaveAsync(TaskListView, ...)`, `RemoveAsync(...)` (`ITaskListViewStore.SaveAsync`, `ITaskListViewStore.GetAsync`, `ITaskListViewStore.RemoveAsync`); per-user; краткоживущий снимок; не источник истины; не постоянная копия задач. `TelegramUserId`/`TelegramCallback`/`TelegramButton`/`TelegramSentMessage` (MVP3) без изменений. `TaskCallbackData` (`More`, `BuildDone`, `TryParseDone`, `IsMore`) без изменений. `TaskListView.ProjectFilterId`/`.ProjectName`/`.IsInbox` сохраняются при `with`-переносах.

### Привязка Todoist — существующая, только читается (фича 004/MVP 2, без изменений)

`TodoistBot.Domain.Entities.TodoistBinding`, 1:1 к `User` (`UserId`→`User`, per-user; изоляция по `User.TelegramUserId`; принцип II). Фича 005 **не** добавляет/не меняет поля; секреты защищены. Не сохраняется/не показывается этой фичей.

| Поле | Тип | Описание |
|------|-----|----------|
| `Status` | `TodoistBindingStatus` | `Active`/`Invalid`; `Invalid` → `RelinkRequired`; no-Todoist-call при отсутствии привязки (`TodoistErrors.NotLinked`); не меняется фичей 005. |
| `TodoistUserId` | `string` | id аккаунта Todoist (не секрет); источник `TaskListView.TodoistAccountId`; перепроверяется для снимка/завершения. |
| `AccessTokenProtected` | `string` | Access token, зашифрованный Data Protection; не раскрывается. |
| `RefreshTokenProtected` | `string` | Refresh token, зашифрованный; не раскрывается. |

### Существующие типы результата (без изменений)

`Result`/`Result<T>`, `Error(code, message-RU)`. Переиспользуются `TodoistErrors` (`TodoistErrors.NotLinked`, `TodoistErrors.RelinkRequired`, `TodoistErrors.Unauthorized`, `TodoistErrors.UnauthorizedCode`, `TodoistErrors.RateLimited`, `TodoistErrors.Unavailable`, `TodoistErrors.UnauthorizedCode`…; `Unauthorized` использует `UnauthorizedCode`), `TaskErrors` (`TaskErrors.ListUnavailable`, `TaskErrors.OperationTimeout`, `TaskErrors.ViewExpired`, `TaskErrors.NotInView`, `TaskErrors.TaskNotFound`, `TaskErrors.InsufficientScope`…), `ProjectErrors.ProjectUnavailable`, `ProjectErrors.ProjectListUnavailable` (фича 004), `ProjectMessages.InboxName`=«Входящие». Новых кодов ошибок не вводится. (spec FR-018…FR-020; research R8; принцип VI.)

## Отношения

```text
User (TelegramUserId) 1 ── n TodoistBinding (принадлежит пользователю; токены защищены; не трогается)
User.SelectedProjectId (string?, null=Inbox) ──(по id)──► TodoistProject (Todoist, own; не хранится ботом)
                                                    │
TodoistProject (id, name, is_inbox)                  │ актуальный список → резолв эффективного проекта
                                                    ▼
TodoistTask (project_id) ──(фильтр по id, own, active)──► ОтфильтрованныйНабор ──► TaskListItem* ──► TaskListView(снимок, per-user, ephemeral)
```

## Переходы выбора (из фичи 004, без изменений; влияют на фильтр `/tasks`)

```text
(null) ──────────────► «Входящие»            // нет выбора / сброс / выбор Inbox / после /unlink
«Входящие»(Inbox.Id) ─► (null) ≡ «Входящие»  // фича 004 FR-015
ProjectId(X) ─────────► ProjectId(Y)         // смена через /project; следующий /tasks фильтрует по Y; не двигает задачи
ProjectId(X) ─────────► (null)               // сброс → «Входящие»
ProjectId(X) ─────────► (X удалён/архив/недоступен) ──► /tasks: ProjectUnavailable; выбор НЕ сбрасывается автоматически
ProjectId(X) ─────────► (X переименован) ──► фильтр сохранён; актуальное имя
```

Смена выбора + `/tasks` + страницы + «Выполнить» одного пользователя сериализованы (per-user); последнее успешное изменение выбора побеждает; разные пользователи независимы. (принцип III; фича 004 FR-022.)

## Валидация

- `SelectedProjectId` нормализуется (`null`/trim→`null`); членство проверяется по актуальному **своему** `GET /projects`; id — стабильный, не имя; чужой/неизвестный id отклоняется.
- Задача показывается только если активна, не удалена, `Id` непуст, проект совпадает с эффективным, проект известен (или Inbox-правило).
- Фильтрация применяется только к полному набору; при ошибке загрузки задач/проектов частичный список не показывается; выбор не теряется.
- Callback-данные строго парсятся; ≤64 байт; без токенов/секретов/содержимого задач; поддельные/чужие отклоняются; per-user; неизвестные → `Result.Failure` + RU + без изменений.
- Пустой отфильтрованный набор → RU-сообщение + `/add`/`/project`; не показываются задачи других проектов; выбор не сбрасывается.
- Все сообщения/логи — без секретов/ПДн; `TelegramUserId`, тип операции, результат, длительность, количество допустимы в логах.

## Отсутствие новых данных

Нет новых постоянных полей/таблиц/миграций; не сохраняются названия/содержимое задач, список задач/проектов, фильтр как постоянная копия; не сохраняется новое состояние FSM; эфемерный `TaskListView` расширяется служебными полями фильтра и остаётся не-источником истины; выбор проекта per-user уже хранится фичей 004.
