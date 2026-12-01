# Contract: Интеграция с Todoist (OAuth2 и API v1)

Исходящий контракт бота с Todoist. Реализуется `TodoistOAuthClient` и `TodoistApiClient` в Infrastructure. Соответствует FR-004–FR-016, R-001, R-004, R-006, R-010, R-012.

## Базовые адреса

| Назначение | Метод и URL |
|------------|-------------|
| Страница согласия | `GET https://app.todoist.com/oauth/authorize` |
| Обмен кода / продление | `POST https://api.todoist.com/oauth/access_token` |
| Профиль аккаунта | `GET https://api.todoist.com/api/v1/user` |
| Отзыв токена | `POST https://api.todoist.com/api/v1/revoke` |

Все адреса конфигурируемы (`TodoistOptions`), значения по умолчанию — указанные.

## 1. Authorization request

Бот формирует ссылку:

```text
https://app.todoist.com/oauth/authorize
  ?client_id={ClientId}
  &scope=data:read_write
  &state={state}
  &response_type=code
  &redirect_uri={RedirectUri}
```

- `state` — 32 случайных байта (base64url), одноразовый, TTL 10 минут.
- `scope` — из `Todoist:Scopes`; по умолчанию `data:read_write`.
- `redirect_uri` — точное значение `Todoist:RedirectUri`.
- Пользователь переходит по ссылке, входит в Todoist и подтверждает доступ.

## 2. Token exchange

```http
POST https://api.todoist.com/oauth/access_token
Content-Type: application/x-www-form-urlencoded

client_id=...&client_secret=...&code=...&redirect_uri=...
```

Успех `200`:

```json
{
  "access_token": "...",
  "token_type": "Bearer",
  "expires_in": 3600,
  "refresh_token": "...",
  "scope": "data:read_write"
}
```

- `refresh_token` для новых приложений присутствует; если поле отсутствует, приложение считается legacy: привязка сохраняется, access token используется до истечения, автопродление недоступно, по истечении требуется повторный `/link`.
- `scope` сохраняется как `GrantedScopes`.
- `expires_in` преобразуется в `AccessTokenExpiresAtUtc = now + expires_in`.
- Токены немедленно шифруются; в логи не попадают.

Ошибки:

| Ответ | Причина | Действие |
|-------|---------|----------|
| `400 bad_authorization_code` | код неверный/просрочен/использован | `todoist.exchange_failed`, `State=None`, повторный `/link` |
| `400 incorrect_application_credentials` | неверные client id/secret | `todoist.exchange_failed`, лог без секретов, повторный `/link` |
| `429` | rate limit | `todoist.rate_limited`, повтор позже |
| `5xx`/таймаут | недоступность | `todoist.unavailable`, повтор позже |

Автоматические ретраи **не выполняются**: код одноразовый.

## 3. Продление (refresh)

```http
POST https://api.todoist.com/oauth/access_token
Content-Type: application/x-www-form-urlencoded

client_id=...&client_secret=...&grant_type=refresh_token&refresh_token=...
```

Успех `200`: новый `access_token`, `expires_in`, **новый** `refresh_token` (ротация), `scope`.

- Новые access и refresh сохраняются одной транзакцией; старый refresh заменяется.
- Продление выполняется под `ITelegramUserLock` при остатке access < 5 минут или после `401`.
- `invalid_grant` → `Status=Invalid`, `todoist.relink_required`.
- Таймаут/5xx → **без ретрая**, `Status=Invalid`, `todoist.relink_required` (исход неизвестен; повтор старого refresh за пределами 60-секундного grace-окна приводит к отзыву всех токенов).
- Повтор внутри grace-окна не даёт новый refresh token, поэтому восстановление невозможно; выбрана безопасная деградация до повторной привязки.

## 4. Профиль аккаунта

```http
GET https://api.todoist.com/api/v1/user
Authorization: Bearer {access_token}
```

Успех `200`:

```json
{
  "id": "1234567",
  "full_name": "Имя Фамилия",
  "email": "user@example.com"
}
```

- Используются только `id` (как `TodoistUserId`) и `full_name` (fallback — `name`, затем нейтральное «Аккаунт Todoist»).
- `email` и прочие поля не сохраняются и не логируются.
- `401` → попытка refresh один раз; повторный `401` → `Status=Invalid`, `todoist.relink_required`.
- `429` → `todoist.rate_limited`; `5xx`/таймаут → `todoist.status_unavailable` (в `/status` показывается последнее известное состояние).
- GET идемпотентен: политика retry (3 попытки, jitter, учёт `Retry-After`), таймаут 5 с на попытку / 10 с суммарно.

## 5. Отзыв доступа (revoke)

```http
POST https://api.todoist.com/api/v1/revoke
Authorization: Basic base64(client_id:client_secret)
Content-Type: application/x-www-form-urlencoded

token={refresh_token}&token_type_hint=refresh_token
```

- При отвязке сначала отзывается refresh token; если Todoist вернул ошибку — делается одна попытка с access token (`token_type_hint=access_token`).
- `200`/`204` — успех.
- `400`/`401`/`403`/`404` — revoke не удался: локальные данные всё равно удаляются, пользователь получает ссылку на ручное управление интеграциями.
- Таймаут/`5xx` — то же.
- Автоматических ретраев нет; revoke не должен задерживать отвязку более 10 секунд.
- Токен и Basic-креденшелы не логируются.

## 6. Заголовки и транспорт

- Все запросы: `Accept: application/json`.
- OAuth-запросы: `Content-Type: application/x-www-form-urlencoded`.
- API-запросы: `Authorization: Bearer {access_token}`.
- `client_secret` передаётся только в теле OAuth-запроса или в Basic-заголовке revoke; никогда в query string, логах и сообщениях.
- `User-Agent` — `TodoistBot/1.0` (без секретов).

## 7. Таймауты и устойчивость

| Клиент | Таймаут | Retry |
|--------|---------|-------|
| `TodoistOAuthClient` (exchange/refresh/revoke) | 10 с | Нет |
| `TodoistApiClient` (`GET user`) | 5 с на попытку, 10 с суммарно | 3 попытки на 408/429/5xx, экспоненциальный backoff + jitter, `Retry-After` |

- Отмена пользователем/остановка приложения передаётся через `CancellationToken`.
- Ожидаемые HTTP-статусы и сетевые сбои возвращаются как `Result`-ошибки, а не исключения (принцип VI).
- Исключения допустимы только для нарушения инвариантов (например, отсутствие обязательного поля в успешном ответе).

## 8. Маппинг ошибок

| Событие | Код | Сообщение пользователю |
|---------|-----|------------------------|
| `access_denied` | `todoist.access_denied` | Доступ не предоставлен. Привязка не выполнена. /link — попробовать снова. |
| state неизвестен/просрочен | `todoist.state_invalid` | Ссылка устарела или уже использована. /link — получить новую. |
| `bad_authorization_code`, `incorrect_application_credentials` | `todoist.exchange_failed` | Не удалось завершить привязку. Попробуйте /link. |
| `invalid_grant`, повторный `401` | `todoist.relink_required` | Доступ к Todoist истёк. Привяжите аккаунт заново через /link. |
| таймаут/`5xx` OAuth | `todoist.unavailable` | Todoist временно недоступен. Попробуйте позже: /link. |
| `429` | `todoist.rate_limited` | Слишком много запросов к Todoist. Попробуйте через несколько минут. |
| `5xx`/таймаут `GET user` | `todoist.status_unavailable` | Не удалось проверить актуальность привязки. Показано последнее известное состояние. |
| revoke не удался | `todoist.revoke_failed` | Аккаунт отвязан. Отзовите доступ приложения в настройках Todoist вручную. |

Сообщения не содержат тел ответов Todoist, кодов `error_code`, токенов и стеков.

## 9. Логирование

- Логируются: тип операции (`link_exchange`, `refresh`, `revoke`, `user_info`), `TelegramUserId`, результат (успех/код ошибки), длительность.
- Не логируются: `code`, `state`, `access_token`, `refresh_token`, `client_secret`, Authorization-заголовки, тела запросов/ответов.
- Serilog-политика маскировки MVP 1 дополняется тестом, который проверяет отсутствие секретов в перехваченных логах.

## 10. Sequence (успешная привязка)

```text
Пользователь → Бот: /link
Бот → БД: создать TodoistAuthorizationRequest (StateHash), State=AwaitingTodoistAuthorization
Бот → Пользователь: URL-кнопка на app.todoist.com/oauth/authorize
Пользователь → Todoist: вход и согласие
Todoist → Бот: GET /todoist/oauth/callback?code&state
Бот → БД: атомарно удалить pending по StateHash
Бот → Todoist: POST /oauth/access_token (code)
Todoist → Бот: access + refresh + expires_in + scope
Бот → Todoist: GET /api/v1/user (Bearer)
Todoist → Бот: id + full_name
Бот → БД: зашифровать токены, сохранить TodoistBinding (Active), State=None
Бот → Пользователь: «Аккаунт Todoist привязан…»
Бот → Браузер: HTML «Вернитесь в Telegram»
```