# Contract: Интеграция с Todoist API v1 для выбора проекта — фича 004

**Feature**: [spec.md](../spec.md) | **Plan**: [plan.md](../plan.md) | **Data model**: [data-model.md](../data-model.md) | **User-facing**: [project-selection.md](project-selection.md)

Контракт показывает, как приложение использует Todoist API v1 для списка проектов и создания задачи в выбранном проекте. Он выполняется только по access token конкретного пользователя, полученному `TodoistTokenManager`; глобального/разделяемого доступа нет (принцип II). Стиль — как MVP3 `todoist-tasks-api.md`. 

**Уточнение MVP3**: в `todoist-tasks-api.md` (MVP3) сказано «`project_id` не передаётся», «создаётся в Inbox», «не передаём `project_id`». Фича 004 **сохраняет Inbox по умолчанию**, но при выбранном проекте **передаёт `project_id`**. Остальные поля по-прежнему не передаются. Конституция не нарушается (выбор per-user; `project_id` не секрет; перепроверка принадлежности).

## 1. Общие правила (как MVP3)

- База: `Todoist:ApiBaseUrl` (по умолчанию `https://api.todoist.com`); пути `/api/v1/...`.
- Авторизация: `Authorization: Bearer <access_token>`.
- Формат JSON; `Content-Type: application/json` для POST.
- Все вызовы асинхронны; `CancellationToken`; общий таймаут операции 15 с; attempt 5 с; total request 10 с.
- Тело ошибки Todoist не пробрасывается пользователю; не содержит секретов в сообщениях.
- Токены/`project_id`+секреты не логируются; `project_id` не попадает в URL/query callback с секретами. `project_id` не персональные данные, но per-user.
- 401 → один `ForceRefreshAsync` → повтор операции → при повторном 401 `InvalidateAsync` + `todoist.relink_required` + `/link`. 403 → insufficient scope (не refresh). 429 → `todoist.rate_limited`, уважать `Retry-After`, **retry POST не делается**. 5xx/таймаут/сеть → понятно, без дубликатов. (как MVP3 §6/§8.)

## 2. Получение проектов — `GET /api/v1/projects`

### Запрос

```http
GET /api/v1/projects?limit=200
Authorization: Bearer <token>
```

Последующие страницы:

```http
GET /api/v1/projects?limit=200&cursor=<next_cursor>
Authorization: Bearer <token>
```

### Ответ 200

```json
{
  "results": [
    { "id": "6XGgmInbox000000", "name": "Inbox", "inbox_project": true },
    { "id": "6XGgm6PHrGgMpCFX", "name": "Работа", "inbox_project": false }
  ],
  "next_cursor": null
}
```

### Правила

- Строить `TodoistProject(id, name, isInbox)`. `inbox_project=true` → «Входящие»; fallback «Входящие». `id`/`name` пустые отбрасываются; дедуп по `id`. (существующий `TodoistApiClient.GetProjectsAsync`.)
- `limit=200`; постранично по `next_cursor` до `null`; защита от зацикливания (`seenCursors`); если страниц больше — ошибка `projects.list_unavailable`, не частичный список.
- Retry GET (до 3, `Retry-After`); 401→refresh; 403→insufficient_scope; 429→rate_limited; иначе `projects.list_unavailable`.
- **Только свои проекты** текущего `TelegramUserId`-аккаунта; не сохранять в БД; не кэшировать бессрочно; актуален на момент запроса.
- Ошибка загрузки → `projects.list_unavailable`, понятно RU, выбор не теряется (FR-020). Для `/add`-проверки ошибка → не создавать задачу.

## 3. Валидация выбранного проекта перед созданием задачи

При `User.SelectedProjectId != null`:

1. `GET /projects` (§2) для текущего пользователя.
2. Найти `TodoistProject.Id == SelectedProjectId`.
3. **Если найден** и доступен → `project_id = SelectedProjectId`. (`IsInbox`-проект → эквивалент Inbox.)
4. **Если не найден** (удалён/архивирован/доступ отозван/сменился аккаунт/невалидный id) → `projects.project_unavailable`, **не `POST /tasks`**, **не создавать в чужом проекте**, **не молча во «Входящие»**, RU + `/project`, выбор не сбрасывается автоматически. (FR-018.)
5. **Если `GET /projects` сам не удался** (недоступно/таймаут/429/401/403) → соответствующая ошибка, **не `POST /tasks`**, выбор не теряется. 
6. `SelectedProjectId == null` → **не** проверять, `POST /tasks` без `project_id` (Inbox).

**Honesty**: точное поведение Todoist API v1 при невалидном `project_id` в этом окружении не верифицировано вживую. План не полагается на него: предварительная проверка §3 + обработка ошибок POST §4 + отсутствие silent-Inbox обеспечивают требование; интеграционные тесты (WireMock) моделируют отказы.

## 4. Создание задачи в проекте — `POST /api/v1/tasks`

### Запрос

```http
POST /api/v1/tasks
Authorization: Bearer <token>
Content-Type: application/json

{
  "content": "купить молоко",
  "project_id": "6XGgm6PHrGgMpCFX"
}
```

- `content`: валидированный текст (MVP3: непустой, ≤500 символов; `/`-текст не команда; переносы сохраняются в разумных пределах; не молча обрезаем).
- **`project_id`**: строковый id Todoist. **Отправляется только при выбранном проекте** (после §3). **Если не выбран / «Входящие» — поле НЕ отправляется** → Todoist создаёт в Inbox (как MVP3).
- `description`, `labels`, `due_*`, `priority`, `section_id`, `parent_id`, `order`, `assignee` и прочее **не передаётся** (MVP3 + фича 004 меняют только `project_id`).
- **Retry `POST` отключён**; таймаут/5xx/сеть → `tasks.creation_uncertain`, предложение `/tasks`, **no silent Inbox**, **no auto retry**, **no duplicates**. (MVP3.)

### Ответ 200

```json
{ "id": "6XGgmFVcrG5RRjVr", "content": "купить молоко", "project_id": "6XGgm6PHrGgMpCFX", "priority": 1, "checked": false, "due": null }
```

- Ссылка: `https://app.todoist.com/app/task/{id}` (как MVP3). Если `id` пуст/неизвестен — подтверждение создания без ссылки; не создаём повторно.
- Подтверждение пользователю сообщает **проект**: «Задача создана в проекте «X»» / «во «Входящих»»; название актуальное; секреты не выводятся. (project-selection.md §5.)
- `project_id` в ответе сверяется best-effort; не подтверждаем успех, если Todoist сообщил ошибку; `CreationUncertain` не маскирует неуспех.

### Ошибки

| HTTP/исход | Код приложения | Обработка | RU-сообщение (суть) |
|------------|----------------|-----------|---------------------|
| 401 → refresh → 401 | `todoist.relink_required` | invalidate + `/link`; не создавать | «Доступ к Todoist потерян. Привяжите заново через /link.» |
| 403 | `todoist.insufficient_scope` | не refresh; не создавать; `/link` + права | «Не хватает прав... /link...» |
| 400 | `tasks.rejected` | не создавать; no retry | «Todoist не принял задачу. Проверьте текст...» |
| 400/403/404 из-за `project_id` / проект недоступен | `projects.project_unavailable` | не создавать; no silent Inbox; `/project` | «Выбранный проект недоступен...» |
| 429 | `todoist.rate_limited` | no retry POST; `Retry-After` | «Временно ограничены запросы. Попробуйте позже.» |
| 5xx/таймаут/сеть/некорректный ответ | `tasks.creation_uncertain` | no retry; `/tasks`; no duplicates | «Не удалось подтвердить создание. Проверьте /tasks...» |
| нет привязки | `todoist.not_linked` | нет вызова Todoist; `/link` | «Аккаунт Todoist не привязан... /link» |

## 5. `ITodoistApiClient` (контракт приложения)

Расширяется без новых зависимостей; `TodoistProject` без изменений; `Result`:

- `GetProjectsAsync(string accessToken, CancellationToken) -> Task<Result<IReadOnlyList<TodoistProject>>>` — без изменений (§2).
- `CreateTaskAsync(string accessToken, string content, string? projectId, CancellationToken) -> Task<Result<TodoistTask>>` — **добавлен `projectId`**; `null`/пусто ⇒ не отправлять `project_id`; иначе `project_id`. Остальное (§4) без изменений. `AddCommandHandler` передаёт `User.SelectedProjectId` после §3. 
- `TodoistTaskAccess` / `TodoistTokenManager` — без изменений; `TelegramUserId`; per-user lock; no secrets. 

## 6. Совместимость и вне объёма

- MVP3-вызовы без `project_id` остаются валидны (Inbox). `/tasks`, `/close`, `/link`, `/unlink`, `/status` не меняются.
- Не вызываем `POST /api/v1/tasks/quick`; не создаём/не переименовываем/не архивируем/не удаляем проекты; не трогаем секции/подзадачи/метки/сроки/приоритеты; не переносим существующие задачи; не сохраняем проекты в БД.
- Не передаём `project_id` вместе с секретами; `project_id` per-user; `SelectedProjectId` (наша настройка) отдельно от Todoist `project_id`, семантически одно и то же id.
