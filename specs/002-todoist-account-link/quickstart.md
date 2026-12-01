# Quickstart — проверка привязки Todoist (MVP 2)

Практическое руководство для локальной проверки функции. Контракты и правила — в [contracts/](./contracts/), модель данных — в [data-model.md](./data-model.md), решения — в [research.md](./research.md).

## 1. Предусловия

- .NET SDK 10.
- Telegram-бот и токен от [@BotFather](https://t.me/BotFather).
- Аккаунт Todoist.
- Приложение, зарегистрированное в Todoist App Management Console:
  `https://app.todoist.com/app/settings/integrations/app-management`
  - Client ID и Client Secret;
  - OAuth redirect URL: `http://localhost:5264/todoist/oauth/callback` для разработки;
  - scopes: `data:read_write`.
- Docker — только для интеграционных тестов (Testcontainers).

> Если Todoist отклоняет `http://localhost`, поднимите HTTPS-туннель (ngrok/Cloudflare Tunnel) и зарегистрируйте его URL как redirect URI.

## 2. Настройка секретов

```powershell
dotnet user-secrets --project src/TodoistBot.Bot set "TelegramBot:Token" "<токен_бота>"
dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:ClientId" "<client_id>"
dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:ClientSecret" "<client_secret>"
dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:RedirectUri" "http://localhost:5264/todoist/oauth/callback"
dotnet user-secrets --project src/TodoistBot.Bot set "DataProtection:KeysPath" "C:\Projects\todobot\data-protection-keys"
```

Альтернатива — переменные окружения: `TelegramBot__Token`, `Todoist__ClientId`, `Todoist__ClientSecret`, `Todoist__RedirectUri`, `DataProtection__KeysPath`.

Проверка, что секреты не попали в репозиторий:

```powershell
git status
Select-String -Path src/TodoistBot.Bot/appsettings*.json -Pattern "client_secret|ClientSecret|refresh_token"
```

Ожидается: `appsettings` содержит только пустые значения/дефолты; секретов нет.

## 3. Сборка, миграции и запуск

```powershell
dotnet build -warnaserror
dotnet ef database update --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot
dotnet run --project src/TodoistBot.Bot --launch-profile http
```

- Health: `GET http://localhost:5264/health` → `{"status":"ok"}`.
- В Development миграции применяются автоматически при старте.
- Callback доступен по `http://localhost:5264/todoist/oauth/callback`.

## 4. Ручные сценарии

### 4.1. Привязка с нуля

1. Отправить боту `/start`.
   - Ожидается: приветствие, «Аккаунт Todoist не привязан», подсказка `/link`.
2. Отправить `/link`.
   - Ожидается: сообщение с URL-кнопкой «Открыть Todoist» и сроком 10 минут.
3. Открыть ссылку, войти в Todoist, подтвердить доступ.
   - Ожидается: страница «Готово. Вернитесь в Telegram».
   - В Telegram приходит: «Аккаунт Todoist привязан: {имя}…».
4. Отправить `/status`.
   - Ожидается: имя аккаунта, дата привязки, уровень доступа, подсказка `/unlink`.
5. Проверить БД:
   ```powershell
   sqlite3 src/TodoistBot.Bot/todobot.db "SELECT TodoistUserId, DisplayName, Status, length(AccessTokenProtected), length(RefreshTokenProtected) FROM TodoistBindings;"
   ```
   - Ожидается: одна строка, `Status=Active`, ciphertext длиной > 0.
   - Значения `AccessTokenProtected`/`RefreshTokenProtected` не должны совпадать с токенами и не должны содержать читаемый токен.
6. Проверить логи:
   ```powershell
   Select-String -Path src/TodoistBot.Bot/logs/*.log -Pattern "access_token|refresh_token|client_secret|Bearer "
   ```
   - Ожидается: пусто.

### 4.2. Отказ в доступе

1. `/link` → открыть ссылку → нажать «Отмена»/«Deny» в Todoist.
   - Ожидается: страница «Доступ не предоставлен»; в Telegram — сообщение об отказе и предложение `/link`.
2. `/status` → «не привязан».
3. БД: нет строки в `TodoistBindings`; pending удалён.

### 4.3. Устаревшая и повторно использованная ссылка

1. Временно уменьшить TTL (User Secrets):
   ```powershell
   dotnet user-secrets --project src/TodoistBot.Bot set "Todoist:PendingLinkLifetimeMinutes" "1"
   ```
2. `/link`, подождать > 1 минуты, открыть ссылку и подтвердить.
   - Ожидается: страница «Ссылка устарела…»; привязки нет.
3. Вернуть TTL 10 минут.
4. `/link` → успешно привязать → открыть ту же ссылку ещё раз (из истории браузера).
   - Ожидается: страница «Ссылка уже использована…»; вторая привязка не создаётся.

### 4.4. Повторный `/link` аннулирует старую ссылку

1. `/link` → получить ссылку A.
2. `/link` ещё раз → получить ссылку B.
3. Открыть A и подтвердить.
   - Ожидается: страница «Ссылка устарела/недействительна»; привязки нет.
4. Открыть B и подтвердить.
   - Ожидается: успешная привязка.

### 4.5. Команды во время ожидания

1. `/link` → отправить `/help`.
   - Ожидается: уведомление «Привязка отменена…» + обычная справка; `/status` — не привязан.
2. `/link` → отправить произвольный текст.
   - Ожидается: напоминание завершить привязку или `/cancel`; состояние сохраняется.
3. `/link` → `/cancel`.
   - Ожидается: «Привязка отменена. Ссылка больше не действует.»; ссылка из шага 1 не работает.

### 4.6. Отвязка

1. Привязать аккаунт.
2. `/unlink`.
   - Ожидается: вопрос с кнопками «Да, отвязать» / «Отмена».
3. Нажать «Отмена».
   - Ожидается: «Отвязка отменена»; `/status` — привязка на месте.
4. `/unlink` → «Да, отвязать».
   - Ожидается: «Аккаунт Todoist отвязан. Доступ бота отозван.»; `/status` — не привязан; DB-строка удалена.
5. Проверить в Todoist: Settings → Integrations — доступ приложения должен исчезнуть (или быть отозван).
6. Нажать старую кнопку «Да, отвязать» повторно.
   - Ожидается: ответ на callback «Кнопка устарела…», данные не меняются.

### 4.7. Отзыв доступа на стороне Todoist

1. Привязать аккаунт.
2. В Todoist отозвать доступ приложения (Settings → Integrations).
3. `/status`.
   - Ожидается: «Привязка Todoist недействительна…» и предложение `/link`.
4. `/link` → повторная привязка без `/unlink` → успех.

### 4.8. Перезапуск посреди привязки

1. `/link`, не открывая ссылку.
2. Остановить и снова запустить бота.
3. Открыть ранее выданную ссылку и подтвердить.
   - Ожидается: привязка успешна (pending пережил рестарт), либо, если TTL истёк, страница «Ссылка устарела».
4. Убедиться, что после рестарта `/status` и `/cancel` работают корректно.

### 4.9. Недоступность Todoist

1. Запустить интеграционные тесты с WireMock (см. ниже) — сценарии 429/5xx/таймаут.
2. Вручную: отключить сеть/заблокировать `api.todoist.com`, выполнить `/status`.
   - Ожидается: последнее известное состояние + сообщение, что проверить не удалось; приложение не падает.

## 5. Автоматические проверки

```powershell
dotnet test
```

- Юнит-тесты: срезы, FSM, guard, token manager, изоляция.
- Интеграционные тесты (нужен Docker): OAuth callback, шифрование в PostgreSQL, ротация refresh, revoke, 401, отсутствие секретов в логах.

Точечный запуск:

```powershell
dotnet test tests/TodoistBot.IntegrationTests --filter "FullyQualifiedName~EncryptionAtRest"
dotnet test tests/TodoistBot.IntegrationTests --filter "FullyQualifiedName~OAuthCallback"
```

Ожидается: все тесты зелёные; тесты не обращаются к реальному Todoist.

## 6. Проверка конфигурации

```powershell
dotnet user-secrets --project src/TodoistBot.Bot list
```

Ожидается: `Todoist:ClientId`, `Todoist:ClientSecret`, `Todoist:RedirectUri`, `DataProtection:KeysPath`, `TelegramBot:Token`. Секреты не выводятся в логи.

Проверить, что `Todoist:RedirectUri` совпадает с зарегистрированным в Todoist символ в символ (включая порт, схему и путь).

## 7. Production-заметки

- Callback URL — публичный HTTPS; reverse proxy должен передавать путь без изменений.
- `DataProtection:KeysPath` — постоянный volume; без него токены станут нечитаемыми после пересоздания контейнера.
- Запускать один экземпляр бота: Long Polling + in-process per-user lock + ротация refresh token рассчитаны на одного потребителя. При масштабировании потребуется распределённая блокировка и отказ от Long Polling.
- Секреты — только через секрет-хранилище/переменные окружения.
- Логи — без токенов, кодов и state; политика маскировки Serilog включена.

## 8. Типичные проблемы

| Симптом | Причина | Решение |
|---------|---------|---------|
| Todoist: `redirect_uri_mismatch` / «Redirect URI Not Configured» | URI не совпадает с настройками приложения | Сверить схему/порт/путь; обновить в App Management Console |
| Страница «Ссылка устарела» сразу | State не найден: истёк TTL, повторный `/link`, рестарт с потерей БД | Отправить `/link` заново |
| После рестарта «Доступ к Todoist истёк» | Потеряны ключи Data Protection | Вернуть постоянный `KeysPath`; выполнить `/link` заново |
| `/status` всегда «не удалось проверить» | Нет сети/неверный `ApiBaseUrl` | Проверить доступ к `api.todoist.com` и конфигурацию |
| Приложение не стартует | Не заданы `Todoist:ClientId/ClientSecret/RedirectUri` | Заполнить User Secrets; валидация запускается на старте |
| Интеграционные тесты падают | Docker не запущен | Запустить Docker Desktop |