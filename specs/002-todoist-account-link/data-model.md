# Phase 1 — Data Model: Привязка аккаунта Todoist через OAuth2 (MVP 2)

Источник: [spec.md](./spec.md) (FR-002, FR-007, FR-009, FR-024), [research.md](./research.md) (R-002–R-004, R-008).

## Обзор

MVP 2 добавляет две сущности: `TodoistBinding` — привязка аккаунта Todoist к пользователю бота (1:1), и `TodoistAuthorizationRequest` — временный одноразовый запрос авторизации (0..1 активный на пользователя). Существующая сущность `User` не получает новых столбцов, но её `State` начинает использовать новые значения FSM. Секреты (access/refresh token) хранятся только в зашифрованном виде; state авторизации — только в виде хэша.

## Сущности

### User (Пользователь) — существующая, расширяется семантика состояния

| Поле | Тип (концептуально) | Обязательное | Уникальное | Описание |
|------|---------------------|:---:|:---:|----------|
| `Id` | целое, автоинкремент | да | да | Внутренний PK |
| `TelegramUserId` | целое 64 бита | да | да | Ключ мультитенантности |
| `Username` | строка | нет | нет | Telegram-username |
| `FirstName` | строка | нет | нет | Имя из Telegram |
| `CreatedAtUtc` | момент времени (UTC) | да | нет | Дата регистрации |
| `State` | enum `DialogState` (строка) | да | нет | Текущий шаг FSM |

Новые столбцы не добавляются. Новые допустимые значения `State` перечислены ниже; миграция обновляет возможные старые строки `AwaitingTodoistToken` → `AwaitingTodoistAuthorization`.

### TodoistBinding (Привязка Todoist)

| Поле | Тип (концептуально) | Обязательное | Уникальное | Описание |
|------|---------------------|:---:|:---:|----------|
| `Id` | целое, автоинкремент | да | да | Внутренний PK |
| `UserId` | целое, FK → `Users.Id` | да | да (1:1) | Владелец привязки |
| `TodoistUserId` | строка (≤64) | да | нет | Устойчивый идентификатор аккаунта Todoist (не секрет) |
| `DisplayName` | строка (≤256) | да | нет | Отображаемое имя аккаунта для `/status` |
| `AccessTokenProtected` | строка (≤4096) | да | нет | Access token, зашифрованный Data Protection |
| `RefreshTokenProtected` | строка (≤4096) | да (может быть пустой) | нет | Refresh token, зашифрованный Data Protection (актуальная версия после ротации); пусто для legacy-приложений без refresh token |
| `AccessTokenExpiresAtUtc` | момент времени (UTC) | да | нет | Истечение access token |
| `GrantedScopes` | строка (≤512) | да | нет | Фактически выданные scope (через запятую/пробел — как вернул Todoist) |
| `LinkedAtUtc` | момент времени (UTC) | да | нет | Дата текущей успешной привязки |
| `LastValidatedAtUtc` | момент времени (UTC) | да | нет | Последняя успешная проверка/использование токена |
| `Status` | enum `TodoistBindingStatus` (строка) | да | нет | `Active` / `Invalid` |
| `UnlinkRequestTokenHash` | строка (64 hex) | нет | нет | SHA-256 токена подтверждения отвязки |
| `UnlinkRequestExpiresAtUtc` | момент времени (UTC) | нет | нет | Срок действия подтверждения отвязки |
| `Version` | целое 64 бита | да | нет | Optimistic concurrency token; увеличивается при изменении |

**Инварианты**:

- Ровно одна привязка на пользователя (unique `UserId`); привязка не существует без `User` (cascade delete).
- `AccessTokenProtected`/`RefreshTokenProtected` содержат только ciphertext; расшифровка — только в `TodoistTokenManager` непосредственно перед вызовом Todoist.
- Пустой `RefreshTokenProtected` означает, что Todoist выдал legacy-доступ без refresh token: access token используется до истечения, автопродление недоступно, по истечении привязка помечается `Invalid` и требуется `/link`.
- Обновление пары access/refresh и `AccessTokenExpiresAtUtc` выполняется одной операцией сохранения; нельзя сохранить новый access со старым refresh.
- `Status=Invalid` означает, что продление или проверка доступа невозможны; токены могут оставаться в зашифрованном виде для диагностики, но не используются. Повторная привязка заменяет их.
- `UnlinkRequestTokenHash` и `UnlinkRequestExpiresAtUtc` либо оба заданы, либо оба `null`; при подтверждении/отмене/истечении очищаются.
- `Version` используется для optimistic concurrency; при конфликте операция перечитывает запись и повторяет решение (под per-user lock конфликт маловероятен).

### TodoistAuthorizationRequest (Запрос авторизации)

| Поле | Тип (концептуально) | Обязательное | Уникальное | Описание |
|------|---------------------|:---:|:---:|----------|
| `Id` | целое, автоинкремент | да | да | Внутренний PK |
| `UserId` | целое, FK → `Users.Id` | да | да (0..1) | Пользователь, запросивший привязку |
| `StateHash` | строка (64 hex) | да | да | SHA-256 от одноразового state |
| `CreatedAtUtc` | момент времени (UTC) | да | нет | Момент выдачи ссылки |
| `ExpiresAtUtc` | момент времени (UTC) | да | нет | Момент истечения (по умолчанию +10 минут) |

**Инварианты**:

- Не более одного активного запроса на пользователя (unique `UserId`); повторный `/link` заменяет его.
- Сырой state не хранится. В БД попадает только SHA-256 в hex.
- Запрос потребляется атомарно: `DELETE WHERE StateHash = @hash AND ExpiresAtUtc > @now`; успешное удаление ровно одной строки означает, что обработчик получил эксклюзивное право на обмен кода.
- Просроченные и потреблённые запросы удаляются; отдельная история не ведётся.
- Удаляется каскадно вместе с пользователем.

## Перечисления (Enums)

### DialogState

| Значение | Число | Смысл | Активность в MVP 2 |
|----------|:---:|-------|--------------------|
| `None` | 0 | Обычное состояние, ожидание команды | да |
| `AwaitingTodoistAuthorization` | 1 | Ожидается завершение авторизации Todoist по выданной ссылке | да |
| `AwaitingTaskText` | 2 | Ожидается текст новой задачи (будущий инкремент) | нет |
| `AwaitingUnlinkConfirmation` | 3 | Ожидается нажатие кнопки подтверждения отвязки | да |

**Правила переходов**:

| Из | Событие | В | Действие |
|----|---------|---|----------|
| `None` | `/link`, привязки нет или она `Invalid` | `AwaitingTodoistAuthorization` | Создать/заменить pending, выдать ссылку |
| `AwaitingTodoistAuthorization` | `/link` | `AwaitingTodoistAuthorization` | Аннулировать прежний pending, выдать новый |
| `AwaitingTodoistAuthorization` | `/cancel` | `None` | Удалить pending, подтвердить отмену |
| `AwaitingTodoistAuthorization` | другая известная команда | `None` | Удалить pending, уведомить об отмене, выполнить команду |
| `AwaitingTodoistAuthorization` | текст без команды | без изменений | Напомнить про ссылку или `/cancel` |
| `AwaitingTodoistAuthorization` | callback: успех | `None` | Обменять код, сохранить привязку, уведомить |
| `AwaitingTodoistAuthorization` | callback: `access_denied` | `None` | Удалить pending, уведомить об отказе |
| `AwaitingTodoistAuthorization` | callback: неизвестный/просроченный state | без изменений | Показать страницу «ссылка устарела»; пользователь может `/link` или `/cancel` |
| `None` | `/unlink` при наличии привязки | `AwaitingUnlinkConfirmation` | Создать токен подтверждения, показать кнопки |
| `AwaitingUnlinkConfirmation` | callback `td:unlink:ok` с валидным токеном | `None` | Revoke, удалить привязку, подтвердить |
| `AwaitingUnlinkConfirmation` | callback `td:unlink:no` с валидным токеном | `None` | Очистить токен, подтвердить отмену |
| `AwaitingUnlinkConfirmation` | `/cancel` или другая известная команда | `None` | Очистить токен, обработать команду |
| `AwaitingUnlinkConfirmation` | текст без команды | без изменений | Напомнить про кнопки или `/cancel` |
| любое | неожиданное/несовместимое состояние | `None` | Сообщение на русском, сброс состояния |

### TodoistBindingStatus

| Значение | Смысл |
|----------|-------|
| `Active` | Привязка действует; access/refresh можно использовать и продлевать |
| `Invalid` | Доступ отклонён или продление невозможно; требуется повторный `/link` |

**Переходы**:

- нет привязки → `Active`: успешный callback.
- `Active` → `Invalid`: `401` после неудачного продления, `invalid_grant`, таймаут/5xx при refresh (исход неизвестен).
- `Invalid` → `Active`: успешный повторный `/link` (токены и данные аккаунта заменяются, `LinkedAtUtc` обновляется).
- `Active`/`Invalid` → удалено: подтверждённый `/unlink` (revoke best-effort, затем удаление).

## Модель хранения (EF Core)

### Таблица `TodoistBindings`

- PK: `Id`.
- Уникальный индекс: `IX_TodoistBindings_UserId` на `UserId` (1:1).
- FK `UserId` → `Users.Id`, `OnDelete(Cascade)`.
- `Status` и enum-поля — `HasConversion<string>()`, `HasMaxLength(32)`.
- `TodoistUserId` ≤64, `DisplayName` ≤256, `GrantedScopes` ≤512, ciphertext ≤4096.
- `Version` — `IsConcurrencyToken()`; значение увеличивается сервисным слоем перед сохранением.
- `UnlinkRequestTokenHash` ≤64, nullable; индекс не требуется (поиск идёт по PK/UserId).

### Таблица `TodoistAuthorizationRequests`

- PK: `Id`.
- Уникальные индексы: `IX_TodoistAuthorizationRequests_UserId` (один активный на пользователя), `IX_TodoistAuthorizationRequests_StateHash` (поиск callback).
- Индекс `IX_TodoistAuthorizationRequests_ExpiresAtUtc` для opportunistic-очистки.
- FK `UserId` → `Users.Id`, `OnDelete(Cascade)`.
- `StateHash` — 64 hex-символа, фиксированная длина.

### Миграция `AddTodoistOAuth`

- Создаёт обе таблицы, индексы и FK.
- Выполняет `UPDATE Users SET State = 'AwaitingTodoistAuthorization' WHERE State = 'AwaitingTodoistToken'` (совместимость с зарезервированным значением MVP 1).
- Применяется управляемо (`Database.Migrate()` в Development, отдельная команда в production).

### Ключи Data Protection

- Каталог `DataProtection:KeysPath`, application name `TodoistBot`.
- Не хранится в БД и не коммитится; в Docker монтируется volume.
- Потеря ключей делает существующие ciphertext нечитаемыми → пользователю потребуется повторная привязка; это документируется в quickstart.

## Диаграмма (текстовая)

```text
User (1) ──── (0..1) TodoistBinding
  │                    ├─ AccessTokenProtected   (ciphertext)
  │                    ├─ RefreshTokenProtected  (ciphertext)
  │                    ├─ AccessTokenExpiresAtUtc
  │                    ├─ TodoistUserId / DisplayName
  │                    ├─ GrantedScopes
  │                    ├─ Status (Active|Invalid)
  │                    ├─ UnlinkRequestTokenHash / ExpiresAt
  │                    └─ Version (concurrency)
  │
  └── (0..1) TodoistAuthorizationRequest
                       ├─ StateHash (SHA-256)
                       ├─ CreatedAtUtc / ExpiresAtUtc
                       └─ UserId (unique)
```

## Правила валидации и безопасности

- Любая выборка `TodoistBinding`/`TodoistAuthorizationRequest` в пользовательском сценарии фильтруется по `TelegramUserId` через join на `Users`; выборки по внутреннему `UserId` допускаются только внутри callback, где пользователь уже установлен из pending.
- `StateHash` вычисляется как SHA-256 от base64url-state; сравнение — по hex-строке.
- Токены никогда не попадают в доменные события, тексты ошибок, логи и HTML; в Domain/Application они представлены только защищёнными строками.
- При сохранении нового refresh token старый ciphertext заменяется атомарно вместе с access.
- Значения TTL: pending 10 минут, подтверждение отвязки 10 минут; оба настраиваемы.
- Проверка `Status` перед использованием токена: `Invalid` → немедленный `Result` с требованием повторной привязки, без обращения к Todoist.