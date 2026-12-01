# Phase 0 — Research: Привязка аккаунта Todoist через OAuth2 (MVP 2)

Источник: [spec.md](./spec.md), [plan.md](./plan.md), конституция `.specify/memory/constitution.md` v1.2.0.
Все неизвестные Technical Context разрешены; маркеров `NEEDS CLARIFICATION` не осталось.

## R-001. Протокол и эндпоинты Todoist OAuth2

**Decision**: Использовать OAuth2 authorization code flow для конфиденциального клиента (server-side приложение с `client_secret`).

- Авторизация: `GET https://app.todoist.com/oauth/authorize`
  - параметры: `client_id`, `scope` (через запятую), `state`, `response_type=code`, `redirect_uri`;
  - scope: `data:read_write` (покрывает чтение и запись задач, проектов, меток, фильтров).
- Обмен кода: `POST https://api.todoist.com/oauth/access_token`
  - `application/x-www-form-urlencoded`: `client_id`, `client_secret`, `code`, `redirect_uri`;
  - ответ: `access_token`, `token_type=Bearer`, `expires_in=3600`, `refresh_token`, `scope`.
- Продление: тот же endpoint, `grant_type=refresh_token`, `client_id`, `client_secret`, `refresh_token`; refresh token ротируется при каждом успешном продлении.
- Отзыв: `POST https://api.todoist.com/api/v1/revoke` по RFC 7009, HTTP Basic (`client_id:client_secret`), form-поля `token`, `token_type_hint` (`refresh_token` или `access_token`).
- Профиль аккаунта: `GET https://api.todoist.com/api/v1/user` с `Authorization: Bearer <access_token>`; поля `id`, `full_name` (fallback — `name`).
- Ошибки: `400 invalid_request`/`bad_authorization_code`/`incorrect_application_credentials`, `401 Unauthorized` (`error_code 477`), `429` с `Retry-After`, `invalid_grant` при неудачном refresh.

**Rationale**: Это официальный путь Todoist для внешних приложений; он исключает передачу персонального токена через чат, позволяет ограничить права и отозвать доступ. Текущая документация Todoist описывает API v1 и OAuth2 с refresh-токенами по умолчанию для новых приложений.

**Alternatives considered**:
- Персональный API-токен в чате — отклонён пользователем и поправкой к конституции; секрет проходит через переписку, права не ограничиваются.
- PKCE для публичного клиента — не нужен: у нас конфиденциальный серверный клиент с секретом; PKCE добавил бы сложность без выигрыша. Возможен как усиление позже.
- Dynamic Client Registration / Client ID Metadata Document — не подходит: боту нужен стабильный `client_secret` и предсказуемый redirect URI, регистрация в App Management Console проще.
- Sync API вместо REST API v1 — избыточен для MVP 2; нужен только профиль аккаунта.

## R-002. Одноразовый state и хранение pending-запроса

**Decision**: Генерировать state криптографически стойким генератором (32 байта, base64url), хранить в БД только SHA-256 хэш, связывать с `TelegramUserId`, TTL 10 минут, один активный запрос на пользователя, потреблять атомарно одним `DELETE` с условием по хэшу и сроку.

- `/link` делает upsert: удаляет прежний pending пользователя и создаёт новый (или обновляет строку).
- Callback ищет хэш, проверяет срок, затем выполняет `ExecuteDeleteAsync` по `StateHash` + `ExpiresAtUtc > now`; `count == 1` означает, что запрос потреблён этим обработчиком.
- Сырой state не пишется в БД, логи и HTML; при утечке БД он не позволяет завершить чужую авторизацию.
- После успеха/отказа/истечения строка удаляется; `User.State` возвращается в `None`.
- Очистка просроченных строк — при `/link` и при обработке callback (opportunistic cleanup); отдельный фоновый janitor не нужен.

**Rationale**: DB переживает перезапуск (принцип IV), атомарный DELETE защищает от двойного callback даже между экземплярами, хэш снижает ценность утечки БД. Один pending на пользователя упрощает UX и соответствует FR-003.

**Alternatives considered**:
- `IDistributedCache` — требует общего кэша и не даёт атомарного одноразового потребления без дополнительных примитивов; для MVP усложняет эксплуатацию.
- Хранить state в plaintext — утечка БД позволила бы перехватить авторизацию.
- JWT-state без хранения — невозможно отозвать/аннулировать при повторном `/link` и сложно гарантировать одноразовость.
- Разрешить несколько pending-запросов — старые ссылки оставались бы валидными, что противоречит FR-003.

## R-003. Шифрование токенов и ключи Data Protection

**Decision**: Шифровать access и refresh токены по отдельности через `IDataProtectionProvider` с purpose `TodoistBot.TodoistTokens.v1.access` и `TodoistBot.TodoistTokens.v1.refresh`. В БД хранить только ciphertext. Ключи Data Protection персистентно хранить в каталоге `DataProtection:KeysPath` (по умолчанию `data-protection-keys` рядом с приложением; в Docker — volume), application name — `TodoistBot`.

- Абстракция `ITodoistTokenProtector` в Application, реализация на Data Protection в Infrastructure.
- Разные purpose для access/refresh не позволяют подставить один шифротекст вместо другого.
- Каталог ключей добавляется в `.gitignore`; в production — защищённый volume, доступный только процессу бота.
- Без персистентных ключей после перезапуска/пересоздания контейнера токены стали бы нечитаемыми; это описано в quickstart.

**Rationale**: Конституция прямо требует Data Protection; это проверенная реализация с ротацией ключей и защитой от подмены purpose. Персистентность ключей — обязательное условие работоспособности привязки после рестарта.

**Alternatives considered**:
- Собственный AES-GCM с ключом из конфигурации — больше кода и ответственности за nonce/ротацию/key management.
- Хранение ключей в БД — возможно, но усложняет миграции и повышает риск: ключи рядом с шифротекстом.
- Ephemeral keys по умолчанию — ломают привязки при перезапуске в контейнере.

## R-004. Жизненный цикл access/refresh токенов

**Decision**:

- Перед использованием токена проверять `AccessTokenExpiresAtUtc`; продлевать заранее при остатке менее 5 минут.
- Продление выполнять только под `ITelegramUserLock` для этого `TelegramUserId`; сохранять новый access, новый refresh (ротация) и новую экспирацию одной транзакцией.
- При `401` от Todoist API: один раз продлить токен и повторить исходный GET; если продление не удалось — пометить привязку `Invalid` и вернуть ошибку «требуется повторная привязка».
- При `invalid_grant`, `401`, `403` на refresh — `Invalid` без ретраев.
- При таймауте/5xx/неизвестном исходе refresh — **не ретраить** и пометить `Invalid`, предложив `/link`. Причина: успешный refresh мог состояться, но ответ потерян; ротированный refresh token неизвестен, а повтор старого за пределами 60-секундного grace-окна приведёт к отзыву всех токенов (replay detection).
- Внутри grace-окна повтор вернул бы access без нового refresh, поэтому восстановить привязку всё равно нельзя — безопаснее сразу запросить повторную авторизацию.
- Фонового таймера продления нет: продление происходит при обращении (`/status`, будущие операции с задачами) и в callback не требуется.

**Rationale**: Соответствует FR-014–FR-016 и принципу III. Ротация refresh token — главный источник гонок; сериализация по пользователю и отказ от автоматических ретраев исключают отзыв доступа.

**Alternatives considered**:
- Ретраить refresh при таймауте — риск replay-отзыва всего гранта.
- Продлевать в фоне по расписанию — лишняя инфраструктура и те же гонки.
- Хранить refresh token в distributed cache — секрет вне защищённого хранилища, противоречит принципу V.
- Не продлевать вовсе — привязка перестанет работать через час.

## R-005. Callback-эндпоинт и уведомление пользователя

**Decision**: Добавить Minimal API endpoint `GET /todoist/oauth/callback` в `TodoistBot.Bot`.

- Параметры: `code`, `state` при успехе; `error` (+ `state`) при отказе.
- Обработчик: найти/потреблять pending по хэшу state → взять per-user lock → обменять код → получить профиль → сохранить привязку → отправить сообщение в Telegram → вернуть простую русскую HTML-страницу.
- Страницы: успех («Готово. Вернитесь в Telegram.»), отказ («Доступ не предоставлен…»), устаревшая/неизвестная ссылка («Ссылка устарела. Отправьте /link в Telegram.»), ошибка обмена/сервиса. Без токенов, кодов, state и технических деталей.
- Заголовки: `Content-Type: text/html; charset=utf-8`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`.
- Уведомление в Telegram отправляется только после успешного commit в БД; при сбое уведомления привязка остаётся валидной, а пользователь увидит статус по `/status`.
- Endpoint доступен без аутентификации (так работает OAuth redirect); защита — одноразовый непредсказуемый state + проверка срока + привязка к пользователю.
- Публичный HTTPS-адрес обязателен в production; для разработки используется `http://localhost:5264/todoist/oauth/callback` (или HTTPS-туннель, если Todoist отклонит localhost).

**Rationale**: Это единственный способ принять результат authorization code flow; отдельный сервис не нужен. Страница на русском нужна, потому что пользователь в этот момент находится в браузере, а не в Telegram.

**Alternatives considered**:
- Опрос Todoist из бота без callback — не поддерживается OAuth2 authorization code flow.
- Telegram deep link сразу после согласия без HTTP — Todoist не умеет возвращать в Telegram.
- Отдельный callback-сервис — лишняя эксплуатационная единица для MVP.

## R-006. HTTP-клиенты и политика устойчивости

**Decision**: Два типизированных клиента через `IHttpClientFactory`:

1. `TodoistOAuthClient` — обмен кода, refresh, revoke. Только таймаут (10 с), **без автоматических ретраев**. Ответы 400/401/403/429/5xx и таймауты маппятся в `Result`-ошибки.
2. `TodoistApiClient` — `GET /api/v1/user`. Политика `Microsoft.Extensions.Http.Resilience`: retry до 3 раз на 408/429/5xx с экспоненциальной задержкой и jitter (учёт `Retry-After`), общий таймаут 5 с на попытку / 10 с суммарно.

- Базовый адрес API: `https://api.todoist.com`; authorization — `https://app.todoist.com`.
- Запросы формируются вручную (`FormUrlEncodedContent`), без внешней SDK: нужен минимальный контроль над полями и ошибками.
- Заголовок `Authorization: Bearer` добавляется только к API-запросу; `client_secret` — только в form/body OAuth и Basic для revoke, никогда в query.
- Ожидаемые статусы не бросают исключений; сетевые исключения ловятся и преобразуются в `Result`.

**Rationale**: Ретрай OAuth-эндпоинтов опасен: authorization code одноразовый, refresh token ротируется, повтор может привести к ложному отказу или replay-отзыву. GET профиля идемпотентен и выигрывает от retry. Соответствует принципу VI.

**Alternatives considered**:
- Один клиент с общими ретраями — риск для token endpoint.
- Polly вручную вместо `Microsoft.Extensions.Http.Resilience` — противоречит конституции (зафиксирован стек).
- Использовать Todoist SDK — лишняя зависимость, скрывает нужные коды ошибок.

## R-007. Расширение FSM и перехват ожидающих состояний

**Decision**:

- `DialogState`: `None=0`, `AwaitingTodoistAuthorization=1` (заменяет неиспользуемый `AwaitingTodoistToken`), `AwaitingTaskText=2`, `AwaitingUnlinkConfirmation=3`. Значения хранятся строками; миграция обновляет возможные старые строки `AwaitingTodoistToken` → `AwaitingTodoistAuthorization`.
- `DialogStateGuard` в Application вызывается `UpdateRouter` после регистрации пользователя и до `CommandDispatcher`:
  - `AwaitingTodoistAuthorization`:
    - текст без команды → напоминание «Завершите привязку по ссылке или отправьте /cancel»; состояние сохраняется;
    - `/link` → передаётся в срез (он заменит pending);
    - `/cancel` → удаляет pending, `State=None`, подтверждение;
    - любая другая известная команда → удаляет pending, `State=None`, короткое уведомление об отмене, затем обычная обработка команды;
    - неизвестная команда → напоминание + подсказка `/cancel`.
  - `AwaitingUnlinkConfirmation`:
    - callback `td:unlink:*` → в `UnlinkCallbackHandler`;
    - текст без команды → напоминание нажать кнопку или `/cancel`;
    - `/cancel` или другая команда → очищает токен подтверждения, `State=None`, обрабатывает команду;
    - неизвестная команда → напоминание.
  - любое неожиданное состояние → сообщение на русском, `State=None` (принцип IV).
- Callback-запросы получают `TelegramCallback` (id, data, messageId) вместо одной строки, чтобы можно было ответить на callback и корректно обработать кнопки.

**Rationale**: Централизованный guard избегает дублирования в каждом обработчике и гарантирует, что пользователь не «застрянет» в ожидании. `/link` заменяет pending по FR-003; остальные команды отменяют по FR-013.

**Alternatives considered**:
- Проверки в каждом handler — легко забыть новый сценарий.
- Middleware в Bot — переносит прикладное правило в презентационный слой.
- Не отменять состояние при командах — пользователь застревает, тексты команд трактуются как ожидание.

## R-008. Подтверждение отвязки и защита от устаревших кнопок

**Decision**: Хранить на `TodoistBinding` хэш одноразового токена подтверждения и срок (10 минут).

- `/unlink` при существующей привязке (включая `Invalid`) генерирует 16 случайных байт (base64url), сохраняет SHA-256 и экспирацию, ставит `State=AwaitingUnlinkConfirmation`, отправляет сообщение с кнопками «Да, отвязать» / «Отмена».
- `callback_data`: `td:unlink:ok:<token>` и `td:unlink:no:<token>` (в пределах лимита Telegram 64 байта).
- Callback проверяет `TelegramUserId`, состояние, совпадение хэша и срок; токен одноразовый (очищается до/после действия).
- Подтверждение: best-effort revoke refresh token (fallback — access token), затем удаление `TodoistBinding`, `State=None`, сообщение об успехе. Если revoke не удался — всё равно удалить локальные данные и дать ссылку на управление интеграциями Todoist.
- Отмена: очистить токен, `State=None`, сообщение об отмене, привязка не меняется.
- Устаревшая/повторная кнопка: ответ на callback «Кнопка устарела. Отправьте /status.» без изменения данных.
- `/unlink` без привязки: сообщение «Отвязывать нечего», `/link`.

**Rationale**: Токен в callback data защищает от нажатия старой кнопки после повторной привязки. Хранение хэша, а не токена, снижает ценность утечки БД. Revoke best-effort гарантирует, что пользователь всегда может прекратить доступ бота, даже если Todoist недоступен.

**Alternatives considered**:
- Статический callback data — старая кнопка могла бы отвязать новую привязку.
- Подтверждение текстом («да») — конфликтует с будущим вводом задач и хуже UX.
- Без подтверждения — случайное нажатие необратимо удаляет привязку.
- Блокировать отвязку при недоступном Todoist — пользователь не смог бы отозвать доступ.

## R-009. Тестирование

**Decision**:

- Юнит-тесты (существующий проект): `LinkCommandHandler`, `StatusCommandHandler`, `UnlinkCommandHandler`, `UnlinkCallbackHandler`, `CompleteAuthorizationService`, `TodoistTokenManager`, `DialogStateGuard`, изоляция по `TelegramUserId`.
- Новый `tests/TodoistBot.IntegrationTests`:
  - `Testcontainers.PostgreSql` для реального PostgreSQL;
  - `WireMock.Net` для OAuth token/refresh/revoke и `GET /api/v1/user`;
  - `WebApplicationFactory<Program>` для callback endpoint;
  - временный каталог ключей Data Protection на тест;
  - проверки: успешный обмен, отказ `access_denied`, устаревший/повторный state, шифрование в БД (чтение сырых колонок — нет plaintext), ротация refresh, 401 → refresh → retry, revoke при отвязке, 429/5xx, отсутствие секретов в перехваченных логах.
- Реальный Todoist в тестах не используется; секреты тестовые.
- `dotnet test` запускает оба проекта; интеграционные тесты требуют Docker.

**Rationale**: Конституция VII прямо требует Testcontainers (PostgreSQL) и WireMock.Net и проверку шифрования/работы с Todoist API. Изоляция тестов от сети делает их детерминированными.

**Alternatives considered**:
- SQLite in-memory для интеграционных — не проверяет PostgreSQL-специфику и противоречит конституции.
- Реальные вызовы Todoist — недетерминированно и требует секретов.
- Только юнит-тесты — не покрывает шифрование, endpoint и HTTP-контракты.

## R-010. Версия API и scopes

**Decision**: Использовать текущий Todoist API v1 (`/api/v1/user`, `/api/v1/revoke`), OAuth endpoints `app.todoist.com/oauth/authorize` и `api.todoist.com/oauth/access_token`. Запрашивать `data:read_write`.

- `data:read_write` включает `data:read` и `task:add`; достаточно для будущего создания/изменения задач.
- `data:delete` не запрашивается в MVP 2; добавится отдельным инкрементом при реализации удаления.
- Фактически выданный scope сохраняется в `GrantedScopes` и показывается в `/status`; если он уже, чем ожидалось, привязка всё равно сохраняется, а будущие операции с недостаточными правами потребуют повторной привязки.
- Приложения из App Management Console не предлагают пользователю выбор read-only (это доступно DCR/metadata-клиентам), поэтому сценарий «пользователь выбрал только чтение» считается редким, но обрабатывается.

**Rationale**: v1 — актуальная версия в документации; v2/Sync избыточны. `data:read_write` соответствует заявленному продукту (управление задачами) и не запрашивает лишнее удаление.

**Alternatives considered**:
- `data:read` только — сломает будущие сценарии создания задач, потребует повторной привязки.
- `data:delete` сразу — избыточные права для MVP 2.
- REST v2 — устаревающая версия, документация ведёт на v1.

## R-011. Конфигурация и секреты

**Decision**:

- `TodoistOptions` (секция `Todoist`): `ClientId`, `ClientSecret`, `RedirectUri`, `Scopes` (`data:read_write`), `AuthorizationUrl`, `TokenUrl`, `ApiBaseUrl`, `RevokeUrl`, `PendingLinkLifetimeMinutes` (10), `UnlinkConfirmationLifetimeMinutes` (10), `RefreshSkewSeconds` (300).
- Секреты — User Secrets / переменные окружения: `Todoist__ClientSecret`; `ClientId` и `RedirectUri` тоже конфигурируемы.
- `DataProtectionOptions`: `KeysPath` (по умолчанию `data-protection-keys`).
- Валидация на старте (`ValidateDataAnnotations` + `ValidateOnStart`): непустые `ClientId`, `ClientSecret`, абсолютный `RedirectUri`, положительные TTL.
- `appsettings.json` содержит только пустые значения/дефолты; секретов нет.
- Redirect URI должен **точно** совпадать с зарегистрированным в App Management Console.

**Rationale**: Соответствует принципу V и практике MVP 1 (Options + User Secrets). Fail-fast не даёт запустить бота в состоянии, где привязка гарантированно не работает.

**Alternatives considered**:
- Хранить client secret в `appsettings.json` — запрещено конституцией.
- Ленивая валидация при первом `/link` — ошибка обнаруживается слишком поздно.
- Автогенерация redirect URI из запроса — риск host-header injection и несовпадения с настройками Todoist.

## R-012. Маппинг ошибок и пользовательские сообщения

**Decision**: Ввести `TodoistErrors` (коды + русские сообщения) и единый маппинг:

| Источник | Код | Сообщение пользователю |
|----------|-----|------------------------|
| `error=access_denied` | `todoist.access_denied` | Доступ не предоставлен. Привязка не выполнена. Отправьте /link, чтобы попробовать снова. |
| неизвестный/просроченный state | `todoist.state_invalid` | Ссылка устарела или уже использована. Отправьте /link, чтобы получить новую. |
| `bad_authorization_code` / `incorrect_application_credentials` | `todoist.exchange_failed` | Не удалось завершить привязку. Попробуйте ещё раз через /link. |
| `invalid_grant` / 401 на refresh | `todoist.relink_required` | Доступ к Todoist истёк. Привяжите аккаунт заново через /link. |
| таймаут/5xx OAuth | `todoist.unavailable` | Todoist временно недоступен. Попробуйте позже: /link. |
| 429 | `todoist.rate_limited` | Слишком много запросов к Todoist. Попробуйте через несколько минут. |
| 5xx/таймаут `GET user` | `todoist.status_unavailable` | Не удалось проверить актуальность привязки. Показано последнее известное состояние. |
| revoke не удался | `todoist.revoke_failed` | Доступ бота удалён. Отзовите доступ приложения в настройках Todoist вручную: ссылка. |

**Rationale**: Принцип VI требует Result и понятных русских сообщений; таблица исключает утечку технических деталей и обеспечивает единообразие.

**Alternatives considered**:
- Пробрасывать текст ошибки Todoist — не на русском, может содержать технические детали.
- Одно общее сообщение — плохой UX и невозможно проверить сценарии.

## Итог Phase 0

Все технические неизвестные разрешены. Внешние зависимости, требующие действий пользователя: зарегистрированное приложение Todoist (Client ID/Secret), настроенный redirect URI и публичный HTTPS-адрес для production. Они отражены в quickstart и не блокируют проектирование.