# Contract: интеграция с Todoist API v1 для задач

**Feature**: [spec.md](../spec.md) | **Plan**: [plan.md](../plan.md) | **Research**: [research.md](../research.md)

Контракт описывает, как прикладной слой использует Todoist API v1. Все запросы выполняются от имени access token конкретного пользователя, полученного через `TodoistTokenManager`; глобального или разделяемого токена нет.

## 1. Общие правила

- База: `Todoist:ApiBaseUrl` (по умолчанию `https://api.todoist.com`), путь — `/api/v1/...`.
- Авторизация: `Authorization: Bearer <access_token>`.
- Формат: JSON, `Content-Type: application/json` для POST.
- Все вызовы асинхронные, с `CancellationToken` и общим таймаутом операции 15 секунд.
- Тело ошибки Todoist не логируется и не показывается пользователю: оно может содержать фрагменты данных.
- Токен не попадает в URL, query string, callback-данные и логи.

## 2. Получение активных задач

### Запрос

```http
GET /api/v1/tasks?limit=200
Authorization: Bearer <token>
```

Следующие страницы:

```http
GET /api/v1/tasks?limit=200&cursor=<next_cursor>
Authorization: Bearer <token>
```

### Ответ 200

```json
{
  "results": [
    {
      "id": "6XGgmFVcrG5RRjVr",
      "content": "Купить молоко",
      "project_id": "6XGgm6PHrGgMpCFX",
      "priority": 4,
      "checked": false,
      "is_deleted": false,
      "due": {
        "date": "2026-12-12",
        "timezone": null,
        "is_recurring": false,
        "string": "12 дек",
        "lang": "ru"
      }
    }
  ],
  "next_cursor": "eyJwYWdlIjoyLCJsaW1pdCI6MjAwfQ.aGFzaA"
}
```

### Правила

- Возвращаются только активные задачи; дополнительно отбрасывать `checked = true` и `is_deleted = true`.
- `limit` ≤ 200; используется 200 для минимизации числа запросов.
- Идти по курсору до `next_cursor = null`.
- Если `next_cursor` повторяется (защита от зацикливания), операция прекращается с ошибкой `tasks.list_unavailable`; частичный список не показывается.
- Курсор нельзя декодировать, изменять или сохранять долговременно.
- При параллельных изменениях возможны дубли; схлопывать по `id`, сохраняя первое вхождение.
- Пустой `results` — валидный пустой список.
- Если задач больше, чем помещается в общий таймаут, операция завершается ошибкой `tasks.list_unavailable`; частичный список не показывается.

## 3. Получение проектов

### Запрос

```http
GET /api/v1/projects?limit=200
Authorization: Bearer <token>
```

Следующие страницы — по `next_cursor`.

### Ответ 200

```json
{
  "results": [
    {
      "id": "6XGgm6PHrGgMpCFX",
      "name": "Работа",
      "inbox_project": false
    },
    {
      "id": "6XGgmInbox000000",
      "name": "Inbox",
      "inbox_project": true
    }
  ],
  "next_cursor": null
}
```

### Правила

- Строится карта `id → { name, inbox_project }` на время запроса `/tasks`.
- `inbox_project = true` отображается как «Входящие».
- Проект не найден → «Входящие» (fallback спецификации).
- Проекты не сохраняются в БД; кэш проектов между запросами не вводится.
- Ошибка загрузки проектов означает ошибку всего `/tasks`: список без проектов не показывается.

## 4. Создание задачи

### Запрос

```http
POST /api/v1/tasks
Authorization: Bearer <token>
Content-Type: application/json

{
  "content": "Купить молоко"
}
```

`project_id` не передаётся — задача создаётся в Inbox. `description`, `labels`, `due_*`, `priority` не передаются.

### Ответ 200

```json
{
  "id": "6XGgmFVcrG5RRjVr",
  "content": "Купить молоко",
  "project_id": "6XGgm6PHrGgMpCFX",
  "priority": 1,
  "checked": false,
  "due": null
}
```

### Правила

- Ссылка: `https://app.todoist.com/app/task/{id}` (официальный формат API v1).
- Если `id` пуст/отсутствует — задача могла быть создана, но ссылку сформировать нельзя; сообщение подтверждает создание названием и сообщает об отсутствии ссылки. Повторный POST не выполняется.
- Автоматический retry POST запрещён: таймаут/5xx может означать, что задача уже создана.
- Пользовательский текст считается названием; серверный `content` используется для подтверждения, если он непустой.

## 5. Завершение задачи

### Запрос

```http
POST /api/v1/tasks/{task_id}/close
Authorization: Bearer <token>
```

### Ответы

| Статус | Значение | Обработка |
|--------|----------|-----------|
| 204 | Задача закрыта | Успех, отметить элемент выполненным |
| 404 | Задача не найдена | «Уже выполнена или удалена», отметить выполненной, не считать сбоем |
| 400 | Некорректный ID | `tasks.completion_failed`, не менять отметку |
| 401 | Токен недействителен | Refresh один раз; при повторе — invalidate + `/link` |
| 403 | Нет прав | `tasks.insufficient_scope`, без refresh |
| 429 | Rate-limit | `todoist.rate_limited`, без повтора POST |
| 5xx | Ошибка сервера | `tasks.completion_uncertain`, без повтора POST |

## 6. Обработка 401 и продление доступа

```text
получить binding по TelegramUserId
  ├─ нет → todoist.not_linked
  ├─ Invalid → todoist.relink_required
  └─ Active → TodoistTokenManager.GetValidAccessTokenAsync
        ├─ ошибка → вернуть ошибку (при RelinkRequired привязка уже помечена Invalid)
        └─ токен → операция
              ├─ успех → результат
              └─ 401 → ForceRefreshAsync (один раз)
                    ├─ ошибка → invalidate + todoist.relink_required
                    └─ новый токен → повторить операцию
                          ├─ успех → результат
                          └─ 401 → invalidate + todoist.relink_required
```

- `403` не приводит к refresh: проблема в scope, а не в сроке токена.
- `InvalidateAsync` идемпотентен: повторная пометка не меняет результат.
- Все шаги выполняются под per-user lock, поэтому конкурентные refresh одного пользователя исключены.

## 7. Ошибки и маппинг

Формат ошибки Todoist API v1:

```json
{
  "error": "Task not found",
  "error_code": 478,
  "error_extra": { "event_id": "<hash>", "retry_after": 3 },
  "error_tag": "NOT_FOUND",
  "http_code": 404
}
```

| HTTP/исход | Код приложения | Русское сообщение (смысл) |
|------------|----------------|---------------------------|
| 401 | `todoist.unauthorized` → после refresh `todoist.relink_required` | «Доступ больше не действует. Привяжите аккаунт заново через /link.» |
| 403 | `todoist.insufficient_scope` | «Боту не хватает прав… /link и разрешите доступ к задачам.» |
| 404 (close) | `tasks.not_found` | «Задача уже выполнена или удалена. Откройте /tasks…» |
| 400 (create) | `tasks.rejected` | «Todoist не принял задачу. Проверьте текст…» |
| 429 | `todoist.rate_limited` | «Todoist временно ограничил частоту запросов. Попробуйте через несколько минут.» |
| 5xx/таймаут (GET) | `tasks.list_unavailable` | «Не удалось загрузить задачи. Попробуйте /tasks позже.» |
| 5xx/таймаут (create) | `tasks.creation_uncertain` | «Не удалось подтвердить создание. Проверьте /tasks…» |
| 5xx/таймаут (close) | `tasks.completion_uncertain` | «Не удалось подтвердить выполнение. Проверьте /tasks…» |
| сеть/таймаут (refresh) | `todoist.rate_limited` / `todoist.relink_required` / `todoist.unavailable` | Соответственно, по MVP 2 |

## 8. Устойчивость и таймауты

| Параметр | Значение |
|----------|----------|
| Retry GET | до 3 попыток, уважение `Retry-After` |
| Retry POST | отключён (`DisableForUnsafeHttpMethods`) |
| Attempt timeout | 5 секунд |
| Total request timeout | 10 секунд |
| Общий таймаут операции | 15 секунд |
| Circuit breaker | включён |

- При `429` стандартный handler учитывает `Retry-After`; после исчерпания попыток пользователь получает сообщение о временном ограничении.
- При отмене по таймауту операции пользователь получает сообщение, а не зависание.
- Отмена пользовательского `CancellationToken` (остановка приложения) не маскируется под ошибку Todoist.

## 9. Приоритеты и сроки

- API `priority`: 1 — обычный, 4 — срочный.
- UI `P1` = API 4; `P4` = API 1.
- Сроки: полнодневный, плавающий, фиксированный — см. [data-model.md](../data-model.md#22-todoistdue).
- Повторяющиеся задачи отображаются как обычные активные; завершение следует семантике Todoist (следующее вхождение). MVP 3 их не создаёт.

## 10. Запреты контракта

- Не вызывать `POST /api/v1/tasks/quick` (естественно-языковые даты вне области).
- Не вызывать проектные/секционные/меточные/комментарные операции.
- Не передавать `project_id`, `labels`, `due_*`, `priority`, `description` при создании.
- Не сохранять задачи, проекты и сроки в БД.
- Не логировать токены, заголовки, названия, содержимое, проекты и сроки.
