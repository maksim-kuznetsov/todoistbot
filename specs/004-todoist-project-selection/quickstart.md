# Quickstart: Проверка «Выбор проекта Todoist» (фича 004)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Contracts**: [project-selection.md](contracts/project-selection.md), [todoist-projects-api.md](contracts/todoist-projects-api.md) | **Data model**: [data-model.md](data-model.md)

Запускаемые сценарии проверки end-to-end. Это гайд проверки, не полная реализация/тест-сюит; реализация — `tasks.md` и фаза реализации. Детали контрактов — по ссылкам. Секреты **не** коммитить (`.env`, User Secrets; конституция V).

## Требования

- .NET 10 SDK; репозиторий `todobot`; `dotnet restore`.
- Сборка без предупреждений (`TreatWarningsAsErrors`), `Nullable` включён.
- **Telegram-бот** настроен (token через env/User Secrets; не в репо); тестовый пользователь.
- **Todoist**: приложение OAuth2 (client id/secret, HTTPS redirect, `data:read_write`+ нужные scope; конституция V); пользователь привязывает аккаунт через `/link`. В аккаунте Todoist ≥1 проект + «Входящие».
- **БД**: PostgreSQL (или SQLite локально); EF Core миграции; `TodoistBot.Migrations.Postgres`.
- Для integration-тестов: Docker (Testcontainers) + WireMock.Net.
- `dotnet tool restore` / `dotnet ef` для миграций.

## 1. Сборка и тесты

```powershell
dotnet restore
dotnet build -c Release          # без warnings-as-errors нарушений
dotnet test -c Release           # unit + integration (Testcontainers + WireMock)
```

Ожидаемо: 0 предупреждений; все тесты зелёные, включая новые фичи 004 (см. §4).

## 2. Миграция (добавление `SelectedProjectId`)

```powershell
# создать миграцию (реализация; здесь для проверки)
dotnet ef migrations add AddUserSelectedProjectId `
  --project src/TodoistBot.Migrations.Postgres `
  --startup-project src/TodoistBot.Bot
# применить
dotnet ef database update `
  --project src/TodoistBot.Migrations.Postgres `
  --startup-project src/TodoistBot.Bot
```

Ожидаемо: nullable колонка `SelectedProjectId` в таблице пользователя; существующие строки `NULL`; приложение работает; откат миграции возможен. (Имена проектов — как в репозитории.)

## 3. Запуск бота

```powershell
dotnet run --project src/TodoistBot.Bot
```

Убедиться: миграции применены; секреты через env/User Secrets; бот отвечает.

## 4. Проверки (ручные в Telegram + автотесты)

Сначала `/start`, `/link` (привязать Todoist, `data:read_write`). Создать в Todoist ≥2 проекта.

### A. Выбор проекта и сохранение в профиле (US1, FR-001..FR-008)

1. `/project` → список своих проектов + «Входящие»; текущий показан; по умолчанию «Входящие».
2. Выбрать проект **X** → подтверждение «Выбран проект «X»...». 
3. `/project` снова → текущим **X**; выход/повторный `/project`; перезапуск бота; новая сессия → **X** сохранён.
4. Другой пользователь → свой выбор; чужой **X** в списке не виден; чужой `project_id` в callback не сохраняется.
5. `/help`, `/start` → упоминание `/project`.

Ожидаемо: SC-001; per-user; нет утечек; `SelectedProjectId` сохранён персистентно; `null`=«Входящие».

### B. Добавление задач в выбранный проект (US2, FR-009..FR-014)

1. При выбранном **X**: `/add купить молоко` → задача в **X** (не во «Входящих»); подтверждение «Задача создана в проекте «X»...» + ссылка.
2. Открыть **X** в Todoist → задача есть.
3. Без выбора (сброс) `/add ...` → во «Входящих»; подтверждение «во «Входящих»»; как MVP3.
4. Правила MVP3 для текста/ошибок/no-duplicate; выбор не влияет на `/tasks`/завершение; уже созданные не меняются.

Ожидаемо: SC-002/SC-004; только `project_id` добавляется к `POST /tasks`; Inbox по умолчанию.

### C. Сброс выбора и возврат во «Входящие» (US3, FR-015/FR-016)

1. При **X**: сброс / выбор «Входящие» → подтверждение; текущим «Входящие»; `SelectedProjectId=null`.
2. `/add ...` после сброса → во «Входящих». Задачи в **X** не перемещаются.

Ожидаемо: SC-005.

### D. Актуальный список, пагинация, ошибки (US4, FR-002/FR-003/FR-017..FR-020)

1. Добавить/переименовать/удалить проект в Todoist → `/project` показывает актуальное; выбор по id; переименование не сбрасывает; новое имя.
2. Много проектов → постранично `td:project:page:N`, `‹/›`, текущий выбор не теряется; `td:project:noop`.
3. Выбранный **X** удалить/архивировать в Todoist → `/add` → `ProjectUnavailable`, задача **не** создана, **не** во «Входящих», **не** в чужом; RU + `/project`; выбор не теряется.
4. Todoist временно недоступен (WireMock 5xx/таймаут/429) → понятно; выбор не теряется; no duplicates; retry GET; no retry POST.
5. Убрать привязку Todoist (`/unlink` подтвердить) → `/project`,`/add` → `/link`, нет вызова Todoist; `SelectedProjectId` очищен; прочее unlink без изменений.
6. Сделать привязку недействительной (401/403) → `RelinkRequired`+`/link`; insufficient scope; не создаём.
7. Ошибка загрузки списка проектов → сообщение + повторить; выбор не сбрасывается (FR-020).

Ожидаемо: SC-003/SC-006/SC-007; `ProjectUnavailable`/`ProjectListUnavailable`/...; no silent Inbox; no secrets.

### E. Параллельность (US4, FR-022; SC-008)

Одновременно `/project`-смена выбора и `/add`, повторные клики → сериализовано per-user; согласованное итоговое состояние; last-wins; no duplicate; разные пользователи не мешают.

## 5. Автоматические проверки (принцип VII)

Unit (xUnit+NSubstitute+FluentAssertions):
- `/project` парсинг/регистрация; callback-данные `td:project:*`; пагинация; поиск текущего; `ProjectUnavailable`.
- `CreateTaskAsync`: `projectId=null`→без `project_id`; непустой→`project_id`; ошибки 400/403/404/429/5xx/таймаут→`Result`, no retry, no silent Inbox.
- `ProjectSelectionService`: сохранить/прочитать/сбросить `SelectedProjectId`; per `TelegramUserId`; перепроверка принадлежности; чужой id отклонён; rename; `IsInbox`; `ProjectSaveFailed`.
- `/add`: целевой проект; подтверждение с проектом; Inbox fallback; `ProjectUnavailable`; no duplicate; FSM не меняется.
- `/help`,`/start`,`/unlink`-очистка; `CallbackDispatcher` fallback + `td:project:*`.
- изоляция `TelegramUserId`; no-secrets; RU.

Integration (Testcontainers PostgreSQL + WireMock.Net):
- миграция `SelectedProjectId`; сохранение/чтение per-user; `null`.
- WireMock Todoist `GET /projects`, `POST /tasks` + `project_id`, без `project_id`→Inbox; 401→refresh; 403; 429; 5xx; невалидный `project_id`; no POST retry; `projects.list_unavailable`.
- per-user serialization; no cross-tenant.

```powershell
dotnet test tests/TodoistBot.UnitTests
dotnet test tests/TodoistBot.IntegrationTests
```

## 6. Ожидаемый результат

- `dotnet build` без warnings; `dotnet test` зелёный.
- `/project`, `/add`, `/help`, `/start`, `/tasks`, `/link`, `/unlink`, `/status`, `/cancel` работают.
- `SelectedProjectId` per-user persisted; `null`=«Входящие»; `project_id` в `POST /tasks` при выбранном проекте; Inbox по умолчанию.
- FR-018: недоступный выбранный проект → нет создания, no silent Inbox, no чужой проект.
- RU; без секретов; `Result`; no POST retry; per-user lock; Constitution I–VII PASS.

## См. также

- contracts/project-selection.md, contracts/todoist-projects-api.md, data-model.md, research.md, plan.md, spec.md, checklists/requirements.md.
- MVP3 `specs/003-todoist-task-management/contracts/*`, `data-model.md`, `quickstart.md` (для `/add`,`/tasks`,`Result`,FSM,rate-limit).
