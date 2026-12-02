# OCR: неподтверждённые и отложенные замечания (бэкенд `src`)

Дополнение к полному сырому отчёту: [`ocr-backend-scan-2026-12-02.md`](./ocr-backend-scan-2026-12-02.md).

- Источник: `ocr scan --path src` (OCR v1.14.4, DeepSeek `deepseek-flash`, effort medium)
- Сессия OCR: `afddba0a-2de5-4c09-9784-1f4e06c9aaaa`
- Всего замечаний в скане: **120** (critical ×1, high ×7, medium ×~40, low ×~70)
- Хостом подтверждено и **исправлено**: 20 (см. §1)
- Опровергнуто: 1 (см. §2)
- Отложено (требует решения): 2 (см. §3)
- **Не проверялось индивидуально: ~97 (см. §4)** — это замечания, которые я не верифицировал по коду; трактуйте их как гипотезы OCR до проверки.

> Замечания в §4 сгруппированы по важности и файлу. Формулировка — это claim OCR, а не подтверждённый дефект. Для каждого указаны `файл:строка`, категория и суть.

---

## §1. Что исправлено в этой сессии (для трассировки)

| # | Замечание OCR | Файл | Категория |
|---|---|---|---|
| 1 | record печатает токены в `ToString()` | `Application/Abstractions/TodoistTokenSet.cs` | security high |
| 2 | `TodoistAccessContext` (record) печатает access token | `Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:13` | security medium |
| 3 | политика логирования не маскирует реальные имена (`AccessTokenProtected`, …) | `Bot/Logging/SensitiveDataDestructuringPolicy.cs:61` | security high |
| 4 | `property.GetValue` без try/catch | `Bot/Logging/SensitiveDataDestructuringPolicy.cs:53` | bug high |
| 5 | транзиентные сбои refresh → `RelinkRequired` → `Invalid` | `Infrastructure/Todoist/TodoistOAuthClient.cs:159-188` | bug high |
| 6 | повтор `SaveChanges` проглатывался без отката | `Application/Todoist/Projects/ProjectSelectionService.cs:202-293` | bug high |
| 7 | неатомарная замена запроса авторизации | `Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:22` (+ doc в `Domain/.../ITodoistAuthorizationRequestRepository.cs`) | bug high |
| 8 | нет проверки `ValueKind` при разборе профиля | `Infrastructure/Todoist/TodoistApiClient.cs:83` | bug high |
| 9 | индекс списка обновлялся до записи в кэш | `Infrastructure/Caching/MemoryTaskListViewStore.cs:70` | bug medium |
| 10 | индекс не чистился при промахе кэша | `Infrastructure/Caching/MemoryTaskListViewStore.cs:41` | bug medium |
| 11 | `SemaphoreSlim` не освобождался | `Infrastructure/Concurrency/TelegramUserLock.cs:58` | performance medium |
| 12 | `KnownCommands` без `/project` | `Application/Routing/DialogStateGuard.cs:24` | bug medium |
| 13 | список команд без `/project` + мёртвый `BuildUnknownText` | `Application/Commands/Unknown/UnknownMessages.cs:7,20` | bug/models medium/low |
| 14 | `Provider` без валидации + пустой `ConnectionString` | `Infrastructure/DependencyInjection.cs` | bug medium |
| 15 | бюджет таймаутов retry | `Infrastructure/DependencyInjection.cs:63` | bug medium |
| 16 | путь логов от CWD, а не ContentRoot | `Bot/Program.cs` | maintainability low |
| 17 | токен бота валидируется лениво | `Bot/Program.cs` | maintainability medium |
| 18 | rich-edit не сбрасывает клавиатуру | `Bot/Messaging/TelegramMessageSender.cs:166` | bug high |
| 19 | plain-fallback на любую ошибку (429/401/403/5xx) | `Bot/Messaging/TelegramMessageSender.cs:140,184` | bug medium |
| 20 | неразобранный срок → `DateTime.MinValue` как ключ сортировки | `Application/Todoist/Tasks/Common/TaskListRenderer.cs:358` | bug medium |
| 21 | `GetByUserIdAsync` без `Include(User)` | `Infrastructure/Persistence/Repositories/TodoistBindingRepository.cs:23` | bug medium (латентный) |

**Проверка:** `dotnet build` — 0 ошибок; `dotnet test tests/TodoistBot.UnitTests` — 391/391 пройдено. Добавлены тесты: маскирование реальных имён в политике логирования, `ToString()` у `TodoistTokenSet`/`TodoistAccessContext`.

---

## §2. Опровергнуто

**`TaskListRenderer.cs:324-325` — `DateTimeStyles.RoundtripKind` в `DateTimeOffset.TryParse` (OCR: critical, «бросает ArgumentException, обрушит `/tasks`»).**
Проверено на рантайме net10.0: `DateTimeOffset.TryParse(..., RoundtripKind, ...)` для `...Z` и `...+03:00` не бросает и парсит верно; контрольные невалидные стили (`AssumeLocal|AssumeUniversal`, undefined flag) бросают `ArgumentException` (то есть валидация стилей работает). Тест репозитория `MapAndSort_FormatsDueDates` (кейс `fixed`) проходит. **Не дефект.** (Замена на `DateTimeStyles.None` безвредна, но не обязательна.)

---

## §3. Отложено — требует решения (не менял код)

1. **`Bot/Program.cs` — ключи Data Protection хранятся без шифрования** (*security medium/high*).
   `PersistKeysToFileSystem(...)` без `ProtectKeysWith*`. На Windows применяется DPAPI, на Linux/macOS ключи лежат открытым XML; ими шифруются OAuth-токены. Устранение требует операционного решения: `ProtectKeysWithCertificate`/`ProtectKeysWithConfiguredKey` (нужен сертификат/ключ) либо вынос каталога на постоянный volume с ограниченными правами. **Не автофикс** — иначе сломается расшифровка уже сохранённых токенов.

2. **`Bot/Messaging/TelegramMessageSender.cs:114-117` — контракт ошибок транспорта** (*bug medium*).
   `TryEditTextWithKeyboardAsync` (и другие `Try*`) ловят только `ApiRequestException`, а сетевые/таймауты (`HttpRequestException`, `TaskCanceledException`) пробрасываются наружу, хотя методы объявлены возвращающими `Result`. Я ограничил fallback 400-ми кодами, но **единый контракт** (маппить транспорт в `Result.Failure` и пробрасывать только отмену) затрагивает несколько методов и вызывающий код — лучше отдельным решением.

---

## §4. Не проверялось индивидуально (claim OCR)

### Critical
- *(нет — единственный critical опровергнут, см. §2)*

### High
- *(все high из скана либо исправлены, либо опровергнуты)*

### Medium

| Файл:строка | Кат. | Суть claim |
|---|---|---|
| `Application/Commands/Start/StartMessages.cs:21` | maintainability | Описание сценария `/tasks` продублировано между `StartMessages` и `HelpMessages.BuildHelp()` — разойдутся. |
| `Application/Routing/CallbackDispatcher.cs:0` | bug | Цепочка диспетчеризации без try/catch: throw до `AnswerCallbackAsync` оставляет callback без ответа (кнопка «висит»). |
| `Application/Todoist/Authorization/TodoistTokenManager.cs:125` | bug | Пустой `RefreshToken` из ответа затирает валидный refresh token. |
| `Application/Todoist/Authorization/TodoistTokenManager.cs:128-131` | bug | `SaveChangesAsync` (concurrency/`DbUpdateException`) не обрабатывается; ротированные токены теряются. |
| `Application/Todoist/Projects/ProjectMessages.cs:57` | bug | `TruncateName` возвращает `MaxNameLength+1`; может разрезать суррогатную пару. |
| `Application/Todoist/Link/StartTodoistAuthorizationService.cs:76-82` | bug | Всегда `Result.Success()`, сбой отправки ссылки не обрабатывается (состояние уже переключено). |
| `Application/Todoist/Authorization/CompleteAuthorizationService.cs:73-77` | bug | При истёкшем state состояние диалога не сбрасывается/не уведомляет (расходится с прочими ветками). |
| `Application/Todoist/Authorization/CompleteAuthorizationService.cs:117-119` | bug | После `TryConsumeAsync` нет защиты от исключений (OCE/`SaveChanges`) — state израсходован, пользователь подвешен. |
| `Application/Todoist/Projects/ProjectListRenderer.cs:55` | bug | `ProjectCallbackData.BuildSelect` бросает `ArgumentException` на нестандартном id из API — обрушит рендер. |
| `Application/Todoist/Projects/ProjectSelectionService.cs:113-116` | bug | Для `user == null` возвращает успешный Inbox-таргет вместо `NotLinked`. |
| `Application/Todoist/Projects/ProjectSelectionService.cs:255-259` | bug | `SetSelectionAsync` возвращает id «как есть», а `GetSelectionAsync` трактует Inbox как `null` — расхождение состояний. |
| `Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs:96-97` | bug | Текст ответа callback без усечения (лимит 200) — `ApiRequestException` на длинном имени. |
| `Application/Todoist/Status/StatusMessages.cs:33-35` | bug | `DescribeAccess` разыменовывает nullable `scopes` → NRE в `/status`. |
| `Application/Todoist/Status/StatusCommandHandler.cs:97-100` | bug | Повторный 401 после `ForceRefreshAsync` не инвалидирует привязку — неконсистентное состояние. |
| `Application/Todoist/Status/StatusCommandHandler.cs:84-86` | bug | Временная ошибка продления показывает сырой текст с советом `/link` вместо `BuildUnavailable`. |
| `Application/Todoist/Tasks/Common/TaskListRefresher.cs:142-145` | bug | Ветка «проект пуст»: при сбое редактирования оставляет устаревший список с активными кнопками. |
| `Application/Todoist/Tasks/Common/TaskErrors.cs:73-74` | bug | `FromRefresh` фактически ничего не делает (нет сопоставления refresh-ошибок). |
| `Application/Todoist/Tasks/Add/AddTaskFromListService.cs:126-128` | bug | `TakeAsync` снимает add-target до подтверждённого обновления списка — при сбое цель потеряна. |
| `Application/Todoist/Tasks/Add/AddTaskFromListService.cs:82-86` | bug | `CreationUncertain`/`OperationTimeoutCode`: список не обновляется, возможен дубль при повторе. |
| `Application/Todoist/Tasks/Common/TaskListLoader.cs:75-78` | maintainability | `catch (Exception)` без логирования — причина сбоя теряется. |
| `Application/Todoist/Tasks/Common/TaskListView.cs:14-16` | maintainability | Литерал «Входящие» вместо `ProjectMessages.InboxName`. |
| `Application/Todoist/Tasks/Common/TaskListView.cs:23` | bug | `DueSortKey` — локальное `DateTime` вместо `DateTimeOffset?`; неверная сортировка по зонам. |
| `Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:144-145` | bug | Таймаут создаётся заново на каждый вызов; суммарно до `2 × OverallTimeoutSeconds`. |
| `Application/Todoist/Tasks/Add/AddCommandHandler.cs:109-111` | bug | Пост-создание (refresh + подтверждение) без защиты от исключений → возможен повтор и дубль. |
| `Application/Users/UserRegistrationService.cs:41-43` | bug | check-then-insert не атомарно (несколько инстансов) → `DbUpdateException` по уникальному индексу. |
| `Application/Todoist/Tasks/List/TasksRefreshCallbackHandler.cs:57-61` | bug | Теряется причина ошибки — всегда общий `RefreshFailed`. |
| `Application/Todoist/Tasks/List/TasksCommandHandler.cs:70` | bug | В ветке пустого списка снимок не сохраняется/не инвалидируется — `latest` указывает на старый список. |
| `Application/Todoist/Tasks/List/TasksCommandHandler.cs:74` | maintainability | Дублирование пустого состояния с `TaskListRenderer.RenderNotice`. |
| `Application/Todoist/Unlink/UnlinkCommandHandler.cs:60-61` | bug | Состояние и токен фиксируются до отправки кнопок; при сбое — «залипание» в ожидании. |
| `Bot/Endpoints/TodoistOAuthEndpoints.cs:51` | maintainability | Коды ошибок дублируются строковыми литералами вместо `TodoistErrors.*`. |
| `Bot/Endpoints/TodoistOAuthEndpoints.cs:55-57` | bug | Ветка default маскирует не перечисленные коды под 500 (напр. `todoist.unauthorized`). |
| `Bot/Logging/SensitiveDataDestructuringPolicy.cs:54` | bug | `destructureObjects: true` обходит защиту глубины Serilog — риск рекурсии/`StackOverflow` на графах. **Замечание:** в текущих сущностях цикла нет (`User` не имеет навигации на `TodoistBinding`), но при добавлении обратной навигации риск станет реальным. |
| `Application/Todoist/Unlink/UnlinkCallbackHandler.cs:48` | maintainability | Разбор callback-данных дублирует формирование; индексы `Split` захардкожены. |
| `Bot/Messaging/RichMessageHtmlBuilder.cs:34-37` | maintainability | `switch` без `default` — новый инлайн-тип молча потеряется. |
| `Domain/Abstractions/ITodoistAuthorizationRequestRepository.cs:22` | maintainability | `nowUtc` в контракте выглядит гарантией, но реализация игнорирует параметр (см. `TryConsumeAsync`). |
| `Bot/Polling/LongPollingService.cs:35-36` | bug | Нет обработки ошибок запуска `GetMe`: транзиентный сбой остановит весь хост (`StopHost`). |
| `Bot/Polling/LongPollingService.cs:43-45` | performance | `ReceiveAsync` последователен; медленный пользователь блокирует всех, нет таймаута на обработку. |
| `Domain/ValueObjects/TelegramUserId.cs:11` | bug | `From(0)/From(-1)/default` — «пустой» tenant-ключ без валидации. |
| `Domain/Results/Result.cs:9-16` | bug | Валидация `Result`/`Error` неполная (null/`Error.None` как sentinel). |
| `Infrastructure/Persistence/AppDbContextFactory.cs:12` | maintainability | Строки подключения/креды жёстко зашиты в design-time фабриках; `args` игнорируется. |
| `Infrastructure/Persistence/Migrations/20261130184825_AddTodoistOAuth.cs:96-99` | bug | `Down` не откатывает данные `State` → откат миграции ломает разбор enum. |
| `Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:50-52` | bug | `TryConsumeAsync` игнорирует `nowUtc` (TOCTOU по сроку). |
| `Infrastructure/Todoist/TodoistOAuthClient.cs:126-128` | bug | `JsonException` не обрабатывается — 200 с не-JSON телом уйдёт исключением. |
| `Infrastructure/Todoist/TodoistOAuthClient.cs:153-155` | bug | При refresh без `refresh_token` в `TodoistTokenSet.RefreshToken` попадает `""` (см. также `TodoistTokenManager:125`). |
| `Infrastructure/Todoist/TodoistApiClient.cs:400-402` | bug | Пагинация без верхней границы (только детектор повторного курсора) — возможен бесконечный цикл. |
| `Infrastructure/Todoist/TodoistApiClient.cs:232-236` | bug | Любой 400 при `projectId` → `ProjectUnavailable` (в т.ч. некорректный `content`). |
| `Infrastructure/Todoist/TodoistApiClient.cs:165-169` | bug | Для проектов используется `TaskErrors.ListUnavailable` вместо `ProjectErrors.ProjectListUnavailable`. |

### Low

| Файл:строка | Кат. | Суть claim |
|---|---|---|
| `Application/Abstractions/ITodoistTokenProtector.cs:4` | documentation | Не описан бросок `CryptographicException` при неудачной расшифровке. |
| `Application/Abstractions/ITelegramMessageSender.cs:11` | maintainability | Смешаны контракты: часть методов бросает, `Try*` возвращают `Result`. |
| `Application/Commands/Start/StartMessages.cs:12` | bug | Пустой `DisplayName` → «Аккаунт Todoist привязан: .». |
| `Application/Configuration/TaskManagementOptions.cs:11-15` | bug | `TreeIndentSize`/`MaxIndentDepth` без верхних границ (риск превышения лимита Telegram). |
| `Application/Commands/Unknown/UnknownMessageHandler.cs:45` | bug | Эхо ввода без ограничения длины (лимит 4096). |
| `Application/Routing/CommandParser.cs:27-28` | bug | Несогласованный набор пробельных символов (NBSP U+00A0 и др. не считаются разделителем). |
| `Application/Todoist/Authorization/TodoistErrors.cs:8` | maintainability | Только `UnauthorizedCode` — константа; остальные коды — литералы. |
| `Application/Todoist/Authorization/TodoistErrors.cs:60-61` | maintainability | `Unauthorized` зависит от порядка инициализации полей (`RelinkRequired` выше). |
| `Application/Todoist/Link/LinkMessages.cs:17-18` | maintainability | Неиспользуемая константа `StartFailed`. |
| `Application/Todoist/Authorization/TodoistTokenManager.cs:153-155` | bug | Инвалидация выполняется токеном вызывающего запроса — отмена маскирует исходную ошибку. |
| `Application/Todoist/Projects/ProjectCommandHandler.cs:58-66` | maintainability | Вложенные тернарники дублируют маппинг ошибок `ProjectSelectionCallbackHandler`. |
| `Application/Todoist/Projects/ProjectCommandHandler.cs:34-38` | maintainability | Код ошибки не логируется (в отличие от `TasksCommandHandler`). |
| `Application/Routing/DialogStateGuard.cs:200` | bug | При не-null команде отправляется сообщение о сбросе и `null` возвращается повторно (лишний ответ `/cancel`). |
| `Application/Routing/DialogStateGuard.cs:123-125` | bug | Неатомарный сброс: `DeleteForUserAsync` (ExecuteDelete) + отдельный `SaveChanges`. |
| `Application/Todoist/Link/StartTodoistAuthorizationService.cs:102` | bug | Разделитель учитывает только `?`, не `#`; при URL с `?` на конце получится `?&`. |
| `Application/Todoist/Link/StartTodoistAuthorizationService.cs:62` | performance | `DeleteExpiredAsync` на каждый `/link` вычитывает всю таблицу. |
| `Application/Todoist/Projects/ProjectTarget.cs:7` | maintainability | `IsInbox` дублирует вывод из `ProjectId`, без валидации. |
| `Application/Todoist/Projects/ProjectListRenderer.cs:90-93` | maintainability | Пустой `if` — мёртвый код. |
| `Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs:51-55` | bug | Ветка `td:project:close` не убирает клавиатуру (no-op). |
| `Application/Todoist/Tasks/Add/AddMessages.cs:28-29` | maintainability | Неиспользуемая перегрузка `BuildCreated(string,string?)` с жёсткими «Входящими». |
| `Application/Todoist/Tasks/Add/AddMessages.cs:19-21` | maintainability | Неиспользуемая `AddCancelledByCommand`. |
| `Application/Todoist/Status/StatusCommandHandler.cs:64-66` | maintainability | Ветки ошибок не логируются. |
| `Application/Todoist/Tasks/Common/TaskListRefresher.cs:180` | maintainability | Результат `SaveAsync` игнорируется — расхождение сообщения и снимка. |
| `Application/Todoist/Tasks/Add/AddTaskFromListService.cs:97-99` | bug | `TryDeleteMessageAsync` ловит только `ApiRequestException` (сеть/таймаут пробрасываются). |
| `Application/Todoist/Tasks/Common/TaskProjectFilter.cs:42-45` | bug | `inboxId` берётся без `Trim()` (остальные сравнения — с `Trim()`). |
| `Application/Todoist/Tasks/Add/TasksAddCallbackHandler.cs:87-88` | bug | Перезапись `user.State` в обход `DialogStateGuard` —/потеря незавершённых сценариев. |
| `Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:42` | maintainability | Дублирование проверки привязки/токена в `GetContextAsync` и `ExecuteAsync`. |
| `Application/Todoist/Tasks/Add/AddCommandHandler.cs:166` | maintainability | `MapError` дублирует `AddTaskFromListService.MapError` (~50 строк). |
| `Application/Todoist/Tasks/List/TasksMessages.cs:18` | bug | Имя проекта без `Escape`/`TruncateName` (переводы строк разорвут сообщение). |
| `Application/Todoist/Tasks/List/TasksRefreshCallbackHandler.cs:73-75` | bug | Не инвалидирует снимок/не перестраивает список при `ViewExpired`. |
| `Application/Todoist/Tasks/List/TasksCommandHandler.cs:119` | bug | Rich-вариант оставляет рабочие кнопки, а текст говорит «недоступны»; fallback без кнопок. |
| `Bot/Endpoints/TodoistOAuthEndpoints.cs:60-62` | maintainability | `catch (Exception)` перехватывает `OperationCanceledException`. |
| `Bot/Logging/SensitiveDataDestructuringPolicy.cs:41` | performance | Рефлексия/повторный `IsSensitive` в горячем пути логирования (кэш `PropertyInfo[]`). *Частично: убрал двойной вызов, кэш не добавлял.* |
| `Application/Todoist/Unlink/UnlinkCallbackHandler.cs:101` | maintainability | Захардкоженный тост «Готово.» при `revoked == false`. |
| `Application/Todoist/Unlink/UnlinkCallbackHandler.cs:84` | maintainability | Захардкоженный тост + дубль сообщения. |
| `Bot/Messaging/RichMessageHtmlBuilder.cs:92-93` | bug | `EscapeAttribute` использует `EscapeText` (подменяет `\n` на `<br>`). |
| `Domain/Abstractions/ITodoistBindingRepository.cs:16` | security | `GetByUserIdAsync(int userId)` — потенциальный IDOR при недоверенном `userId`. |
| `Bot/Polling/LongPollingService.cs:40` | performance | `AllowedUpdates = null` — лишние типы апдейтов. |
| `Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs:225-231` | bug | При сбое перестройки показывается `RefreshFailed` вместо `CompletedFallback`. |
| `Infrastructure/Caching/MemoryTaskAddTargetStore.cs:13` | maintainability | Нет TTL — запись живёт до перезапуска процесса. |
| `Domain/Results/ResultOfT.cs:18-20` | bug | Null-forgiving скрывает достижимый `null` при `Success(null!)`. |
| `Bot/Messaging/TelegramMessageSender.cs:205-207` | maintainability | `IsMessageNotModified` завязан на англ. подстроку. |
| `Infrastructure/Persistence/Configurations/TodoistAuthorizationRequestConfiguration.cs:22` | performance | `DateTimeOffset` в SQLite не фильтруется в SQL; индекс не используется. |
| `Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:18-20` | maintainability | Трекинг для read-only выборки (возможный `DbUpdateConcurrencyException`). |

---

## Как перепроверить любой пункт

1. Открыть `файл:строка` из таблицы.
2. Сверить claim с кодом; при сомнении — воспроизвести минимальным тестом/скриптом.
3. Для поведения сторонних API (Telegram, Todoist) — помнить, что claim может быть неверен (пример: §2).

Если нужно — могу взять любой из пунктов §4 и верифицировать/исправить отдельно.
