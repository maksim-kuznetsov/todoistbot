# OCR: результаты второго раунда (допроверка и исправления)

Дополнение к [`ocr-backend-unverified-findings.md`](./ocr-backend-unverified-findings.md) и полному сырому отчёту [`ocr-backend-scan-2026-12-02.md`](./ocr-backend-scan-2026-12-02.md).

- Проверено индивидуально по коду: **~97** замечаний из §4 первого файла.
- Исправлено в этом раунде: **~75**.
- **Не подтверждено (опровергнуто): 5** (см. §2).
- Отложено (подтверждено, но не исправлено — нужна миграция/возможность/решение): **8** (см. §3).
- Проверка: `dotnet build` — 0 ошибок; `dotnet test tests/TodoistBot.UnitTests` — 391/391.

---

## §1. Что исправлено в этом раунде (по областям)

**Routing / Commands**
- `CallbackDispatcher` — try/catch вокруг обработки: исключение больше не оставляет callback без ответа.
- `CommandParser` — единый поиск разделителя по `char.IsWhiteSpace` (NBSP и др.).
- `UnknownMessageHandler`/`UnknownMessages` — лимит эха команды; списки команд в `CommandDispatcher`/`CallbackDispatcher` берутся из `UnknownMessages.AvailableCommands`.
- `StartMessages`/`HelpMessages` — общий текст описания `/tasks`.
- `ITelegramMessageSender`/`ITodoistTokenProtector` — XML-doc о бросаемых исключениях.

**Authorization / Link**
- `TodoistTokenManager` — не затирает валидный refresh token пустым; `SaveChanges` в try/catch; инвалидация с `CancellationToken.None`.
- `CompleteAuthorizationService` — истёкший state сбрасывает диалог и уведомляет; защита от исключений после `TryConsumeAsync`.
- `StartTodoistAuthorizationService` — откат при сбое отправки ссылки; корректная сборка URL (фрагмент `#`, `?` на конце).
- `TodoistErrors` — коды вынесены в константы; убран порядок-зависимый инициализатор. `LinkMessages.StartFailed` удалён.

**Projects**
- `ProjectMessages.TruncateName` — резерв под «…» и без разрыва суррогатной пары.
- `ProjectListRenderer` — пропуск невалидных id перед `BuildSelect`; удалён пустой `if`.
- `ProjectSelectionService` — отсутствующий `User` → `NotLinked`.
- `ProjectSelectionCallbackHandler` — лимит 200 для ответа callback; общий маппер ошибок.
- `ProjectTarget.IsInbox` — вычисляемое свойство (единый источник истины).
- `ProjectCommandHandler` — общий маппер + логирование. `ProjectErrors.ToUserMessage`.

**Tasks**
- `TaskErrors.FromRefresh` реально маппит; добавлен `ToCreateUserMessage` (общий для `/add` и «из списка»).
- `TaskProjectFilter` — `Trim()` для id Inbox.
- `TaskListLoader` — `ILogger` + логирование скрытого исключения.
- `TaskListView` — `ProjectMessages.InboxName` вместо литерала.
- `TasksMessages.EmptyInProject` — `Escape`/`TruncateName`.
- `AddMessages` — удалён мёртвый код (`AddCancelledByCommand`, 2-арг. `BuildCreated`).
- `TaskListRefresher` — fallback при нередактируемом пустом списке; обработка сбоя `SaveAsync` с инвалидацией снимка.
- `AddTaskFromListService` — delete в try/catch; обновление списка при `CreationUncertain`; восстановление add-target при сбое обновления; общий маппер.
- `AddCommandHandler` — пост-создание защищено try/catch; общий маппер.
- `TasksRefreshCallbackHandler` — реальная причина ошибки в ответе.
- `CompleteTaskCallbackHandler` — `CompletedFallback`/`ReopenFallback` + логирование.
- `TasksAddCallbackHandler` — не перезаписывает активный чужой сценарий (guard по состоянию).
- `TodoistTaskAccess` — общий `ResolveAccessAsync`; единый дедлайн (таймаут не удваивается).
- `TasksCommandHandler` — при пустом списке инвалидируется прежний снимок.

**Status / Unlink**
- `StatusMessages.DescribeAccess` — nullable scopes.
- `StatusCommandHandler` — повторный 401 инвалидирует; временный сбой → `BuildUnavailable`; логирование веток отказа.
- `UnlinkMessages` — константы тостов; `UnlinkCallbackData` (единый разбор/сборка); тост отражает результат отвязки.
- `UnlinkCommandHandler` — откат состояния/токена при сбое отправки кнопок.

**Bot**
- `TodoistOAuthEndpoints` — коды через `TodoistErrors.*`, ветка `unauthorized`, отдельная обработка `OperationCanceledException`, лог неизвестных кодов.
- `LongPollingService` — обработка ошибки `GetMe`; `AllowedUpdates` только Message/CallbackQuery; таймаут на обработку апдейта.
- `SensitiveDataDestructuringPolicy` — кэш `PropertyInfo[]`/признака чувствительности по типу.

**Domain**
- `TelegramUserId.From` — валидация (неположительные отклоняются), ctor скрыт.
- `Result` — `ArgumentNullException` для `error`.
- `Result<T>` — запрет `Success(null)`.
- `ITodoistBindingRepository.GetByUserIdAsync` — doc о доверенном источнике (принцип II).

**Infrastructure**
- `MemoryTaskAddTargetStore` — TTL через `IMemoryCache`.
- `AppDbContextFactory`/`PostgresDesignTimeDbContextFactory` — строка подключения из `Database__ConnectionString`.
- Миграция `20261130184825_AddTodoistOAuth` — `Down` откатывает значения `State`.
- `TodoistApiClient` — верхняя граница пагинации; ошибка списка проектов = `ProjectErrors.ProjectListUnavailable`.
- `TodoistOAuthClient` — обработка `JsonException`.

---

## §2. Не подтверждено (опровергнуто)

1. **`Commands/Start/StartMessages.cs:12` — «пустой `DisplayName` → “Аккаунт Todoist привязан: .”»**
   Не воспроизводится: `TodoistBinding.DisplayName` заполняется `TodoistApiClient` со значением `displayName ?? "Аккаунт Todoist"`, при этом пустое `full_name`/`name` отбрасывается проверкой `IsNullOrWhiteSpace`. Пустым в активной привязке не бывает.

2. **`Todoist/Projects/ProjectSelectionService.cs:255-259` — «сохранённый id Inbox трактуется по-разному»**
   Не воспроизводится: `SelectProjectAsync` при выборе Inbox вызывает `ResetProjectAsync` (пишет `null`), поэтому id Inbox в `User.SelectedProjectId` никогда не сохраняется.

3. **`Todoist/Tasks/Common/TaskListView.cs:23` — «`DueSortKey` локальное время сортирует неверно»**
   Противоречит спецификации: `specs/003-todoist-task-management/data-model.md` прямо фиксирует `DueSortKey` как «локальное время, сопоставимое с отображаемым». Текущее поведение — намеренное.

4. **`Bot/Logging/SensitiveDataDestructuringPolicy.cs:54` — «рекурсия/StackOverflow на EF-цикле `TodoistBinding.User` ↔ `User.Binding`»**
   Цикла нет: `User` не имеет обратной навигации на `TodoistBinding` (только `TodoistBinding.User`). Текущий граф не рекурсивен.

5. **`Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:18-20` — «read-only выборке нужен `AsNoTracking`, иначе фантомные сущности»**
   `AsNoTracking()` здесь сломал бы сценарий: `CompleteAuthorizationService` через `pending.User` сбрасывает `DialogState` (`ResetStateAsync` → `SaveChangesAsync`), что требует отслеживания сущности. Трекинг — намеренный.

Дополнительно (спорно/не подтверждено): `Infrastructure/Todoist/TodoistApiClient.cs:242-246` — «любой 400 при `projectId` → `ProjectUnavailable`». Контент валидируется на клиенте заранее (`TaskContentValidator`), поэтому 400 с `projectId` с высокой вероятностью означает неверный проект; трактовка выглядит намеренной.

---

## §3. Отложено (подтверждено, но требует миграции/возможности/решения)

1. **`Bot/Program.cs` — ключи Data Protection без шифрования** (Linux/macOS). Нужен сертификат (`ProtectKeysWith*`) или постоянный volume; иначе ломается расшифровка уже сохранённых токенов.
2. **`Bot/Messaging/TelegramMessageSender.cs:114-117` — контракт ошибок транспорта** (`Try*` ловят только `ApiRequestException`). Единый маппинг сети/таймаутов в `Result` затрагивает несколько методов и вызывающий код.
3. **`Bot/Messaging/TelegramMessageSender.cs:205-207` — `IsMessageNotModified` по английской подстроке**. Надёжного структурного критерия от Telegram нет; оставлено как есть.
4. **`Application/Todoist/Link/StartTodoistAuthorizationService.cs:62` — `DeleteExpiredAsync` на каждый `/link`**. Логичнее периодическая фоновая задача; в интерактивном пути оставлено.
5. **`Infrastructure/Persistence/Configurations/TodoistAuthorizationRequestConfiguration.cs:22` — индекс `ExpiresAtUtc` не используется**. Чтобы фильтр транслировался в SQL, нужен value converter `DateTimeOffset`→ticks/long + миграция.
6. **`Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:50-52` — `TryConsumeAsync` игнорирует `nowUtc` (TOCTOU)**. Заблокировано тем же ограничением SQLite (`DateTimeOffset` не транслируется); нужен value converter.
7. **`Bot/.../ProjectSelectionCallbackHandler.cs:51-55` — `td:project:close` не убирает клавиатуру**. Требует возможности sender «отправить пустой reply_markup»; при этом кнопка `close` нигде не рендерится (ветка недостижима).
8. **`Application/Todoist/Tasks/List/TasksCommandHandler.cs:74` — дублирование пустого состояния с `TaskListRenderer.RenderNotice`**. Тесты ожидают `SendTextWithCallbackButtonsAsync`; безопасный рефактор отложен.

---

## §4. Проверка

- `dotnet build TodoistBot.slnx` — 0 ошибок, 0 предупреждений.
- `dotnet test tests/TodoistBot.UnitTests` — 391/391.
- `MemoryTaskAddTargetStoreTests` обновлены под новый конструктор (TTL).
- `SensitiveDataDestructuringPolicyTests`/`SecretMaskingTests` — маскирование секретов.

Отложенные пункты §3 можно взять отдельной задачей (2 из них — один SQLite value converter + миграция).
