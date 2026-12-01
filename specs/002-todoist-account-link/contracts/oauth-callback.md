# Contract: OAuth callback endpoint (`GET /todoist/oauth/callback`)

Внешний HTTP-контракт, который Todoist вызывает после согласия пользователя. Реализуется в `TodoistBot.Bot` (`TodoistOAuthEndpoints`), прикладная логика — `CompleteAuthorizationService`. Соответствует FR-004–FR-011, R-002, R-005.

## Маршрут

```text
GET /todoist/oauth/callback
```

Публичный, без аутентификации (так работает OAuth redirect). Защита — одноразовый непредсказуемый `state`, привязанный к `TelegramUserId`, с ограниченным сроком.

## Параметры запроса

| Параметр | Обязательность | Описание |
|----------|----------------|----------|
| `code` | да при успехе | Authorization code Todoist |
| `state` | да | Одноразовый state, выданный при `/link` |
| `error` | при отказе | `access_denied`, `invalid_application_status`, `invalid_scope`, `unsupported_response_type` |
| `redirect_uri` | нет | Не используется приложением; должен совпадать с зарегистрированным |

Примеры:

```text
GET /todoist/oauth/callback?code=abcdef&state=Zm9vYmFy...
GET /todoist/oauth/callback?error=access_denied&state=Zm9vYmFy...
```

## Обработка

1. Вычислить SHA-256 от `state`.
2. Найти `TodoistAuthorizationRequest` по `StateHash`; проверить `ExpiresAtUtc > now`.
3. Атомарно удалить запрос: `DELETE WHERE StateHash = @hash AND ExpiresAtUtc > @now`.
   - `count == 0` → state неизвестен, просрочен или уже использован → страница «ссылка устарела/недействительна». Данные не меняются.
4. Взять `ITelegramUserLock` для `TelegramUserId` найденного запроса.
5. Если `error`:
   - `access_denied` → `User.State=None`, уведомить пользователя в Telegram, страница отказа.
   - иная ошибка → `State=None`, уведомить, страница «не удалось завершить привязку».
6. Если `code`:
   - обменять код (см. [todoist-integration.md](./todoist-integration.md));
   - при ошибке → `State=None`, уведомить, страница ошибки;
   - получить профиль `GET /api/v1/user`;
   - зашифровать access/refresh, сохранить/заменить `TodoistBinding` (`Status=Active`), `State=None` одной транзакцией;
   - отправить сообщение в Telegram после commit;
   - страница успеха.
7. При сбое БД после обмена — привязка не сохраняется, пользователь уведомляется, страница ошибки; токены не логируются.

## Ответы

| Условие | HTTP | Тело | Уведомление в Telegram |
|---------|:---:|------|------------------------|
| Успех | 200 | HTML «Готово» | «Аккаунт Todoist привязан: {name}…» |
| `access_denied` | 200 | HTML «Доступ не предоставлен» | «Доступ не предоставлен. Привязка не выполнена…» |
| Неизвестный/просроченный/повторный state | 400 | HTML «Ссылка устарела или недействительна» | Нет (пользователь не установлен) |
| Ошибка обмена кода | 502 | HTML «Не удалось завершить привязку» | «Не удалось завершить привязку. Попробуйте /link.» |
| Todoist недоступен/таймаут | 503 | HTML «Todoist временно недоступен» | «Todoist временно недоступен. Попробуйте позже: /link.» |
| Ошибка сохранения | 500 | HTML «Не удалось сохранить привязку» | «Не удалось сохранить привязку. Попробуйте /link.» |
| Ошибка revoke при отвязке | — | — | Отдельный сценарий `/unlink`, см. bot-commands |

Все HTML-страницы:

- `Content-Type: text/html; charset=utf-8`;
- `Cache-Control: no-store`;
- `X-Content-Type-Options: nosniff`;
- без токенов, кода, state, технических сообщений и внешних ресурсов;
- содержат указание вернуться в Telegram и, при необходимости, отправить `/link` или `/cancel`.

## Примеры страниц

Успех:

```html
<!doctype html>
<html lang="ru">
<head><meta charset="utf-8"><title>Todoist привязан</title></head>
<body>
  <h1>Готово</h1>
  <p>Аккаунт Todoist привязан. Вернитесь в Telegram — бот уже отправил подтверждение.</p>
</body>
</html>
```

Ошибка state:

```html
<h1>Ссылка недействительна</h1>
<p>Ссылка устарела или уже использована. Вернитесь в Telegram и отправьте /link, чтобы получить новую.</p>
```

## Инварианты безопасности

- Сырой `state` не логируется и не сохраняется; в БД только SHA-256.
- `code` не логируется.
- Один state → максимум одна успешная привязка, даже при параллельных запросах (атомарный DELETE).
- Callback не может изменить привязку другого пользователя: `TelegramUserId` берётся только из pending-запроса.
- При `error=access_denied` токены не запрашиваются и не сохраняются.
- Повторная загрузка страницы успеха после использования state не создаёт вторую привязку — state уже потреблён.
- Endpoint не требует cookie/сессии; CSRF-защита обеспечивается state.
- Ответ не раскрывает, существует ли пользователь или привязка, сверх текста о состоянии ссылки.

## Конфигурация redirect URI

- Значение `Todoist:RedirectUri` должно **точно** совпадать с зарегистрированным в App Management Console.
- Production: `https://<домен>/todoist/oauth/callback` (HTTPS обязателен).
- Разработка: `http://localhost:5264/todoist/oauth/callback` (порт из `launchSettings.json`); если Todoist отклонит HTTP — использовать HTTPS-туннель (ngrok/Cloudflare Tunnel) и указать его URL.
- Приложение не должно строить redirect URI из входящего запроса (риск host-header injection).