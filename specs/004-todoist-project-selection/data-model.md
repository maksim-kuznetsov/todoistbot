# Data Model: Выбор проекта Todoist

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md)

Модель технологически-нейтральна. Ссылки: контракты [contracts/project-selection.md](contracts/project-selection.md), [contracts/todoist-projects-api.md](contracts/todoist-projects-api.md); решения — research.md R1–R12. База существующая (MVP 1–3); фича 004 добавляет **одно nullable-поле** в `User`, не создаёт новых таблиц. Конституция: принцип II (изоляция `TelegramUserId`), V (секреты не секреты/не трогаем), IV (FSM), VI (`Result`).

## 1. Сущности

### 1.1 `User` (профиль пользователя) — ИЗМЕНЯЕТСЯ

Профиль бота, одна запись на пользователя Telegram (`TelegramUserId` уникален). Существующие поля (`Id`, `TelegramUserId`, `Username`, `FirstName`, `CreatedAtUtc`, `State`) не меняются.

**Новое поле:**

| Поле | Тип | Обяз. | Описание | Изменяемость |
|------|-----|-------|----------|--------------|
| `SelectedProjectId` | `string?` | нет (`null` по умолчанию) | Стабильный идентификатор выбранного проекта Todoist. `null` ⇒ выбор не сделан ⇒ новые задачи во «Входящих». **Не название, не секрет.** Per-user. | меняется сценарием `/project`, сбросом, выбором «Входящие», очисткой при отвязке; читается `/add`. |

**Валидация `SelectedProjectId`:**
- `null` или пусто после нормализации ⇒ не выбрано («Входящие»). Пустая строка нормализуется в `null`.
- Непустое значение сохраняется только если id есть в **актуальном** списке проектов пользователя Todoist на момент выбора (research R6); чужой/несуществующий id не сохраняется.
- `id` проекта «Входящие» (`IsInbox=true`) сохраняется как явный выбор «Входящие»; **эквивалентно `null`** для создания задач (FR-015). Нормализация: можно хранить `null` при выборе Inbox; либо id Inbox — семантика создания та же. (В реализации выбор Inbox = сброс к `null`.)
- Длина/формат — как у `TodoistProject.Id` (строка Todoist); своих ограничений не вводим.
- **Не валидируется как секрет; не утекает.** Но перед использованием перепроверяется актуальность (см. §4).

**Изоляция:** чтение/запись только `WHERE TelegramUserId = @id`; принцип II.

### 1.2 `TodoistProject` (read-model, существующий) — без изменений

| Поле | Тип | Описание |
|------|-----|----------|
| `Id` | `string` | Стабильный идентификатор проекта Todoist (не секрет). |
| `Name` | `string` | Текущее название; отображается; переименование не сбрасывает выбор (FR-007); обрезка для показа. |
| `IsInbox` | `bool` | `inbox_project`; системный проект «Входящие»; `Name` fallback «Входящие». |

- Источник — `GET /api/v1/projects`; **не сохраняется в БД**; не кэшируется бессрочно; актуален на момент запроса.
- Принадлежит аккаунту Todoist конкретного `TelegramUserId`; чужие недоступны.
- Пустые `Id`/`Name` отбрасываются; дедуп по `Id`. См. contracts/todoist-projects-api.md.

### 1.3 `ProjectSelection` (эффективное состояние выбора) — ПРОЕКЦИЯ (не хранится отдельно)

Производное от `User.SelectedProjectId` + актуального `TodoistProject`:

| Поле | Тип | Описание |
|------|-----|----------|
| `SelectedProjectId` | `string?` | `null` ⇒ не выбрано. |
| `ProjectId` | `string` | Целевой проект для `POST /tasks`: `SelectedProjectId ?? <Inbox id>`. |
| `ProjectName` | `string` | Для подтверждения/экрана выбора; актуальное; fallback «Входящие». |
| `IsInbox` | `bool` | Целевой проект — «Входящие». |
| `IsValid` | `bool` | `SelectedProjectId == null` ИЛИ найден в актуальном списке и доступен; иначе `ProjectUnavailable`. |

Вычисляется `ProjectSelectionService`; не персистится. 

### 1.4 `TodoistBinding` (существующий, MVP 2) — без изменений

`Id`, `UserId`, `TodoistUserId`, `DisplayName`, `AccessTokenProtected`, `RefreshTokenProtected`, `AccessTokenExpiresAtUtc`, `GrantedScopes`, `LinkedAtUtc`, `LastValidatedAtUtc`, `Status`, `UnlinkRequestTokenHash`, `UnlinkRequestExpiresAtUtc`, `Version`. Секреты зашифрованы Data Protection; фича 004 их **не читает/не пишет**; `Status.Invalid` → `RelinkRequired`; `/add`/`/project` без активной привязки не обращаются к Todoist. При успешном `/unlink` очищаем `User.SelectedProjectId` (research R9). `TodoistUserId` меняется при повторной привязке к другому аккаунту → `SelectedProjectId` перепроверяется; недействительный не используется.

### 1.5 `TodoistTask` / задача Todoist — без изменений структуры

`Id`, `Content`, `ProjectId`, `Priority`, `Due`, `Checked`, `IsDeleted`. Источник — Todoist; не сохраняется отдельно. **Изменение фичи:** новая задача создаётся в `ProjectId = SelectedProjectId ?? Inbox` (`POST /tasks` + `project_id`); содержимое/остальные атрибуты — как MVP 3; ранее созданные не меняются; выбор не фильтрует `/tasks`. Ссылка `https://app.todoist.com/app/task/{id}`. См. contracts.

### 1.6 `DialogState` (FSM, существующий) — без изменений

`None`, `AwaitingTodoistAuthorization`, `AwaitingTaskText`, `AwaitingUnlinkConfirmation`. Фича 004 не добавляет шагов; `SelectedProjectId` не часть FSM; не in-memory. `/cancel` не трогает выбор. Некорректные callback → `Result`.

### 1.7 `TelegramUserProfile` / `CommandContext` / `TelegramCallback` (существующие) — без изменений

`TelegramUserProfile(TelegramUserId, ...)`; `CommandContext(TelegramUserId, Text, User)`. `User` в `CommandContext` уже содержит `SelectedProjectId` (после `GetOrCreateOrUpdateAsync`). `TelegramCallback(Id, Data, MessageId)`. `TelegramButton(Text, CallbackData)`. Callback `td:project:*`, ≤64 байт, без секретов.

## 2. Связи

```text
User 1..1 TodoistBinding (TodoistBinding.UserId -> User.Id)        [существует]
User 1..0..1 SelectedProjectId -> TodoistProject.Id               [по значению, НЕ FK; проект не хранится в БД]
User.SelectedProjectId (string?)                                   [per-user; null = Входящие]
TodoistProject.IsInbox                                             [system inbox]
TodoistTask.ProjectId -> TodoistProject.Id                        [Todoist; новая задача -> выбранный/Inbox]
```

- `SelectedProjectId` **не внешний ключ** (проекты не в БД; проект может исчезнуть в Todoist). Актуальность проверяется вызовом `GetProjectsAsync`.
- Проект Todoist принадлежит аккаунту Todoist пользователя (`TodoistBinding.TodoistUserId`); изоляция per `TelegramUserId`.
- Один пользователь — один текущий выбор.

## 3. Правила валидации (из требований)

| Требование | Правило |
|-----------|---------|
| FR-001/FR-002 | `/project` только с активной привязкой; список = свои проекты + «Входящие»; не чужие. |
| FR-003 | постранично; текущий выбор не теряется; `td:project:page:N`. |
| FR-004/FR-016 | текущий выбор; по умолчанию «Входящие»; после сброса «Входящие». |
| FR-005/FR-008 | персистентно per-user; между сессиями/перезапуском; не видно другим. |
| FR-006 | подтверждение с названием. |
| FR-007 | по стабильному id, не по названию; переименование не сбрасывает; актуальное имя. |
| FR-009/FR-010 | новая задача в выбранном; без выбора/Inbox → «Входящие». |
| FR-011 | подтверждение создания сообщает проект. |
| FR-012 | правила создания MVP3 сохранены; меняется только целевой проект. |
| FR-013/FR-014 | влияет только на создание; не фильтрует `/tasks`; не трогает существующие. |
| FR-015 | сброс; Inbox = отсутствие выбора. |
| FR-017 | нет привязки → не в Todoist; `/link`. |
| FR-018 | выбранный недоступен/удалён/архивирован/нет доступа → задача НЕ создаётся; не чужой проект; НЕ молча во «Входящие»; предложение пере-выбрать/сбросить. |
| FR-019 | Todoist недоступен/таймаут/429/ошибка доступа → понятно RU; не чужой проект; без секретов. |
| FR-020 | ошибка загрузки списка → сообщение + повторить; выбор не теряется/не сбрасывается. |
| FR-021 | всё per `TelegramUserId`; нет общего Todoist; не чужие проекты. |
| FR-022 | параллельное одного пользователя сериализовано; согласованность; last-wins. |
| FR-023 | нет секретов; только id+название. |
| FR-024 | MVP1–3 работают; `/add` без выбора как раньше; unlink/status/... не меняются (+очистка выбора при unlink). |
| FR-025/FR-026 | `/help`,`/start` + RU; без секретов/техдеталей. |
| Конституция II/V/VI | изоляция; секреты не трогаем; `Result`. |

## 4. Переходы состояния выбора (`SelectedProjectId`)

```text
NOT_SELECTED (null)
   --/project + выбрать проект X (X в актуальном своём списке, не Inbox)-->  SELECTED (X.id)
   --/project + выбрать «Входящие» / сброс------------------------------->  NOT_SELECTED (null)
   --/project + выбрать X повторно--------------------------------------->  SELECTED (X.id)   (idempotent)
   --/unlink успешно----------------------------------------------------->  NOT_SELECTED (null)
   --повторная привязка к другому аккаунту Todoist----------------------->  перепроверить; недействительный X не используется
   --Todoist недоступен-------------------------------------------------->  (состояние НЕ меняется; операции ждут; не silent Inbox)

SELECTED (X.id)
   --/project + выбрать Y------------------------------------------------->  SELECTED (Y.id)
   --/project + «Входящие»/сброс----------------------------------------->  NOT_SELECTED (null)
   --X удалён/архивирован/доступ отозван в Todoist------------------------>  состояние хранения НЕ меняется автоматически; /add → ProjectUnavailable, не создание; предложение пере-выбрать/сбросить
   --X переименован в Todoist------------------------------------------->  SELECTED (X.id); отображается новое имя
   --привязка Invalid / 401/403----------------------------------------->  операции → RelinkRequired /link; выбор не используется
```

- Некорректные/устаревшие callback-данные → `Result.Failure`, без изменения состояния.
- Сохранение выбора — атомарная запись `User`; ошибка записи → `ProjectSaveFailed`, состояние не повреждается; сообщение RU.
- Параллельные действия одного пользователя сериализованы per-user lock; last successful wins.

## 5. Инварианты (MUST)

1. `SelectedProjectId` принадлежит `User` с тем же `TelegramUserId`; нельзя записать/прочитать чужой.
2. `SelectedProjectId == null` ⇒ создание задачи во «Входящих»; явный Inbox эквивалентен.
3. Непустой `SelectedProjectId` перед `POST /tasks` проверяется по актуальному `GetProjectsAsync`; недоступный ⇒ не создание, no silent Inbox, no чужой проект.
4. Проекты Todoist не сохраняются в БД; `TodoistProject` read-model.
5. Секреты (`AccessTokenProtected`, `RefreshTokenProtected`, OAuth, `project_id`+секреты) не утекают; `SelectedProjectId`/название — не секреты; но `SelectedProjectId` per-user изолирован.
6. FSM не меняется; `SelectedProjectId` персистентен независимо от `DialogState`.
7. `/add` читает актуальный `SelectedProjectId` под per-user lock; `/add` не создаёт в чужом проекте; no POST retry; `CreationUncertain` не маскирует неуспех.
8. Ранее созданные задачи/проекты не изменяются; выбор влияет только на новые задачи.
9. `Nullable`/`TreatWarningsAsErrors`; `Result`; без `!`/`#pragma` без обоснования.

## 6. Связь с MVP 1–3

- `User`, `IUserRepository`, `TodoistBinding`, `TodoistTaskAccess`, `ITodoistApiClient`, `Result`, FSM — переиспользуются; миграция MVP1–3 не откатывается.
- MVP3 `/add` «создать в Inbox» + `FR-004 «без проекта»` + contract `todoist-tasks-api.md «не передаём project_id»` **уточняются фичей 004**: Inbox остаётся по умолчанию; при выбранном проекте передаём `project_id`; обратная совместимость `/add` без выбора.
- MVP3 out-of-scope «Выбор проекта» реализуется фичей 004.
- `/tasks`, `/link`, `/status`, `/unlink`, `/cancel`, `/help`, `/start` сохраняются; `/project` добавляется.
