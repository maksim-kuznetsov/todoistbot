# Полный отчёт OCR: сканирование бэкенда (`src`)

- Дата: 2026-12-02
- Команда: `ocr scan --path src --audience agent -b "..."`
- OCR v1.14.4 (d4f568f7), провайдер DeepSeek, модель `deepseek-flash`, effort medium
- Сессия: `afddba0a-2de5-4c09-9784-1f4e06c9aaaa`
- Итог: 131 файл, 120 замечаний, ~12.96M токенов, 14м50с
- Тесты (`tests/`) не сканировались; `.csproj` исключены как unsupported

> Сырой вывод OCR, не изменялся. Разбор/верификация хостом — в `ocr-backend-unverified-findings.md`.

---

─── src/TodoistBot.Application/Abstractions/ITodoistTokenProtector.cs:4-4 ───
[documentation · low] Контракт абстракции не описывает поведение при повреждённых/чужих данных:
текущая реализация (`DataProtectionTodoistTokenProtector`) бросает `CryptographicException` из
`UnprotectAccess`/`UnprotectRefresh`, а не возвращает `null`. Без явного указания в XML-документации
вызывающие слои (Application) не знают, нужно ли обрабатывать исключение или проверять результат на
`null`, и любая другая реализация может повести себя иначе — это ломает подменяемость абстракции.
Стоит зафиксировать в документации методы, выбрасывающие исключение при неудачной расшифровке.

+ /// <exception cref="System.Security.Cryptography.CryptographicException">
+ /// Возникает, если защищённое значение повреждено или создано с другим purpose.
+ /// </exception>
  public interface ITodoistTokenProtector


─── src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs:11-11 ───
[maintainability · low] В порту смешаны два разных контракта ошибок:
`SendTextAsync`/`SendTextWithUrlButtonAsync`/`SendTextWithCallbackButtonsAsync`/`AnswerCallbackAsync
` при сбое транспорта выбрасывают исключение (реализация `TelegramMessageSender` не перехватывает
`ApiRequestException`), а `Try*`-методы возвращают `Result`. В интерфейсе это нигде не
зафиксировано: вызывающий код (например, обработчики апдейтов и long-polling) не понимает по
сигнатуре, нужно ли оборачивать вызов в try/catch, что легко приводит к необработанному исключению.
Стоит явно задокументировать поведение хотя бы у методов, не возвращающих `Result` (или привести все
методы к единому контракту).

+     /// <summary>
+     /// Отправить текстовое сообщение. При сбое транспорта выбрасывает исключение
+     /// (в отличие от <c>Try*</c>-методов, возвращающих <see cref="Result"/>).
+     /// </summary>
      Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken);


─── src/TodoistBot.Application/Commands/Start/StartMessages.cs:12-12 ───
[bug · low] `TodoistBinding.DisplayName` инициализируется как `string.Empty` и заполняется значением
из Todoist, которое может быть пустым. Тогда при активной привязке получится текст вида «Аккаунт
Todoist привязан: .», т.е. пользователю показывается пустое имя. Стоит подставлять осмысленный
фолбэк при пустом/пробельном DisplayName.

      public static string BuildWelcome(string displayName, TodoistBinding? binding)
+     {
+         var todoistName = string.IsNullOrWhiteSpace(binding?.DisplayName)
+             ? "аккаунт Todoist"
+             : binding.DisplayName;


─── src/TodoistBot.Application/Configuration/TaskManagementOptions.cs:11-15 ───
[bug · low] В отличие от остальных опций (PageSize, ViewLifetimeMinutes, MaxContentLength и т.д.),
для `TreeIndentSize` и `MaxIndentDepth` не заданы допустимые границы. Единственный потребитель
(`TaskListRenderer`, строки 297-298) ограничивает их только снизу (`Math.Max(0, ...)`), поэтому
ошибочная конфигурация (например, `TreeIndentSize=1000`, `MaxIndentDepth=1000`) приведёт к генерации
~1 млн неразрывных пробелов и сообщению, превышающему лимит Telegram (4096), то есть к сбою
отправки. Стоит ограничить значения разумным верхним пределом (атрибутом/валидацией) по аналогии с
другими опциями.



─── src/TodoistBot.Application/Commands/Unknown/UnknownMessages.cs:20-21 ───
[maintainability · low] Метод-обёртка ничего не добавляет и нигде не используется
(`UnknownMessageHandler` читает константу `UnknownText` напрямую). Либо удалите его, либо, если
нужна точка расширения, переиспользуйте внутри хендлера, чтобы не держать два пути получения одного
и того же текста.



─── src/TodoistBot.Application/Commands/Unknown/UnknownMessageHandler.cs:45-45 ───
[bug · low] В ответ подставляется пользовательский ввод без ограничения длины. Telegram принимает
сообщения длиной до 4096 символов, а `BuildUnknownCommand` добавляет к команде ещё и список
доступных команд. Если пользователь пришлёт длинный «командный» токен (например, `/` + ~4000
символов), итоговый текст превысит лимит, `SendTextAsync` бросит `ApiRequestException` (400 «message
is too long»), и неизвестный ввод завершится необработанной ошибкой — что нарушает FR-007 («MUST NOT
завершаться ошибкой на таком вводе»). Стоит ограничить длину эхо-команды (и/или обработать ошибку
отправки).

-             return UnknownMessages.BuildUnknownCommand(command);
+             const int maxEchoedCommandLength = 64;
+             var safeCommand = command.Length > maxEchoedCommandLength
+                 ? string.Concat(command.AsSpan(0, maxEchoedCommandLength), "…")
+                 : command;
+ 
+             return UnknownMessages.BuildUnknownCommand(safeCommand);


─── src/TodoistBot.Application/Routing/CommandParser.cs:27-28 ───
[bug · low] Несогласованный набор «пробельных» символов: `TrimStart()`/`Trim()` (без аргументов)
считают пробелом любой `char.IsWhiteSpace` (в т.ч. NBSP U+00A0, U+2007, U+3000, которые реально
встречаются при копировании текста), а разделитель команды ищется только по `" \t\r\n"`. В
результате, например, для `/add\u00A0Купить молоко` разделитель не найден, и `ExtractCommand` вернёт
`/add\u00a0купить молоко` — команда `/add` не распознается и сообщение молча игнорируется;
`ExtractArguments` в этом же случае вернёт пустую строку. Логика поиска разделителя продублирована в
обоих методах, поэтому расхождение легко внести/не заметить — стоит вынести поиск в общий helper и
искать по `char.IsWhiteSpace`.

-         var length = span.IndexOfAny(" \t\r\n".AsSpan());
+         var length = FindSeparator(span);
          var command = length < 0 ? span : span[..length];
+ 
+         // helper: первый индекс символа с char.IsWhiteSpace, иначе -1
+         static int FindSeparator(ReadOnlySpan<char> value)
+         {
+             for (var i = 0; i < value.Length; i++)
+             {
+                 if (char.IsWhiteSpace(value[i]))
+                 {
+                     return i;
+                 }
+             }
+ 
+             return -1;
+         }


─── src/TodoistBot.Application/Todoist/Authorization/TodoistErrors.cs:8-8 ───
[maintainability · low] Коды заданы по-разному: только `UnauthorizedCode` вынесен в константу,
остальные коды — строковые литералы. Потребители (например, `TodoistOAuthEndpoints` сопоставляет
`"todoist.state_invalid"`, `"todoist.exchange_failed"`, `"todoist.already_linked"`) вынуждены
дублировать литералы, что при опечатке или изменении кода даёт «молчаливое» расхождение поведения
без ошибки компиляции. Стоит завести публичные константы для всех кодов в этом же классе и
использовать их при создании `Error`.



─── src/TodoistBot.Application/Todoist/Authorization/TodoistErrors.cs:60-61 ───
[maintainability · low] `Unauthorized` зависит от порядка объявления статических полей:
инициализаторы выполняются в текстовом порядке, поэтому `RelinkRequired` обязан оставаться выше.
Если поля переупорядочить (или перенести `Unauthorized` в другой частичный класс/файл),
`RelinkRequired` будет `null` и доступ к `.Message` приведёт к
`NullReferenceException`/`TypeInitializationException` при первом обращении к типу. Надёжнее не
переиспользовать инициализируемый объект, а продублировать текст сообщения (или вынести его в
отдельную `const string`).

+     private const string RelinkRequiredMessage =
+         "Доступ к Todoist истёк. Привяжите аккаунт заново через /link.";
+ 
+     public static readonly Error RelinkRequired = new(
+         "todoist.relink_required",
+         RelinkRequiredMessage);
+ 
+     public static readonly Error Unauthorized = new(
          UnauthorizedCode,
-         RelinkRequired.Message);
+         RelinkRequiredMessage);


─── src/TodoistBot.Application/Todoist/Link/LinkMessages.cs:17-18 ───
[maintainability · low] Константа `StartFailed` нигде не используется: при ошибке старта привязки
берётся `TodoistErrors.StartFailed` (см.
`src/TodoistBot.Application/Todoist/Authorization/TodoistErrors.cs:51`). Наличие второго,
независимого текста для того же сбоя создаёт риск расхождения формулировок (пользователь увидит
разный текст в зависимости от пути обработки ошибки). Предлагаю удалить неиспользуемую константу
либо переиспользовать её из обработчика ошибок.



─── src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs:153-155 ───
[bug · low] Пометка привязки недействительной выполняется с токеном отмены вызывающего запроса. Если
операция отменяется (таймаут/остановка бота) между неудачным refresh и сохранением,
`SaveChangesAsync` бросит `OperationCanceledException`, инвалидация не сохранится, а исходная ошибка
будет замаскирована. Для очистки состояния имеет смысл использовать `CancellationToken.None` (или
отдельный токен с коротким таймаутом) и/или оборачивать сохранение в try/catch с логированием.



─── src/TodoistBot.Application/Todoist/Projects/ProjectCommandHandler.cs:58-66 ───
[maintainability · low] Вложенная цепочка тернарных операторов дублирует маппинг ошибок из
`ProjectSelectionCallbackHandler.MapError` (там тот же набор кодов). Любое добавление нового кода
ошибки придётся вносить в двух местах, и расхождения легко не заметить. Предлагаю вынести маппинг в
один общий хелпер (например, `ProjectErrors.ToUserMessage(Error)`) или заменить цепочку на
`switch`-выражение.



─── src/TodoistBot.Application/Todoist/Projects/ProjectCommandHandler.cs:34-38 ───
[maintainability · low] В ветке отказа отправляется сообщение, но код ошибки нигде не логируется (в
отличие от `TasksCommandHandler`, который пишет `ErrorCode` при неудаче). Из-за этого диагностика
сбоев `/project` (relink, rate limit, таймаут) по логам невозможна. Стоит добавить
`LogInformation`/`LogWarning` с `ErrorCode` перед возвратом.



─── src/TodoistBot.Application/Routing/DialogStateGuard.cs:200-200 ───
[bug · low] При не-null команде метод сначала отправляет пользователю сообщение о сбросе состояния,
а затем возвращает `null`, т.е. та же команда обрабатывается диспетчером повторно. Для `/cancel` это
даёт лишний ответ (у диспетчера нет обработчика `/cancel` → «команда не распознана») вдобавок к
«состояние сброшено». Кроме того, сама ветка `_` сейчас недостижима: `switch` покрывает все значения
`DialogState`, так что защитная логика содержит несогласованное поведение и не тестируется. Стоит
либо вернуть `Result.Success()` после отправки сообщения, либо не отправлять сообщение, когда
управление передаётся диспетчеру.

-         return context.Command is null ? Result.Success() : null;
+         return Result.Success();


─── src/TodoistBot.Application/Routing/DialogStateGuard.cs:123-125 ───
[bug · low] Переход состояния неатомарен: `DeleteForUserAsync` выполняется как отдельный
`ExecuteDeleteAsync` (вне `SaveChanges`), а `ResetStateAsync` затем сохраняет `User.State` отдельным
вызовом. Если второй шаг упадёт, одноразовый запрос авторизации уже удалён, а пользователь останется
в `AwaitingTodoistAuthorization` — бот будет бесконечно напоминать о завершении авторизации, а
OAuth-callback с прежним state уже не сработает. Удаление запроса и сброс состояния пользователя
следует выполнять в одной транзакции/одном сохранении (например, удалять запрос на уровне
`DbContext` и сохранять оба изменения одним `SaveChangesAsync`).



─── src/TodoistBot.Application/Todoist/Link/StartTodoistAuthorizationService.cs:102-102 ───
[bug · low] Определение разделителя учитывает только `?`, но не фрагмент `#`: если в конфигурации
`Todoist:AuthorizationUrl` задан URL с якорем (например, `.../authorize#fragment`), параметры OAuth
окажутся после `#` и уйдут в браузер как часть фрагмента — состояние/redirect_uri не доедут до
Todoist. Кроме того, при URL, уже заканчивающемся на `?`, получится `?&`. Надёжнее собирать адрес
через `UriBuilder` (или отбрасывать фрагмент) и добавлять параметры к `Query`.

-         var separator = _options.AuthorizationUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?';
+         var builder = new UriBuilder(_options.AuthorizationUrl) { Fragment = string.Empty };
+         var baseQuery = builder.Query.TrimStart('?');
+         builder.Query = baseQuery.Length == 0 ? query.ToString() : $"{baseQuery}&{query}";
+         return builder.Uri.ToString();


─── src/TodoistBot.Application/Todoist/Link/StartTodoistAuthorizationService.cs:62-62 ───
[performance · low] Очистка просроченных запросов выполняется на каждый вызов `/link`: реализация
`DeleteExpiredAsync` вычитывает в память все строки `TodoistAuthorizationRequests` (из-за
неподдерживаемого SQLite сравнения `DateTimeOffset`) и только потом удаляет просроченные. Для
пользовательской команды это лишние round-trip'ы и полный проход по таблице; такая уборка логичнее в
фоновой задаче/периодическом задании, а не в интерактивном пути.



─── src/TodoistBot.Application/Todoist/Projects/ProjectTarget.cs:7-7 ───
[maintainability · low] `IsInbox` полностью выводится из `ProjectId` (по задокументированному
инварианту `ProjectId == null ⇒ «Входящие»`), но хранится отдельным полем без проверки в
конструкторе. Позиционный record не валидирует согласованность, поэтому любой будущий вызов вида
`new ProjectTarget(projectId: null, name, IsInbox: false)` (или `IsInbox: true` с непустым
`ProjectId`) соберётся молча, и решение «отправлять `project_id`» начнёт расходиться с тем, что бот
показывает/логирует пользователю. Стоит либо сделать `IsInbox` вычисляемым свойством (`ProjectId is
null`), либо добавить guard/фабрики, чтобы не держать два источника истины.



─── src/TodoistBot.Application/Todoist/Projects/ProjectListRenderer.cs:90-93 ───
[maintainability · low] Пустой блок `if` без какого-либо кода — мёртвый код, создаёт впечатление
незавершённой логики (пустая строка в тексте перед навигацией). Лучше удалить.



─── src/TodoistBot.Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs:51-55 ───
[bug · low] Ветка `td:project:close` только отвечает на callback пустым текстом, но не убирает
inline-клавиатуру, хотя contracts/project-selection.md §3 определяет это действие как «убрать
клавиатуру; не меняет выбор». Сейчас обработка фактически no-op: после нажатия клавиатура остаётся
на месте, а пользователь не получает никакой реакции. Стоит либо реализовать удаление клавиатуры
(например, `TryEditTextWithKeyboardAsync` с пустым набором кнопок по `callback.MessageId`), либо
убрать ветку, если действие не поддерживается.



─── src/TodoistBot.Application/Todoist/Tasks/Add/AddMessages.cs:28-29 ───
[maintainability · low] Перегрузка `BuildCreated(string, string?)` нигде не вызывается (все вызовы в
`AddCommandHandler` и `AddTaskFromListService` используют 4-аргументную версию). При этом она по
умолчанию жёстко подставляет «Входящие», что при будущем переиспользовании легко приведёт к
неверному тексту подтверждения (задача создана в проекте, а сообщение говорит про «Входящие»).
Предлагаю удалить мёртвую перегрузку, чтобы не тиражировать неверное поведение.



─── src/TodoistBot.Application/Todoist/Tasks/Add/AddMessages.cs:19-21 ───
[maintainability · low] Константа `AddCancelledByCommand` не используется ни в одном месте кодовой
базы (в `DialogStateGuard` берётся только `AddCancelled`), поэтому ветка «другая команда» фактически
неотличима от обычной отмены. Либо задействовать её в обработчике смены диалога, либо удалить, чтобы
не создавать иллюзию покрытого сценария.



─── src/TodoistBot.Application/Todoist/Status/StatusCommandHandler.cs:64-66 ───
[maintainability · low] Ни одна из веток ошибок в этом обработчике не пишет в лог: неудачное
получение/продление токена и отказ Todoist никак не фиксируются (логируется только успешный путь).
Остальные обработчики (например, `TasksCommandHandler`) логируют `ErrorCode` при ошибке, из-за чего
диагностика проблем `/status` в проде затруднена. Стоит добавить `LogWarning` с
`context.TelegramUserId` и `ErrorCode` перед отправкой сообщения.



─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRefresher.cs:180-180 ───
[maintainability · low] При неудачном `SaveAsync` (или если его результат игнорируется)
отредактированное сообщение и снимок в `ITaskListViewStore` расходятся: навигация по страницам
залипает, а повторное переключение задачи уходит в no-op/идемпотентность. Нужно проверять результат
сохранения, логировать ошибку и при отказе удалять/инвалидировать снимок, чтобы следующее действие
перестроило список.



─── src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs:97-99 ───
[bug · low] `TryDeleteMessageAsync` заявлен как best-effort, но ловит только `ApiRequestException`:
сетевые ошибки/таймауты (`HttpRequestException`, `TaskCanceledException` и т.п.) пробрасываются
наружу и могут сорвать `/add` или обработку уже созданной задачи. Нужно ловить
`RequestException`/более широкие исключения (кроме отмены по внешнему токену) в самом отправителе
или на местах вызова, чтобы удаление действительно не влияло на основной сценарий.

+             try
+             {
-             await _messageSender
+                 await _messageSender
-                 .TryDeleteMessageAsync(context.TelegramUserId, (int)textMessageId, cancellationToken)
+                     .TryDeleteMessageAsync(context.TelegramUserId, (int)textMessageId, cancellationToken)
-                 .ConfigureAwait(false);
+                     .ConfigureAwait(false);
+             }
+             catch (Exception ex) when (ex is not OperationCanceledException)
+             {
+                 _logger.LogDebug(ex, "Не удалось удалить сообщение с текстом задачи TelegramUserId={TelegramUserId}", context.TelegramUserId);
+             }


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskProjectFilter.cs:42-45 ───
[bug · low] Непоследовательная нормализация id Inbox. Все остальные сравнения идут по
`Trim()`-значениям (`inboxProjectId.Trim()`, `project.Id.Trim()`, `task.ProjectId.Trim()`), а здесь
`inboxId` берётся из `project.Id` без `Trim()`. Если id проекта Inbox содержит обрамляющие пробелы,
`string.Equals(effectiveId, inboxId, Ordinal)` при явном выборе Inbox не сработает, и
`inboxEffective` окажется `false` — задачи без проекта будут отфильтрованы, а задачи Inbox попадут
лишь через ветку конкретного проекта. Нужно нормализовать значение так же, как в остальных местах.

              if (project.IsInbox && inboxId is null)
              {
-                 inboxId = project.Id;
+                 inboxId = project.Id.Trim();
              }


─── src/TodoistBot.Application/Todoist/Tasks/Add/TasksAddCallbackHandler.cs:87-88 ───
[bug · low] Обработчик безусловно перезаписывает `user.State`, а callback-ветка
(`UpdateRouter.RouteCallbackAsync` → `CallbackDispatcher`) не проходит через `DialogStateGuard`,
который единственный отвечает за корректный выход из ожидающих состояний. Если пользователь в этот
момент находится в `AwaitingUnlinkConfirmation` (висит подтверждение отвязки) или
`AwaitingTodoistAuthorization` (выдан OAuth-URL), состояние молча подменяется на `AwaitingTaskText`:
- одноразовые данные предыдущего сценария остаются в БД до истечения
(`UnlinkRequestTokenHash`/`UnlinkRequestExpiresAtUtc`, pending-запрос авторизации), а ранее
показанные кнопки/ссылка становятся «протухшими» (`UnlinkMessages.StaleButton`);
- при завершении OAuth в браузере `CompleteAuthorizationService` выставит `State = None`, и только
что активированный режим добавления будет потерян, а набранный текст задачи уйдёт в обычный
диспетчер.

Стоит либо ограничить обработку состояниями `None`/`AwaitingTaskText`, либо явно очищать данные
предыдущего незавершённого сценария (pending-запрос авторизации,
`UnlinkRequestTokenHash`/`ExpiresAtUtc` через привязку) перед сменой состояния.



─── src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:42-42 ───
[maintainability · low] Проверка привязки (null / `TodoistBindingStatus.Invalid`) и получение токена
полностью дублируются в `GetContextAsync` и `ExecuteAsync`. Любое изменение правил доступа (новые
статусы, дополнительная валидация) придётся синхронно вносить в двух местах, и рассинхронизация
приведёт к разному поведению сценариев. Стоит вынести общую часть в приватный `ResolveContextAsync`.



─── src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs:166-166 ───
[maintainability · low] `MapError` полностью дублирует такой же метод в
`AddTaskFromListService.MapError` (~50 строк) и частично `TaskErrors.ToUserMessage`. Любое новое
ожидаемое сообщение об ошибке придётся добавлять в двух местах, и они легко разъедутся (например,
`/add из списка` и `/add` начнут показывать разные тексты). Имеет смысл вынести общий маппинг в
`TaskErrors`/хелпер и переиспользовать из обоих срезов.



─── src/TodoistBot.Application/Todoist/Tasks/List/TasksMessages.cs:18-18 ───
[bug · low] Имя проекта из Todoist вставляется в текст без обработки, хотя в остальном коде для
этого есть ProjectMessages.Escape (удаляет переводы строк) и ProjectMessages.TruncateName
(ограничивает длину, как в TaskListRenderer с лимитом 80). Название с «\n»/«\r» разорвёт сообщение и
может имитировать строку команды. Стоит прогнать name через ProjectMessages.Escape (и усечение),
чтобы форматирование и лимиты совпадали с остальными сообщениями сценария.



─── src/TodoistBot.Application/Todoist/Tasks/List/TasksRefreshCallbackHandler.cs:73-75 ───
[bug · low] При `TaskErrors.ViewExpired`/несовпадении `TodoistAccountId` после перепривязки
обработчик только отвечает «Список устарел», но не удаляет устаревший снимок и не перестраивает
список. В итоге повторные клики по кнопкам сообщения снова и снова получают ту же ошибку. Нужно
инвалидировать/удалять снимок и/или вызывать `_refresher.RebuildAsync`, как в аналогичной ветке
`TasksPageCallbackHandler`.



─── src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs:119-119 ───
[bug · low] `rendered.Message.Paragraphs` содержит inline-действия (`TelegramRichAction` с
callback-данными `done`/`reopen`), которые маппятся в кликабельные `<tg-button
type="callback_data">`. Поэтому в rich-варианте кнопки-чекбоксы остаются рабочими, хотя текст
утверждает «кнопки временно недоступны», а fallback отправляется вовсе без кнопок — rich и fallback
расходятся по поведению. Нужно либо вычищать inline-действия из абзацев (оставляя только текст),
либо убрать из текста утверждение о недоступности кнопок.



─── src/TodoistBot.Bot/Endpoints/TodoistOAuthEndpoints.cs:60-62 ───
[maintainability · low] `catch (Exception)` перехватывает и `OperationCanceledException`: при
отключении клиента/таймауте `cancellationToken` отмена из `CompleteAsync` будет залогирована как
ошибка («Ошибка обработки OAuth callback») и приведёт к попытке записать страницу в уже закрытый
ответ. Отмену стоит обрабатывать отдельно и не логировать как сбой (либо проверять
`cancellationToken.IsCancellationRequested` / `exception is OperationCanceledException`).

+         catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
+         {
+             return Results.Empty;
+         }
          catch (Exception exception)
          {
              loggerFactory


─── src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs:41-41 ───
[performance · low] Политика вызывается Serilog для каждого деструктурируемого объекта, а
`type.GetProperties(...)` — рефлексия с аллокацией массива на каждый вызов; вдобавок `IsSensitive`
вычисляется для каждого свойства дважды (в `Any` и в `Select`), а массив перебирается несколькими
проходами. Учитывая, что это горячий путь логирования, имеет смысл кэшировать `PropertyInfo[]` (и
признак наличия чувствительных свойств) в `ConcurrentDictionary<Type, ...>` и заполнять
`StructureValue` одним проходом.



─── src/TodoistBot.Application/Todoist/Unlink/UnlinkCallbackHandler.cs:101-101 ───
[maintainability · low] Захардкоженный текст тоста не согласован с остальными сообщениями сценария
(все тексты живут в `UnlinkMessages`), и он всегда говорит «Готово.», даже когда `revoked == false`
(то есть отзыв доступа не удался и следом придёт `TodoistErrors.RevokeFailed.Message`). Пользователь
получает противоречивую обратную связь. Стоит вынести текст в `UnlinkMessages` и выбирать его по
фактическому результату.

-         await AnswerAsync(callback, "Готово.", cancellationToken).ConfigureAwait(false);
+         await AnswerAsync(
+                 callback,
+                 revoked ? UnlinkMessages.Done : TodoistErrors.RevokeFailed.Message,
+                 cancellationToken)
+             .ConfigureAwait(false);


─── src/TodoistBot.Application/Todoist/Unlink/UnlinkCallbackHandler.cs:84-84 ───
[maintainability · low] Текст ответа на callback снова захардкожен (`"Отвязка отменена."`), причём
следом пользователю отправляется отдельное сообщение `UnlinkMessages.Cancelled` с почти тем же
текстом — пользователь получает два дублирующих уведомления, а формулировка не централизована. Лучше
использовать константу из `UnlinkMessages` (например, короткий вариант для тоста) и не дублировать
сообщение.

-             await AnswerAsync(callback, "Отвязка отменена.", cancellationToken).ConfigureAwait(false);
+             await AnswerAsync(callback, UnlinkMessages.CancelledToast, cancellationToken).ConfigureAwait(false);


─── src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs:92-93 ───
[bug · low] `EscapeAttribute` переиспользует текстовое экранирование, а `EscapeText` заодно
подменяет `\n` на `<br>`. Для значения атрибута это неверно: callback-данные с переводом строки
превратятся в литерал `<br>` (при этом `<` в этом литерале уже не экранируется), т.е. значение
атрибута будет искажено. Для атрибутов нужно применять отдельный набор замен без преобразования
переводов строк.

      private static string EscapeAttribute(string text)
-         => EscapeText(text).Replace("\"", "&quot;", StringComparison.Ordinal);
+         => text
+             .Replace("&", "&amp;", StringComparison.Ordinal)
+             .Replace("<", "&lt;", StringComparison.Ordinal)
+             .Replace(">", "&gt;", StringComparison.Ordinal)
+             .Replace("\"", "&quot;", StringComparison.Ordinal);


─── src/TodoistBot.Domain/Abstractions/ITodoistBindingRepository.cs:16-16 ───
[security · low] Контракт интерфейса декларирует, что пользовательские выборки ограничены
`TelegramUserId` (принцип II), но `GetByUserIdAsync(int userId, ...)` позволяет получить чужую
привязку по произвольному внутреннему идентификатору — это фактический обход ограничения (риск
IDOR), если вызывающий код получит `userId` не из доверенного источника (например, из
callback-данных). Стоит явно зафиксировать в XML-doc, что метод допустим только для внутренних
сценариев (callback/OAuth), где `userId` берётся из доверенного состояния, а не из пользовательского
ввода, либо заменить внутренний id на пару (TelegramUserId, userId).



─── src/TodoistBot.Bot/Program.cs:0-0 ───
[maintainability · low] Относительный путь `logs/` разрешается от текущего рабочего каталога
процесса, а не от `ContentRootPath`, поэтому при запуске из другого каталога (systemd, docker с иным
WORKDIR, `dotnet run` из solution-корня) файлы логов окажутся не там, где ожидается, и могут быть
недоступны для записи. Надёжнее строить путь от `builder.Environment.ContentRootPath` (или читать
его из конфигурации, как это сделано для ключей Data Protection).



─── src/TodoistBot.Bot/Polling/LongPollingService.cs:40-40 ───
[performance · low] `AllowedUpdates = null` означает «все типы обновлений»: бот будет получать и
`inline_query`, `channel_post`, `edited_message`, `chat_member` и т.п., которые здесь всё равно
отбрасываются в `default`-ветке. Это лишний трафик и шум в логах на каждом апдейте; достаточно
запросить только реально обрабатываемые типы: `[UpdateType.Message, UpdateType.CallbackQuery]`.

-             AllowedUpdates = null, // все типы обновлений
+             AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery],


─── src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs:225-231 ───
[bug · low] При успешном действии и неудачной перестройке пользователю показывается
`TasksMessages.RefreshFailed` («Не удалось обновить список…») — факт того, что задача всё-таки
завершена/возвращена, теряется, а на экране остаётся старая строка списка. Для этого случая логичнее
подтверждать действие через `CompleteTaskMessages.CompletedFallback`/`ReopenFallback` (именно они
говорят «…Откройте /tasks, чтобы обновить список»), а ошибку перестройки дополнительно логировать.

+         if (rebuilt.IsFailure)
+         {
+             _logger.LogWarning(
+                 "Не удалось перестроить список TelegramUserId={TelegramUserId} MessageId={MessageId}",
+                 profile.TelegramUserId,
+                 messageId);
+         }
+ 
          await AnswerAsync(
                  callback,
                  rebuilt.IsSuccess
                      ? (targetCompleted ? CompleteTaskMessages.Completed : CompleteTaskMessages.Reopened)
-                     : TasksMessages.RefreshFailed,
+                     : (targetCompleted ? CompleteTaskMessages.CompletedFallback : CompleteTaskMessages.ReopenFallback),
                  cancellationToken)
              .ConfigureAwait(false);


─── src/TodoistBot.Infrastructure/Caching/MemoryTaskAddTargetStore.cs:13-13 ───
[maintainability · low] Словарь не имеет TTL и очищается только при `TakeAsync`/`ClearAsync`. Если
пользователь нажал «➕ Добавить», но так и не отправил текст и не отменил диалог, запись остаётся
навсегда (singleton на весь процесс). Это расходится с соседним `MemoryTaskListViewStore`, который
использует `IMemoryCache` с `AbsoluteExpirationRelativeToNow =
TaskManagementOptions.ViewLifetimeMinutes` и `TimeProvider`: target может пережить снимок списка, на
который указывает. Предлагаю ограничить время жизни записи тем же лимитом (через `IMemoryCache` или
`TimeProvider` + метка времени), чтобы unbounded-рост и устаревшие target'ы были исключены.



─── src/TodoistBot.Domain/Results/ResultOfT.cs:18-20 ───
[bug · low] Null-forgiving `!` скрывает реально достижимый `null`: конструктор не проверяет, что при
`isSuccess == true` значение не `null`, поэтому `Result<string>.Success(null!)` (или передача
`default!`) даст success-результат, у которого `Value` вернёт `null`, хотя API объявлено как
non-nullable `TValue`. Ошибка проявится позже как NRE у потребителя, а не в точке создания
сломанного результата. Лучше валидировать значение в конструкторе (либо явно предусмотреть сценарий
«успех с null» через `[MaybeNull]`/`TryGetValue`).

+     internal Result(TValue? value, bool isSuccess, Error error)
+         : base(isSuccess, error)
+     {
+         if (isSuccess && value is null)
+         {
+             throw new InvalidOperationException("Успешный результат должен содержать значение.");
+         }
+ 
+         _value = value;
+     }
+ 
      public TValue Value => IsSuccess
          ? _value!
          : throw new InvalidOperationException("Значение недоступно для неуспешного результата.");


─── src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs:41-44 ───
[bug · low] При промахе кэша запись в `_latestMessageByUser` не удаляется. Кэш может потерять запись
не только из-за `AbsoluteExpirationRelativeToNow`, но и из-за вытеснения по памяти, а также из-за
собственного `_cache.Remove(key)` в этой же ветке — во всех этих случаях индекс продолжает указывать
на несуществующий MessageId. Так как стор зарегистрирован как Singleton, а индекс очищается только в
ветке «просрочено» и в `RemoveAsync`, «мёртвые» записи накапливаются на всё время жизни процесса.
Логичнее убирать индекс и здесь (или через `RegisterPostEvictionCallback`, чтобы он чистился при
любом удалении записи из кэша).

          if (!_cache.TryGetValue(key, out TaskListView? view) || view is null)
          {
+             _latestMessageByUser.TryRemove(new KeyValuePair<long, long>(telegramUserId.Value, messageId));
              return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
          }


─── src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs:73-80 ───
[bug · low] Порядок операций создаёт окно гонки: индекс «последнего сообщения» обновляется до того,
как снимок попал в кэш. Параллельный вызов `GetLatestAsync` в этом окне прочитает новый `MessageId`,
не найдёт его в кэше и вернёт `ViewExpired`, хотя у пользователя открыт предыдущий валидный список.
Кроме того, если `_cache.Set` бросит исключение (например, при проблемах с памятью), индекс навсегда
останется указывать на отсутствующий снимок. Стоит сначала записать снимок в кэш, а затем обновлять
индекс.

-         _latestMessageByUser[view.OwnerTelegramUserId] = view.MessageId;
          _cache.Set(
              key,
              view,
              new MemoryCacheEntryOptions
              {
                  AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_options.ViewLifetimeMinutes),
              });
+ 
+         _latestMessageByUser[view.OwnerTelegramUserId] = view.MessageId;


─── src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs:205-207 ───
[maintainability · low] Определение «message is not modified» завязано на английскую подстроку в
`Message`. Telegram может изменить формулировку/локализовать описание, и тогда ожидаемое «не
изменилось» будет считаться реальной ошибкой: в `TryEditRichMessageAsync` это вызовет лишний
fallback-edit (и потенциально лишний API-запрос), а в `TryEditTextWithKeyboardAsync` —
`Result.Failure` вместо успеха. Стоит вынести проверку в одно место с более устойчивым критерием
(код 400 + известные варианты описания) и покрыть тестом.



─── src/TodoistBot.Infrastructure/Persistence/Configurations/TodoistAuthorizationRequestConfiguration.cs:22-22 ───
[performance · low] Работа со сроком годности `ExpiresAtUtc` не использует БД: `DateTimeOffset` в
SQLite не транслируется в SQL-сравнение, поэтому `DeleteExpiredAsync` выгружает в память все строки
таблицы (`Id`, `ExpiresAtUtc`) и фильтрует их в LINQ-to-Objects — на каждый вызов `/link`,
превращаясь для Postgres-профиля в полный скан таблицы в приложение; индекс
`IX_TodoistAuthorizationRequests_ExpiresAtUtc` при этом не используется ни одним запросом (остальные
идут по другим индексам), но добавляет стоимость вставки/обновления. Дополнительно
`expiredIds.Contains(...)` формирует `IN (...)` со списком всех идентификаторов: при большом
количестве просроченных строк можно упереться в лимит параметров SQLite и получить раздутый
SQL-план. Стоит хранить срок в сравнимом в БД виде (value converter `DateTimeOffset` → UTC
ticks/`DateTime` или `long` Unix time), чтобы фильтр транслировался в SQL и индекс реально
использовался, либо батчить удаление (`Take(N)` + `ExecuteDeleteAsync` в цикле); иначе индекс лучше
убрать.



─── src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:18-20 ───
[maintainability · low] Запрос выполняется с трекингом, хотя результат используется только для
чтения. Так как далее в том же scoped `AppDbContext` вызываются
`ExecuteDeleteAsync`/`ExecuteDelete`, сущности `TodoistAuthorizationRequest` (и `User`) остаются в
change tracker как `Unchanged`, хотя строки в БД уже удалены. Любая последующая модификация такой
«фантомной» сущности приведёт к `UPDATE` с 0 затронутых строк и `DbUpdateConcurrencyException`. Для
read-only выборки безопаснее `.AsNoTracking()`.



─── src/TodoistBot.Application/Commands/Start/StartMessages.cs:21-21 ───
[maintainability · medium] Описание сценария /tasks (порядок сортировки, подзадачи, чекбоксы,
пагинация, кнопки «🔄 Обновить»/«➕ Добавить», /cancel) полностью продублировано строками в
`HelpMessages.BuildHelp()`. Два независимых источника одной и той же пользовательской инструкции
почти неизбежно разойдутся при следующем изменении поведения /tasks, и пользователь получит
противоречивую справку. Лучше вынести общий фрагмент (например, в константу/метод, переиспользуемый
HelpMessages) или в приветствии сослаться на /help вместо копирования текста.



─── src/TodoistBot.Application/Commands/Unknown/UnknownMessages.cs:7-7 ───
[bug · medium] Списки доступных команд захардкожены и уже расходятся: в `UnknownMessages`
отсутствует `/project`; в `CommandDispatcher` остались только `/start, /help` (ветка недостижима,
так как `UnknownMessageHandler.CanHandle` всегда возвращает `true`); в
`CallbackDispatcher.FallbackText` список дублирует `UnknownMessages`, но содержит `/project`. При
добавлении/переименовании команды копии неизбежно рассинхронизируются, и пользователь получит
неверную подсказку. Стоит собирать текст из общего источника
(`BotCommands`/`UnknownMessages.AvailableCommands`) и заменить литерал «Кнопка не поддерживается.»
общей константой.

-         "/start, /help, /add, /tasks, /link, /status, /unlink, /cancel";
+         "/start, /help, /add, /project, /tasks, /link, /status, /unlink, /cancel";


─── src/TodoistBot.Application/Configuration/TodoistOptions.cs:41-41 ───
[bug · medium] Атрибуты DataAnnotations в этом классе фактически не работают: в
`src/TodoistBot.Bot/Program.cs` опции регистрируются через
`AddOptions<TodoistOptions>().Bind(...).Validate(...)` без `.ValidateDataAnnotations()`, поэтому
`[Required]`, `[Url]` и `[Range]` никогда не вычисляются. При этом реальные проверки в Program.cs
расходятся с декларациями здесь: `PendingLinkLifetimeMinutes`/`UnlinkConfirmationLifetimeMinutes`
там проверяются как `> 0`, а не `1..1440`, а для `RefreshSkewSeconds` проверки нет вообще. Как
результат значение из конфигурации (env/User Secrets) вроде `Todoist:RefreshSkewSeconds=-100000`
пройдёт валидацию на старте, и в `TodoistTokenManager`
(`AccessTokenExpiresAtUtc.AddSeconds(-_options.RefreshSkewSeconds)`) граница истечения токена
сместится, что приведёт к работе с просроченным токеном; большое положительное значение вызовет
постоянный refresh на каждом запросе. Предлагаю либо включить `ValidateDataAnnotations()` +
`ValidateOnStart()`, либо добавить явную проверку `RefreshSkewSeconds` в Program.cs.



─── src/TodoistBot.Application/Routing/CallbackDispatcher.cs:0-0 ───
[bug · medium] Цепочка диспетчеризации не защищена обработкой исключений. Любой throw внутри
`HandleAsync` (сбой БД/EF Core, HttpClient/таймаут, сетевой сбой в `ITelegramMessageSender`,
неожиданный `OperationCanceledException`) прерывает метод до вызова `AnswerCallbackAsync`, поэтому
callback-запрос остаётся неотвеченным: у пользователя кнопка «висит» в состоянии загрузки до
таймаута, а ошибка всплывает только в общем catch `LongPollingService`. Стоит обернуть вызовы
обработчиков в try/catch и в catch гарантированно отвечать на callback (`AnswerCallbackAsync` с
общим сообщением об ошибке) и возвращать `Result.Failure`, логируя ошибку с кодом callback-типа.



─── src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs:125-125 ───
[bug · medium] `TodoistTokenSet.RefreshToken` может быть пустой строкой (клиент подставляет
`payload.RefreshToken ?? string.Empty`, если сервер не выдал новый refresh token, что разрешено RFC
6749 §6). Здесь валидный refresh token затирается зашифрованной пустой строкой, после чего проверка
`IsNullOrWhiteSpace(binding.RefreshTokenProtected)` уже не сработает, при следующем продлении в
Todoist уйдёт пустой refresh token и привязка станет недействительной. Стоит обновлять refresh token
только если он непустой (как это сделано в `CompleteAuthorizationService`).

+         if (!string.IsNullOrWhiteSpace(refreshed.Value.RefreshToken))
+         {
-         binding.RefreshTokenProtected = _tokenProtector.ProtectRefresh(refreshed.Value.RefreshToken);
+             binding.RefreshTokenProtected = _tokenProtector.ProtectRefresh(refreshed.Value.RefreshToken);
+         }


─── src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs:128-131 ───
[bug · medium] `SaveChangesAsync` может бросить `DbUpdateConcurrencyException`
(`TodoistBinding.Version` сконфигурирован как concurrency token), а также `DbUpdateException`, но
метод по контракту возвращает `Result` и не ловит эти исключения — они улетят в обработчики
команд/апдейтов. Дополнительно при таком сбое уже ротированные токены теряются: в БД остаётся старый
refresh token, который Todoist уже инвалидировал, то есть привязка ломается при том, что в памяти
она помечена обновлённой. Стоит обработать исключение сохранения и вернуть `Result.Failure` (при
concurrency-конфликте — перечитать привязку или пометить её недействительной), а не оставлять
сущность в рассинхронизированном состоянии.



─── src/TodoistBot.Application/Todoist/Projects/ProjectMessages.cs:57-57 ───
[bug · medium] `TruncateName` возвращает строку длиной до `MaxNameLength + 1` символов, т.е.
нарушает собственный лимит `MaxNameLength` (и `MaxNameLength = 64`, вероятно, выбран как лимит
текста кнопки Telegram). Вызывающий код (`ProjectListRenderer`) добавляет к названию префикс `"✓ "`,
поэтому текст кнопки может достичь 67 символов и Telegram отклонит отправку всего сообщения.
Дополнительно `trimmed[..MaxNameLength]` может разрезать суррогатную пару (эмодзи в названии проекта
Todoist), получив некорректную строку. Стоит резервировать место под «…» и не разрывать суррогатную
пару.

-         return trimmed[..MaxNameLength] + "…";
+         // Оставляем место под «…», чтобы уложиться в MaxNameLength, и не разрываем суррогатную пару
+         var cut = MaxNameLength - 1;
+         if (cut > 0 && char.IsHighSurrogate(trimmed[cut - 1]))
+         {
+             cut--;
+         }
+ 
+         return trimmed[..cut] + "…";


─── src/TodoistBot.Application/Routing/DialogStateGuard.cs:24-26 ───
[bug · medium] Список `KnownCommands` не содержит `BotCommands.Project`, хотя `/project` —
полноценная команда (`ProjectCommandHandler` регистрируется в `CommandDispatcher`, спека 004 ожидает
для неё `NotLinked` при `AwaitingTodoistAuthorization`). Из-за этого в состояниях
`AwaitingTodoistAuthorization`/`AwaitingUnlinkConfirmation` команда `/project` не сбрасывает
ожидание и не передаётся диспетчеру, а пользователь получает только напоминание — поведение
расходится с остальными командами. Лучше добавить `/project` (и в дальнейшем держать список в
синхронизации с `BotCommands`).

          BotCommands.Add,
          BotCommands.Tasks,
+         BotCommands.Project,
      };


─── src/TodoistBot.Application/Todoist/Link/StartTodoistAuthorizationService.cs:76-82 ───
[bug · medium] Метод всегда возвращает `Result.Success()` и не обрабатывает сбой отправки сообщения
(метод `SendTextWithUrlButtonAsync` бросает исключение при ошибке транспорта). К этому моменту
состояние пользователя уже переключено в `AwaitingTodoistAuthorization` и pending-запрос сохранён, а
ссылка до пользователя не дошла: он попадает в ветку `HandleAuthorizationAsync` и получает только
напоминания «ожидается авторизация», без возможности закрыть сценарий кроме `/link`. При этом
заготовленные `TodoistErrors.StartFailed` / `LinkMessages.StartFailed` нигде не используются — ветка
неудачи, похоже, просто не реализована. Стоит обернуть отправку в try/catch, откатить
состояние/удалить запрос и вернуть `Result.Failure(TodoistErrors.StartFailed)`.

+         try
+         {
-         await _messageSender
+             await _messageSender
-             .SendTextWithUrlButtonAsync(
+                 .SendTextWithUrlButtonAsync(
-                 context.TelegramUserId,
+                     context.TelegramUserId,
-                 LinkMessages.BuildPrompt(_options.PendingLinkLifetimeMinutes),
+                     LinkMessages.BuildPrompt(_options.PendingLinkLifetimeMinutes),
-                 LinkMessages.ButtonText,
+                     LinkMessages.ButtonText,
-                 authorizationUrl,
+                     authorizationUrl,
-                 cancellationToken)
+                     cancellationToken)
+                 .ConfigureAwait(false);
+         }
+         catch (Exception exception)
+         {
+             context.User.State = DialogState.None;
+             await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
+             await _requestRepository.DeleteForUserAsync(context.User.Id, cancellationToken).ConfigureAwait(false);
+             _logger.LogWarning(exception, "Не удалось отправить ссылку привязки Todoist TelegramUserId={TelegramUserId}", context.TelegramUserId);
+             return Result.Failure(TodoistErrors.StartFailed);
+         }


─── src/TodoistBot.Application/Todoist/Authorization/CompleteAuthorizationService.cs:73-77 ───
[bug · medium] При истечении state пользователь остаётся в DialogState.AwaitingTodoistAuthorization:
запрос удаляется, но состояние диалога не сбрасывается и уведомление не отправляется. Остальные
ветки отказа (`error`, отсутствующий `code`, ошибки обмена/профиля) вызывают ResetStateAsync +
NotifyAsync, поэтому эта ветка ведёт себя несогласованно — бот продолжит отвечать напоминанием об
авторизации на любые сообщения, пока пользователь не введёт /cancel или /link. Кроме того, сброс
состояния выполняется вне блокировки пользователя (AcquireAsync ниже), т.е. может быть затёрт
параллельным обновлением. Рекомендую перенести проверку ExpiresAtUtc ниже `AcquireAsync` и выполнить
ResetStateAsync + NotifyAsync.

          if (pending.ExpiresAtUtc <= now)
          {
              await _requestRepository.DeleteExpiredAsync(now, cancellationToken).ConfigureAwait(false);
+             await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
+             await NotifyAsync(
+                     TelegramUserId.From(pending.User.TelegramUserId),
+                     TodoistErrors.StateInvalid.Message,
+                     cancellationToken)
+                 .ConfigureAwait(false);
              return Result.Failure(TodoistErrors.StateInvalid);
          }


─── src/TodoistBot.Application/Todoist/Authorization/CompleteAuthorizationService.cs:117-119 ───
[bug · medium] После успешного TryConsumeAsync весь дальнейший код не защищён от исключений.
Исключение (OperationCanceledException при обрыве запроса браузером — токен передаётся из
HTTP-запроса; сбой ProtectAccessAccess / SaveChangesAsync) приведёт к тому, что state уже
израсходован, DialogState останется AwaitingTodoistAuthorization, уведомление не будет отправлено, а
исключение уйдёт в endpoint колбэка (500). Повторный колбэк уже не сработает (state потреблён), и
пользователь останется в подвешенном состоянии. Стоит обернуть обмен кода, получение профиля и
сохранение привязки в try/catch (с ResetStateAsync + NotifyAsync + логом и возвратом
Result.Failure), а операцию сохранения выполнять с не отменяемым по RequestAborted токеном, чтобы
обрыв HTTP-соединения не оставлял частично выполненную привязку.



─── src/TodoistBot.Application/Todoist/Projects/ProjectListRenderer.cs:55-55 ───
[bug · medium] `ProjectCallbackData.BuildSelect` бросает `ArgumentException`, если id не проходит
`IsValidProjectId` (непустой, ≤40, только ASCII буквы/цифры/`_`/`-`). Id приходит из внешнего API
без валидации (`TodoistApiClient` маппит `dto.Id` как есть), поэтому один «нестандартный» проект
обрушит весь рендер: исключение улетит из `Render`, и обработчики `/project` и пагинации вернут
пользователю ошибку вместо списка. Нужно отфильтровать/пропустить такие проекты до сборки callback.

+                 if (!ProjectCallbackData.IsValidProjectId(project.Id))
+                 {
+                     continue;
+                 }
+ 
                  callback = ProjectCallbackData.BuildSelect(project.Id);


─── src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs:113-116 ───
[bug · medium] Для отсутствующей записи `User` (user == null) `selectedId` становится null, и метод
возвращает успешный Inbox-таргет. Это расходится с остальными методами сервиса (`ResetProjectAsync`,
`SaveSelectionAsync`, `GetSelectionAsync` через `TodoistTaskAccess`), которые в такой ситуации
возвращают `TodoistErrors.NotLinked`. Из-за этого вызывающий код (`AddCommandHandler`,
`AddTaskFromListService`) продолжает сценарий создания задачи и получает ошибку только позже, на
обращении к Todoist; при этом для непривязанного пользователя сообщение/ветка обработки будут
другими. Стоит явно проверять отсутствие пользователя и возвращать `NotLinked`.

-         var selectedId = Normalize(user?.SelectedProjectId);
+         if (user is null)
+         {
+             return Result.Failure<ProjectTarget>(TodoistErrors.NotLinked);
+         }
+ 
+         var selectedId = Normalize(user.SelectedProjectId);
  
          // Без выбора / «Входящие»: Inbox, не требуем GET /projects; FR-010. project_id не отправляется.
          if (selectedId is null)


─── src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs:255-259 ───
[bug · medium] Метод возвращает сохранённый id «как есть», тогда как `GetSelectionAsync` и
`ResolveTargetForCreateAsync` трактуют явно сохранённый id Inbox как отсутствие выбора
(`SelectedProjectId = null`, `project_id` не отправляется). В результате разные потребители
(`TaskListLoader`, `ProjectCommandHandler`, `ProjectSelectionCallbackHandler`) видят разные
состояния выбора для одного и того же пользователя: один считает проект выбранным, другой — что
выбраны «Входящие». Нужно либо нормализовать id Inbox в `null` и здесь (по актуальному списку
проектов), либо гарантировать, что Inbox никогда не пишется в `SelectedProjectId`, и убрать
расхождение.



─── src/TodoistBot.Application/Todoist/Projects/ProjectSelectionCallbackHandler.cs:96-97 ───
[bug · medium] Текст ответа на callback (`answerCallbackQuery`) формируется из
`ProjectMessages.SelectedConfirmation(name)` без усечения имени проекта. Лимит Telegram на текст
ответа callback — 200 символов (это же зафиксировано в contracts/project-selection.md §6 «ответ
callback ≤200»), при этом имя проекта приходит из Todoist и в этом месте не нормализуется
(`ProjectMessages.TruncateName`/`MaxNameLength` используются только для подписей кнопок). При
длинном имени `AnswerCallbackAsync` бросит `ApiRequestException`, и, поскольку состояние уже
изменено, пользователь останется без подтверждения-тоста. Стоит ограничить текст ответа, оставив
полное подтверждение только в сообщении.

-             await AnswerAsync(callback, confirmation, cancellationToken).ConfigureAwait(false);
+             var answerText = confirmation.Length > 200 ? confirmation[..199] + "…" : confirmation;
+             await AnswerAsync(callback, answerText, cancellationToken).ConfigureAwait(false);
              await _messageSender.SendTextAsync(userId, confirmation, cancellationToken).ConfigureAwait(false);


─── src/TodoistBot.Application/Todoist/Status/StatusMessages.cs:33-35 ───
[bug · medium] `DescribeAccess` разыменовывает `scopes` без проверки на null, хотя источник значения
может быть null: `TodoistOAuthClient` объявляет `string? Scope`, и это значение без coalesce
присваивается в `TodoistBinding.GrantedScopes` (`CompleteAuthorizationService.cs:179`,
`TodoistTokenManager.cs:127`). Если Todoist не вернул `scope` (типично для refresh-ответа), в БД
попадёт null (nullable-warning при этом может быть подавлен), и `/status` упадёт с
NullReferenceException вместо ответа пользователю. Стоит принимать `string?` и обрабатывать пустое
значение.

-     private static string DescribeAccess(string scopes)
+     private static string DescribeAccess(string? scopes)
+     {
+         if (string.IsNullOrWhiteSpace(scopes))
-     {
+         {
+             return "ограниченный доступ";
+         }
+ 
          if (scopes.Contains("data:read_write", StringComparison.OrdinalIgnoreCase)


─── src/TodoistBot.Application/Todoist/Status/StatusCommandHandler.cs:97-100 ───
[bug · medium] После успешного `ForceRefreshAsync` повторный `401` от Todoist означает, что даже
свежевыданный токен не принимается, т.е. доступ не может быть продлён автоматически (сценарий 3
спеки). Сейчас в этом случае пользователю уходит текст ошибки, но привязка остаётся `Active`,
`LastValidatedAtUtc` не обновляется, и в БД сохраняется неконсистентное состояние — каждый следующий
`/status` будет снова делать лишний refresh-цикл. Предлагаю явно помечать привязку недействительной
через `_tokenManager.InvalidateAsync` и отдавать `StatusMessages.Invalid`.

+         if (account.IsFailure && account.Error.Code == TodoistErrors.UnauthorizedCode)
+         {
+             await _tokenManager.InvalidateAsync(context.TelegramUserId, cancellationToken).ConfigureAwait(false);
+             await SendAsync(context, StatusMessages.Invalid, cancellationToken).ConfigureAwait(false);
+             return Result.Success();
+         }
+ 
          if (account.IsFailure)
          {
              if (account.Error.Code == TodoistErrors.StatusUnavailable.Code
                  || account.Error.Code == TodoistErrors.RateLimited.Code)


─── src/TodoistBot.Application/Todoist/Status/StatusCommandHandler.cs:84-86 ───
[bug · medium] При неудачном продлении доступа из-за временной проблемы (таймаут/5xx →
`Unavailable`, `RateLimited`) пользователю отправляется сырой текст ошибки, который предлагает
`/link`, хотя привязка ещё валидна. По спеке (сценарий 4 / SC-005) в такой ситуации нужно показать
последнее известное состояние привязки без подталкивания к повторной привязке — для этого уже есть
`StatusMessages.BuildUnavailable(binding)`, как в ветке ниже.

-                 var message = refreshed.Error.Code == TodoistErrors.RelinkRequired.Code
-                     ? StatusMessages.Invalid
+                 if (refreshed.Error.Code == TodoistErrors.RelinkRequired.Code)
+                 {
+                     await SendAsync(context, StatusMessages.Invalid, cancellationToken).ConfigureAwait(false);
+                     return Result.Success();
+                 }
+ 
+                 var message = refreshed.Error.Code == TodoistErrors.StatusUnavailable.Code
+                     || refreshed.Error.Code == TodoistErrors.RateLimited.Code
+                         ? StatusMessages.BuildUnavailable(binding)
-                     : refreshed.Error.Message;
+                         : refreshed.Error.Message;


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRefresher.cs:142-145 ───
[bug · medium] Ветка «проект пуст» ведёт себя иначе, чем основная ветка: если отредактировать
сообщение не удалось (`editedNotice.IsFailure`), метод просто возвращает ошибку, оставляя в чате
устаревший список с активными кнопками и валидный снимок в `_viewStore`. Пользователь, нажавший
«Обновить»/кнопку на устаревшем списке, будет повторять это бесконечно и всегда получать ошибку, а
кнопки будут ссылаться на уже удалённые задачи. Стоит применять ту же стратегию, что и ниже: удалить
устаревшее сообщение и отправить уведомление новым сообщением (после чего очистить снимок).

              if (editedNotice.IsFailure)
              {
-                 return Result.Failure(editedNotice.Error);
+                 // Устаревшее сообщение нельзя отредактировать: удаляем и показываем уведомление новым.
+                 await _messageSender
+                     .TryDeleteMessageAsync(telegramUserId, (int)messageId, cancellationToken)
+                     .ConfigureAwait(false);
+ 
+                 await _messageSender
+                     .SendRichMessageAsync(telegramUserId, notice.Message, notice.Fallback, cancellationToken)
+                     .ConfigureAwait(false);
              }


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskErrors.cs:73-74 ───
[bug · medium] Метод фактически ничего не делает: если `error.Code` уже равен
`todoist.relink_required`, возвращается тот же самый код/сообщение, а во всех остальных случаях
возвращается исходная ошибка. То есть вызов в `TodoistTaskAccess`
(`TaskErrors.FromRefresh(refreshed.Error)`) не нормализует ошибку refresh, хотя имя и место вызова
предполагают такое поведение — например, сетевая/5xx-ошибка refresh
(`todoist.unavailable`/`todoist.exchange_failed`) или `todoist.unauthorized` пройдут наверх без
преобразования к понятному пользователю сценарию. Стоит либо убрать обёртку (возвращать `error`),
либо реализовать реальное сопоставление кодов refresh-ошибок.

      public static Error FromRefresh(Error error)
-         => error.Code == TodoistErrors.RelinkRequired.Code ? TodoistErrors.RelinkRequired : error;
+         => error.Code == TodoistErrors.UnauthorizedCode || error.Code == TodoistErrors.RelinkRequired.Code
+             ? TodoistErrors.RelinkRequired
+             : error;


─── src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs:126-128 ───
[bug · medium] `TakeAsync` необратимо очищает цель ещё до того, как обновление списка подтверждено.
Если ниже `RefreshAsync`/`RebuildAsync` вернёт ошибку (сеть, rate limit, истёкший токен,
ViewExpired), метод вернёт `false`, и цель потеряна: список из которого нажимали «➕ Добавить»
останется со старым содержимым (без только что созданной задачи), а следующее добавление пойдёт уже
через `RefreshLatestAsync` к другому/последнему списку. Стоит очищать цель только после успешного
обновления — например, вернуть её через `SetAsync(telegramUserId, targetMessageId, ...)` в ветке
неуспеха (или добавить в стор неразрушающий `PeekAsync`).

          var addTarget = await _addTargetStore
              .TakeAsync(telegramUserId, cancellationToken)
              .ConfigureAwait(false);
+         // NB: при неуспехе обновления цель нужно вернуть через SetAsync, иначе список останется устаревшим.


─── src/TodoistBot.Application/Todoist/Tasks/Add/AddTaskFromListService.cs:82-86 ───
[bug · medium] Для `TaskErrors.CreationUncertain` и `TodoistErrors.OperationTimeoutCode` задача
могла фактически создаться на стороне Todoist. В этой ветке сервис только показывает сообщение об
ошибке: список не обновляется, add-target не снимается, состояние не сверяется. Пользователь видит
прежний (без новой задачи) список и, повторив ввод (режим сохраняется), создаст дубль. Для
неопределённого исхода стоит как минимум попытаться обновить целевой/последний список
(`RefreshTargetListAsync`), чтобы показать реальное состояние, а текст ошибки для этих кодов уже
сформулирован как «неуверенный».



─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListLoader.cs:75-78 ───
[maintainability · medium] Перехват `Exception` без логирования полностью скрывает причину сбоя:
ошибка чтения БД (или, например, NullReferenceException/InvalidOperationException из-за программной
ошибки) превращается в «Не удалось загрузить задачи. Проверьте подключение», при этом в логах не
остаётся ни следа, и диагностировать инцидент невозможно. В отличие от соседних классов
(`TaskListRefresher`, `TodoistApiClient`) здесь нет даже `ILogger`. Предлагаю внедрить
`ILogger<TaskListLoader>` и логировать исключение (уровень Warning) перед возвратом ошибки, сохранив
при этом текущее поведение для `OperationCanceledException`.

-         catch (Exception)
+         catch (Exception exception)
          {
+             _logger.LogWarning(
+                 exception,
+                 "Не удалось прочитать выбранный проект TelegramUserId={TelegramUserId}",
+                 telegramUserId);
              return Result.Failure<TaskListSnapshot>(TaskErrors.ListUnavailable);
          }


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs:14-16 ───
[maintainability · medium] Литерал «Входящие» дублирует `ProjectMessages.InboxName`, а значения по
умолчанию/fallback могут дать противоречивый результат: в `TaskListView` можно собрать снимок с
`ProjectFilterId`, но заголовком и `IsInbox` от Inbox; в `TasksMessages` при пустом `projectName` и
`isInbox == false` получится текст про «Входящие» для выбранного проекта. Нужно использовать общую
константу и явно различать/валидировать ветки Inbox и конкретного проекта.

      string? ProjectFilterId = null,
-     string ProjectName = "Входящие",
+     string ProjectName = ProjectMessages.InboxName,
      bool IsInbox = true);


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListView.cs:23-23 ───
[bug · medium] `DueSortKey` хранит локальное «настенное» время (`DateTime` с `Kind=Unspecified`)
вместо абсолютного момента, поэтому задачи из разных часовых поясов сортируются некорректно:
«ближайший срок выше» перестаёт работать. Для ключа сортировки нужен `DateTimeOffset?`/UTC, при этом
отображение можно оставить локальным.

-     DateTime? DueSortKey,
+     DateTimeOffset? DueSortKey,


─── src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:13-13 ───
[security · medium] `TodoistAccessContext` — это `record`, а сгенерированный компилятором
`ToString()` печатает все свойства, включая `AccessToken`. Контекст (и `TodoistAccessResult<T>`,
который его содержит) передаётся в пользовательские лямбды и может попасть в лог или в текст
исключения/сообщение об ошибке — токен доступа утечёт в логи. Стоит переопределить `ToString()`,
чтобы секрет не выводился.

- public sealed record TodoistAccessContext(string AccessToken, string TodoistUserId);
+ public sealed record TodoistAccessContext(string AccessToken, string TodoistUserId)
+ {
+     public override string ToString()
+         => $"TodoistAccessContext {{ TodoistUserId = {TodoistUserId}, AccessToken = *** }}";
+ }


─── src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs:144-145 ───
[bug · medium] Таймаут создаётся заново на каждый вызов `InvokeWithTimeoutAsync`, а в `ExecuteAsync`
операция вызывается дважды (до и после refresh при 401). Итоговое время выполнения может составить 2
× `OverallTimeoutSeconds`, что противоречит заявленному в doc-комментарии класса «общему таймауту» и
даёт пользователю удвоенное ожидание. Лучше один раз вычислить дедлайн в `ExecuteAsync` и передавать
в `InvokeWithTimeoutAsync` оставшееся время.

          using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
-         timeout.CancelAfter(TimeSpan.FromSeconds(_options.OverallTimeoutSeconds));
+         timeout.CancelAfter(remaining); // remaining = deadline - now, вычисляется один раз в ExecuteAsync


─── src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs:109-111 ───
[bug · medium] Задача уже создана, но всё, что идёт после неё (обновление списка и отправка
подтверждения), не защищено от исключений. `TaskListRefresher.RefreshLatestAsync` не перехватывает
ошибки хранилища/отправки, а `SendTextAsync`/`SendTextWithUrlButtonAsync` в `TelegramMessageSender`
ловят только `ApiRequestException` (сетевая ошибка/`HttpRequestException` уйдёт наружу). Исключение
долетит до `LongPollingService`, пользователь не получит ни подтверждения, ни списка, и с большой
вероятностью повторит `/add`, создав дубликат (в т.ч. в ветке `CreationUncertain`). Стоит обернуть
пост-создание в try/catch (кроме `OperationCanceledException` по внешнему токену) и в catch
гарантированно отправить подтверждение.



─── src/TodoistBot.Application/Users/UserRegistrationService.cs:41-43 ───
[bug · medium] Проверка «нет ли пользователя» и последующая вставка не атомарны. Блокировка
`ITelegramUserLock`, которую берёт `UpdateRouter`, живёт в памяти процесса и не защищает от
параллельной регистрации при нескольких инстансах бота/репликах или при вызове сервиса из другого
места без блокировки. В такой гонке второй `SaveChangesAsync()` упадёт с `DbUpdateException` по
уникальному индексу `IX_Users_TelegramUserId` (и это исключение нигде не обрабатывается), т.е.
вместо идемпотентной регистрации пользователь получит ошибку. Стоит перехватывать нарушение
уникальности при вставке и повторно читать запись из репозитория, возвращая существующего
пользователя.



─── src/TodoistBot.Application/Todoist/Tasks/List/TasksRefreshCallbackHandler.cs:57-61 ───
[bug · medium] При неудачной перестройке списка теряется причина ошибки: пользователю всегда
показывается общий `TasksMessages.RefreshFailed`/`PageFailed`, хотя для ожидаемых ошибок есть
`TaskErrors.ToUserMessage(error)` (аккаунт не привязан, требуется повторная привязка, rate limit и
т.п.). Нужно маппить реальную ошибку так же, как в ветке `RefreshAsync`.

              await AnswerAsync(
                      callback,
-                     rebuilt.IsSuccess ? TasksMessages.Refreshed : TasksMessages.RefreshFailed,
+                     rebuilt.IsSuccess ? TasksMessages.Refreshed : TaskErrors.ToUserMessage(rebuilt.Error),
                      cancellationToken)
                  .ConfigureAwait(false);


─── src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs:70-70 ───
[bug · medium] В ветке пустого списка снимок нового сообщения не сохраняется, и прежний снимок
пользователя не инвалидируется. Индекс `latestMessageByUser` обновляется только в
`MemoryTaskListViewStore.SaveAsync`, поэтому `GetLatestAsync` продолжит возвращать ранее показанный
список. Сценарий: открыт список проекта A, затем выбран пустой проект B и отправлен `/tasks` →
показано пустое сообщение с кнопками; после «➕ Добавить» `TaskListRefresher.RefreshLatestAsync`
найдёт устаревший снимок и отредактирует старое сообщение проекта A, а новое пустое сообщение
останется висеть с текстом «Активных задач нет». Стоит регистрировать в `ITaskListViewStore` и
сообщение пустого состояния (чтобы `latest` указывал на него), либо инвалидировать/удалять прежний
последний снимок.



─── src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs:74-74 ───
[maintainability · medium] Пустое состояние дублирует `TaskListRenderer.RenderNotice` (тот же текст
`EmptyInProject` и тот же ряд кнопок `[➕ Добавить] [🔄 Обновить]`, который используется в
`TaskListRefresher`). При добавлении/перестановке кнопок в рендерере здесь останется устаревший
вариант, а rich/plain-представления разойдутся. Лучше переиспользовать
`RenderNotice`/`RenderedTaskList` и отправить его результат, а не собирать сообщение вручную.



─── src/TodoistBot.Application/Todoist/Unlink/UnlinkCommandHandler.cs:60-61 ───
[bug · medium] Состояние диалога и одноразовый токен фиксируются в БД до отправки сообщения с
кнопками. Если `SendTextWithCallbackButtonsAsync` бросит исключение (бот заблокирован пользователем,
ошибка сети/Telegram API), пользователь останется в состоянии `AwaitingUnlinkConfirmation` с
валидным токеном, но без кнопок: `DialogStateGuard` будет перехватывать любое его сообщение и
показывать только напоминание, пока он не отправит `/cancel` или не истечёт TTL. Стоит обернуть
отправку в `try/catch` и откатывать токен/состояние при ошибке.

          context.User.State = DialogState.AwaitingUnlinkConfirmation;
          await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
+ 
+         var buttons = new[]
+         {
+             new TelegramButton(UnlinkMessages.ButtonConfirm, $"td:unlink:ok:{token}"),
+             new TelegramButton(UnlinkMessages.ButtonCancel, $"td:unlink:no:{token}"),
+         };
+ 
+         try
+         {
+             await _messageSender
+                 .SendTextWithCallbackButtonsAsync(
+                     context.TelegramUserId,
+                     UnlinkMessages.BuildConfirm(binding.DisplayName),
+                     buttons,
+                     cancellationToken)
+                 .ConfigureAwait(false);
+         }
+         catch
+         {
+             binding.UnlinkRequestTokenHash = null;
+             binding.UnlinkRequestExpiresAtUtc = null;
+             binding.Version++;
+             context.User.State = DialogState.None;
+             await _bindingRepository.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
+             throw;
+         }


─── src/TodoistBot.Bot/Endpoints/TodoistOAuthEndpoints.cs:51-51 ───
[maintainability · medium] Коды ошибок здесь задублированы строковыми литералами, хотя все они уже
объявлены константами/полями в `TodoistErrors` (`StateInvalid`, `ExchangeFailed`, `RelinkRequired`,
`AlreadyLinked`, `Unavailable`, `RateLimited`). При изменении кода в `TodoistErrors` этот switch
молча перестанет совпадать и любой такой ответ попадёт в `_ =>` с HTML-страницей ошибки хранилища и
HTTP 500. Используйте `TodoistErrors.X.Code`, как уже сделано для `AccessDenied` выше.

-                 "todoist.state_invalid" => Page(InvalidLinkPage, StatusCodes.Status400BadRequest),
+                 var code when code == TodoistErrors.StateInvalid.Code => Page(InvalidLinkPage, StatusCodes.Status400BadRequest),


─── src/TodoistBot.Bot/Endpoints/TodoistOAuthEndpoints.cs:55-57 ───
[bug · medium] Ветка по умолчанию маскирует все не перечисленные коды под «Не удалось сохранить
привязку» (HTTP 500). `CompleteAuthorizationService` возвращает также коды из
`TodoistApiClient`/`TodoistOAuthClient`, например `todoist.unauthorized` (невалидный/просроченный
access token) — пользователь увидит неверное сообщение о сбое сохранения, а реальный код ошибки
нигде не залогируется. Добавьте явные ветки (минимум для `TodoistErrors.Unauthorized.Code`) и
логируйте неизвестный код перед отдачей общей страницы.

                  "todoist.unavailable" or "todoist.rate_limited" =>
                      Page(UnavailablePage, StatusCodes.Status503ServiceUnavailable),
+                 var unknown when unknown == TodoistErrors.Unauthorized.Code =>
+                     Page(ExchangeFailedPage, StatusCodes.Status502BadGateway),
                  _ => Page(StorageFailedPage, StatusCodes.Status500InternalServerError),


─── src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs:54-54 ───
[bug · medium] Политика рекурсивно деструктурирует вложенные значения через
`CreatePropertyValue(..., destructureObjects: true)` и возвращает готовый `StructureValue`, обходя
внутренний счётчик глубины/защиту от самоссылок Serilog (публичный вызов фабрики стартует с глубины
0). Для графа с циклическими ссылками (типичный случай EF-навигаций `TodoistBinding.User` ↔
`User.Binding`) это даёт бесконечную рекурсию и `StackOverflowException`, который невозможно
перехватить, — процесс упадёт. После исправления маскирования имён политика начнёт применяться к
`TodoistBinding`, так что риск становится реальным. Нужны собственный лимит глубины или пропуск
навигационных свойств.



─── src/TodoistBot.Application/Todoist/Unlink/UnlinkCallbackHandler.cs:48-48 ───
[maintainability · medium] Разбор callback-данных здесь дублирует их формирование в
`UnlinkCommandHandler` (`$"td:unlink:ok:{token}"`), при этом строка `Prefix` определена только для
`CanHandle`, а `Split(':', 4)` и индексы 2/3 захардкожены и не проверяют `parts[0]`/`parts[1]`.
Любое изменение формата в одном из файлов приведёт к тому, что все кнопки подтверждения будут молча
считаться устаревшими. Стоит вынести построение/разбор в общий тип (по аналогии с
`ProjectCallbackData`): валидация версии и действия внутри парсера.

          var parts = callback.Data.Split(':', 4);
+         // Проверять весь формат: parts[0] == "td", parts[1] == "unlink" — через общий UnlinkCallbackData.TryParse.


─── src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs:34-37 ───
[maintainability · medium] `switch` по `ITelegramRichInline` не имеет ветки `default`: при
добавлении в Application нового инлайн-типа (интерфейс открыт для реализаций) он будет молча
отброшен — текст/действие бесследно исчезнет из сообщения, и это не проявится ни ошибкой, ни логом.
Лучше явно упасть или хотя бы отметить неизвестный тип, чтобы расширение модели не приводило к тихой
потере контента.

                      case TelegramRichAction action:
                          AppendButton(html, action.Label, action.CallbackData, action.Style);
                          break;
+                     default:
+                         throw new NotSupportedException($"Unsupported rich inline type: {inline.GetType().Name}");
                  }


─── src/TodoistBot.Bot/Program.cs:0-0 ───
[security · medium] Ключи Data Protection сохраняются в файловую систему **без шифрования** (на
Linux/macOS по умолчанию ключи лежат открытым XML, только на Windows применяется DPAPI). Этими
ключами `DataProtectionTodoistTokenProtector` защищает OAuth-токены Todoist в БД, поэтому
компрометация каталога `data-protection-keys` = компрометация всех токенов пользователей. Кроме
того, относительный путь по умолчанию (`data-protection-keys`) попадает в content root, т.е. в
каталог деплоя — при пересборке/передеплое контейнера ключи теряются и все сохранённые токены
становятся нерасшифровываемыми. Стоит либо шифровать ключи
(`ProtectKeysWithCertificate`/`ProtectKeysWithConfiguredKey`), либо как минимум вынести каталог в
постоянный volume и ограничить права на него (`UnixFileMode.UserRead | UserWrite | UserExecute` для
каталога).



─── src/TodoistBot.Bot/Program.cs:0-0 ───
[maintainability · medium] Проверка токена бота выполняется лениво внутри фабрики синглтона. Если
`TelegramBot:PollingEnabled=false` (например, режим webhook) или клиент вообще не резолвится на
старте, конфигурация остаётся непровалидированной, а при первом обращении пользователя падает
`InvalidOperationException` уже в рантайме. Для единообразия с
`TaskManagementOptions`/`TodoistOptions` лучше валидировать на старте:

```csharp
builder.Services.AddOptions<TelegramBotOptions>()
    .Bind(builder.Configuration.GetSection(TelegramBotOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.Token), "Не задан TelegramBot:Token.")
    .ValidateOnStart();
```

и убрать `throw` из фабрики.



─── src/TodoistBot.Domain/Abstractions/ITodoistAuthorizationRequestRepository.cs:13-13 ───
[documentation · medium] Документация «без сохранения» вводит в заблуждение и скрывает неатомарность
операции. В единственной реализации удаление выполняется сразу через `ExecuteDeleteAsync` (минуя
трекер изменений), а новая запись лишь добавляется в контекст и требует отдельного `SaveChanges` (в
`StartTodoistAuthorizationService` он вызывается через `IUserRepository`). Если между этими шагами
произойдёт сбой, у пользователя уже удалён активный запрос, а новый не сохранён. Стоит явно
зафиксировать контракт: удаление персистится немедленно, вставка — только после `SaveChanges`
вызывающего кода (и тогда вызывающий обязан гарантировать сохранение), либо сделать метод атомарным
(удаление + вставка в одном `SaveChanges`).



─── src/TodoistBot.Domain/Abstractions/ITodoistAuthorizationRequestRepository.cs:22-22 ───
[maintainability · medium] Параметр `nowUtc` в контракте выглядит так, будто проверка срока действия
выполняется репозиторием атомарно, но единственная реализация его полностью игнорирует (удаление
идёт только по `StateHash`), а XML-документация этого не проговаривает. В результате вызывающий код
полагается на несуществующую гарантию. Нужно либо описать в контракте, что просроченность проверяет
вызывающая сторона и параметр не влияет на выборку, либо убрать/задействовать его в реализации.



─── src/TodoistBot.Bot/Polling/LongPollingService.cs:35-36 ───
[bug · medium] В `ExecuteAsync` нет обработки ошибок запуска. `GetMe` ходит в сеть Telegram, и любой
транзиентный сбой (сеть, 5xx, `ApiRequestException` по токену) выбросит исключение из
`ExecuteAsync`. По умолчанию (`BackgroundServiceExceptionBehavior.StopHost`, в проекте `HostOptions`
не переопределяются) это останавливает весь хост — вместе с `/health` и OAuth-эндпоинтами Todoist, —
причём единственный след в логах даст хост, а не сервис. Для локальной разработки/долгоживущего бота
разумно обернуть инициализацию в `try/catch` с отдельной обработкой `OperationCanceledException` и
логом, чтобы поведение было предсказуемым.



─── src/TodoistBot.Bot/Polling/LongPollingService.cs:43-45 ───
[performance · medium] `ReceiveAsync` в Telegram.Bot обрабатывает апдейты последовательно: следующий
апдейт не передаётся в `HandleUpdateAsync`, пока не завершится предыдущий. Внутри обработчика
выполняются сетевые вызовы Todoist/БД (`RouteMessageAsync`/`RouteCallbackAsync`), и на них не
навешан таймаут. В результате один «медленный» пользователь (зависший HTTP-запрос к Todoist)
блокирует обработку обновлений всех остальных, а если запрос не завершится — приём апдейтов встанет
полностью. Стоит либо ограничить время обработки (linked CTS с таймаутом), либо вынести обработку в
очередь с ограниченной параллельностью, чтобы изоляция пользователей не зависела от одного зависшего
запроса.



─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs:358-358 ───
[bug · medium] Неразобранный срок возвращает `DateTime.MinValue` как «валидный» ключ сортировки. В
`CompareCandidates` наличие ключа означает группу «со сроком», а минимальная дата — максимальную
срочность, поэтому такая задача встаёт в самое начало списка, выше всех реальных дедлайнов (и
`view.PageIndex`/счётчики страниц смещаются). Корректнее вернуть `null` (группа «без срока») либо
явно зафиксировать намерение в коде и тесте.

-         return (Normalize(raw), DateTime.MinValue);
+         return (Normalize(raw), null);


─── src/TodoistBot.Domain/ValueObjects/TelegramUserId.cs:11-11 ───
[bug · medium] Фабрика не валидирует значение, хотя это ключ мультитенантности (принцип II).
`From(0)`, `From(-1)` и `default(TelegramUserId)` создают «пустой» идентификатор, который далее
уходит в фильтры запросов и в БД как владелец данных — это может дать записи/выборки с невалидным
tenant-ключом. Стоит отклонять неположительные значения уже на входе.

Замечание: позиционный конструктор `new TelegramUserId(x)` всё равно обходит фабрику — если
валидация критична, её нужно вынести в явный конструктор `TelegramUserId(long value)` и оставить
`From` тонкой обёрткой.

-     public static TelegramUserId From(long value) => new(value);
+     public static TelegramUserId From(long value)
+     {
+         ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
+         return new(value);
+     }


─── src/TodoistBot.Domain/Results/Result.cs:9-16 ───
[bug · medium] Валидация `Result`/`Error` неполная: `error == Error.None` использует структурное
равенство `record`, поэтому ошибка с пустыми `Code` и `Message` ошибочно считается отсутствием
ошибки; `error == null` и `Failure(default)` также пропускают null в non-nullable `Error`. Нужно
явно проверять null и не использовать sentinel `Error.None` как признак успеха, чтобы инвариант
«неуспешный результат всегда имеет ошибку» соблюдался и для `Result<T>`.

      protected Result(bool isSuccess, Error error)
      {
+         ArgumentNullException.ThrowIfNull(error);
+ 
          if (isSuccess && error != Error.None)
          {
              throw new InvalidOperationException("Успешный результат не может содержать ошибку.");
          }
  
          if (!isSuccess && error == Error.None)


─── src/TodoistBot.Infrastructure/Concurrency/TelegramUserLock.cs:57-61 ───
[performance · medium] `LockEntry.Semaphore` (тип `SemaphoreSlim` реализует `IDisposable`) создаётся
этим классом, но при удалении записи из словаря никогда не освобождается. Под нагрузкой это даёт
накопительный рост числа недиспознутых объектов синхронизации (а при обращении к `WaitHandle` — и
ядерных хэндлов), т.е. утечку ресурсов на долгоживущем singleton-сервисе.

Диспоз безопасен именно здесь: `RefCount == 0` под `_gate` гарантирует, что ни один держатель и ни
один ожидающий не ссылается на этот семафор (все они инкрементируют `RefCount` до `WaitAsync` под
тем же локом), поэтому освобождать его можно внутри критической секции; новая запись для того же
ключа создаст свой экземпляр.

              entry.RefCount--;
              if (entry.RefCount <= 0)
              {
                  _entries.Remove(key);
+                 entry.Semaphore.Dispose();
              }


─── src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs:140-142 ───
[bug · medium] В `SendRichMessageAsync` и `TryEditRichMessageAsync` fallback на plain-текст
срабатывает на любую `ApiRequestException`, включая 429, 401/403 и 5xx. На rate limit это добавляет
второй запрос и усиливает троттлинг, а реальная причина теряется. Деградировать нужно только при
явной неподдержке rich-сообщений, а 429/401/403/5xx обрабатывать отдельно (с учётом `RetryAfter`)
или пробрасывать.



─── src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs:114-117 ───
[bug · medium] Метод возвращает `Result`, но перехватывает только `ApiRequestException`.
Сетевые/транспортные сбои и таймауты (`RequestException`/`HttpRequestException`, дефолтный timeout
`TelegramBotClient`) выходят исключением, хотя вызывающий код (fallback-цепочка
refresh/delete/resend) рассчитывает на `Result`. `OperationCanceledException` по токену при этом
нужно пробрасывать, а остальные ошибки маппить в `Result.Failure`, иначе один таймаут ломает
обработку обновления.



─── src/TodoistBot.Infrastructure/Persistence/AppDbContextFactory.cs:12-12 ───
[maintainability · medium] Строки подключения жёстко зашиты в исходники design-time фабрик
(`AppDbContextFactory` — `Data Source=todobot.db`, `PostgresDesignTimeDbContextFactory` — креды
`postgres/postgres`), при этом параметр `args` игнорируется (EF передаёт туда аргументы после `--`).
Из-за этого `dotnet ef database update` из произвольного каталога создаёт/изменяет пустой
`todobot.db` в текущем рабочем каталоге (относительный путь резолвится от CWD) либо молча
подключается к захардкоженному адресу Postgres — design-time контекст может смотреть не в ту БД, что
и приложение (`DatabaseOptions`/`Database:ConnectionString`), а перенаправить миграции невозможно.
Стоит читать строку подключения из переменной окружения/конфигурации (или из `args`) с текущим
значением как явным фолбэком, чтобы не хранить креды в коде и чтобы design-time и runtime совпадали.

-         optionsBuilder.UseSqlite("Data Source=todobot.db");
+         var connectionString = Environment.GetEnvironmentVariable("Database__ConnectionString")
+             ?? "Data Source=todobot.db";
+         optionsBuilder.UseSqlite(connectionString);


─── src/TodoistBot.Infrastructure/Configuration/DatabaseOptions.cs:12-12 ───
[bug · medium] `Database:Provider` — свободная строка без валидации: в `AddInfrastructure` значение
приводится к нижнему регистру и сравнивается со `"postgres"`/`"postgresql"`, а всё остальное
(опечатка вроде `Postgre`, лишние пробелы, `PostgreSQL ` с пробелом) молча уходит в ветку `default`
→ `UseSqlite(databaseOptions.ConnectionString)`. В продакшене это означает «успешный» старт
приложения на пустой локальной `todobot.db` вместо ожидаемого Postgres — тихая потеря данных и
поведение, которое тяжело диагностировать; при этом сама строка подключения тоже нигде не
валидируется (при `Provider=Postgres` без `ConnectionString` остаётся дефолтная SQLite-строка), а
`UseSqlite(null)`/`UseNpgsql(null)` падает позже с неинформативным `ArgumentNullException`. Стоит
нормализовать значение (`Trim()`), ограничить допустимые варианты (константы/enum +
`[RegularExpression]`/`IValidateOptions<T>` с `ValidateOnStart()`), явно обработать `sqlite` и
падать с понятной ошибкой на неизвестном провайдере/пустой строке подключения, а не деградировать
тихо.



─── src/TodoistBot.Infrastructure/Configuration/DatabaseOptions.cs:15-15 ───
[bug · medium] При включённых NRT свойство объявлено non-nullable, но биндер конфигурации
(`GetSection(...).Get<DatabaseOptions>()` в `AddInfrastructure`) может присвоить `null`, если в
`appsettings`/переменных окружения ключ `Database:ConnectionString` задан как null или пустая строка
— компилятор такую запись не поймает, а `UseSqlite(null)`/`UseNpgsql(null)` упадёт позже с
неинформативным `ArgumentNullException`. Имеет смысл добавить `[Required]` (с `ValidateOnStart()`)
либо сделать свойство `string?` и явно валидировать его при регистрации, дополнительно отсекая
пустые значения.



─── src/TodoistBot.Infrastructure/DependencyInjection.cs:62-63 ───
[bug · medium] Бюджет таймаутов несогласован: при `MaxRetryAttempts = 3` и `AttemptTimeout = 5s` на
все попытки нужно до ~20s, но `TotalRequestTimeout` равен 10s. Итоговый таймаут обрывает выполнение
после второй попытки (плюс задержки бэкоффа), поэтому настроенные повторы фактически почти не
отрабатывают и клиент будет получать `TimeoutRejectedException` там, где ожидалась успешная
повторная попытка. Рекомендуется задать total-таймаут не меньше `AttemptTimeout * (MaxRetryAttempts
+ 1)` (например, 20–30s) либо уменьшить число повторов.

                  options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
-                 options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
+                 options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(20);


─── src/TodoistBot.Infrastructure/Persistence/Migrations/20261130184825_AddTodoistOAuth.cs:96-99 ───
[bug · medium] Метод `Down` удаляет созданные таблицы, но не откатывает изменение данных из `Up`:
значения `State = 'AwaitingTodoistAuthorization'` остаются в БД. При откате миграции и развёртывании
предыдущей версии приложения (где enum `DialogState` ещё содержит `AwaitingTodoistToken`, а значения
хранятся строками через `HasConversion<string>()`) загрузка пользователя упадёт на разборе
неизвестного строкового значения enum. Стоит вернуть прежнее значение и в `Down`.

          protected override void Down(MigrationBuilder migrationBuilder)
          {
              migrationBuilder.DropTable(
                  name: "TodoistAuthorizationRequests");
+             // после DropTable TodoistBindings добавить:
+             // migrationBuilder.Sql(
+             //     "UPDATE \"Users\" SET \"State\" = 'AwaitingTodoistToken' "
+             //     + "WHERE \"State\" = 'AwaitingTodoistAuthorization';");


─── src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:50-52 ───
[bug · medium] Параметр `nowUtc` принимается, но полностью игнорируется: удаление по `StateHash` не
проверяет срок жизни, поэтому просроченный state технически может быть «потреблён» (возвращается
`true`). Сейчас корректность держится только на предварительной проверке в
`CompleteAuthorizationService`, т.е. на TOCTOU-паттерне: между чтением `pending` и удалением запрос
может истечь. Метод заявлен как атомарное потребление — надёжнее сделать проверку срока частью этого
метода (загрузить строку и проверить `ExpiresAtUtc <= nowUtc` перед удалением) и убрать из
XML-документации иллюзию, что вызывающий обязан проверять сам.



─── src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistBindingRepository.cs:23-25 ───
[bug · medium] Асимметрия с `GetByTelegramUserIdAsync`: здесь навигация `User` не загружается. Lazy
loading в `AppDbContext` не включён (`UseLazyLoadingProxies` отсутствует), а свойство объявлено как
`public User User { get; set; } = null!;`, поэтому `binding.User` у результата фактически `null` без
единого предупреждения компилятора. Любой вызывающий код, обращающийся к `binding.User` (как это
делает, например, callback-сценарий отвязки), получит NRE. Стоит либо загружать навигацию здесь,
либо явно задокументировать, что метод возвращает привязку без владельца.

      public Task<TodoistBinding?> GetByUserIdAsync(int userId, CancellationToken cancellationToken)
          => _dbContext.TodoistBindings
+             .Include(binding => binding.User)
              .FirstOrDefaultAsync(binding => binding.UserId == userId, cancellationToken);


─── src/TodoistBot.Infrastructure/Todoist/TodoistOAuthClient.cs:126-128 ───
[bug · medium] Не обрабатывается `JsonException`. Метод контрактно возвращает `Result`, но если
эндпоинт вернёт 200 с невалидным/не-JSON телом (HTML-страница прокси, обрезанный ответ),
`DeserializeAsync` бросит исключение, которое выйдет наружу из `ExchangeCodeAsync`/`RefreshAsync` —
вызывающие (`CompleteAuthorizationService`, `TodoistTokenManager`) такой сценарий не ловят. Добавьте
catch для `JsonException` с возвратом соответствующих ExchangeFailed/RelinkRequired.



─── src/TodoistBot.Infrastructure/Todoist/TodoistOAuthClient.cs:153-155 ───
[bug · medium] При refresh ответ может не содержать `refresh_token` (RFC 6749 §6 разрешает его не
возвращать). Сейчас в этом случае в `TodoistTokenSet.RefreshToken` попадает пустая строка,
`TodoistTokenManager` перезаписывает ею сохранённый refresh token, и следующее продление
гарантированно падает с требованием повторной привязки. Стоит сохранять предыдущий refresh token:
передать в `RequestTokenAsync` текущий refreshToken и вернуть `payload.RefreshToken ??
existingRefreshToken ?? string.Empty`.



─── src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs:400-402 ───
[bug · medium] Пагинация ограничена только детектором повторяющегося курсора: сервер (или прокси,
возвращающий новый курсор на каждой странице) может отдавать бесконечную последовательность страниц,
и цикл будет крутиться неограниченно долго, накапливая `items` в памяти. Стоит добавить верхнюю
границу числа страниц/элементов и завершать запрос ошибкой `unavailableError`.

+             const int maxPages = 100;
+             var pagesRead = 0;
+ 
              while (true)
+             {
+                 if (++pagesRead > maxPages)
-             {
+                 {
+                     _logger.LogWarning("Превышено допустимое число страниц пагинации Todoist");
+                     return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
+                 }
+ 
                  var query = cursor is null


─── src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs:232-236 ───
[bug · medium] При наличии `projectId` любой ответ 400 маппится в
`ProjectErrors.ProjectUnavailable`, хотя 400 от Todoist так же возвращается за некорректный
`content`/прочие поля. Пользователь получит совет сменить проект и может повторять создание с другим
проектом вместо исправления текста. Надёжнее разбирать тело ошибки (`error`/`error_code`) либо
трактовать 400 как `TaskErrors.CreationRejected`.



─── src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs:165-169 ───
[bug · medium] Для списка проектов передаётся `TaskErrors.ListUnavailable`, чьё сообщение адресовано
задачам («Не удалось загрузить задачи... /tasks»). При сбое загрузки проектов пользователь увидит
неверную подсказку — для этого случая в проекте уже есть `ProjectErrors.ProjectListUnavailable`.

          var pages = await GetPaginatedAsync<ProjectDto>(
                  accessToken,
                  "/api/v1/projects",
-                 TaskErrors.ListUnavailable,
+                 ProjectErrors.ProjectListUnavailable,
                  cancellationToken)


─── src/TodoistBot.Application/Abstractions/TodoistTokenSet.cs:4-8 ───
[security · high] Тип содержит секреты (`AccessToken`, `RefreshToken`), но объявлен как `record`, а
сгенерированный компилятором `ToString()` печатает значения всех первичных свойств. Любое
логирование/интерполяция объекта (например, `logger.LogDebug("{TokenSet}", tokenSet)`, вывод в
отладочный вывод, вывод в исключении/сообщении об ошибке) приведёт к утечке токенов в логи. Стоит
переопределить `ToString()` с маскированием секретов.

  public sealed record TodoistTokenSet(
      string AccessToken,
      string RefreshToken,
      DateTimeOffset ExpiresAtUtc,
-     string Scope);
+     string Scope)
+ {
+     public override string ToString() =>
+         $"{nameof(TodoistTokenSet)} {{ {nameof(ExpiresAtUtc)} = {ExpiresAtUtc:O}, {nameof(Scope)} = {Scope}, {nameof(AccessToken)} = ***, {nameof(RefreshToken)} = *** }}";
+ }


─── src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs:111-116 ───
[bug · high] Любая ошибка с кодом `RelinkRequired` необратимо переводит привязку в `Invalid`. При
этом `TodoistOAuthClient.RequestTokenAsync`/`MapFailure` маппит в `RelinkRequired` не только
терминальные ошибки (400/401), но и таймауты, `HttpRequestException` и ответы 5xx при refresh. В
итоге разовый сетевой сбой или временная недоступность Todoist ломает привязку и требует повторного
`/link`, хотя refresh token остаётся валидным. Нужно разделить терминальные и временные ошибки
(например, отдельный код `Unavailable` для транзиентных сбоев) и помечать привязку недействительной
только при терминальной ошибке.



─── src/TodoistBot.Application/Todoist/Projects/ProjectSelectionService.cs:202-211 ───
[bug · high] При неудачном `SaveChangesAsync` сущность `user` остаётся в ChangeTracker с уже
изменённым `SelectedProjectId`, а исключение полностью проглатывается. Любой последующий
`SaveChangesAsync` в том же scope (другие операции над `User`/привязкой) молча сохранит
незапланированный сброс выбора, а диагностика ошибки теряется — в сервисе нет ни `ILogger`, ни
логирования исключения. Аналогичная проблема в `ClearSelectionAsync` и `SaveSelectionAsync`. Нужно
откатывать значение и логировать исключение.

+         var previous = user.SelectedProjectId;
          user.SelectedProjectId = null;
          try
          {
              await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
          }
          catch (OperationCanceledException) { throw; }
-         catch (Exception)
+         catch (Exception ex)
          {
+             user.SelectedProjectId = previous;
+             _logger.LogError(ex, "Не удалось сохранить сброс выбора проекта TelegramUserId={TelegramUserId}", telegramUserId);
              return Result.Failure<ProjectSelection>(ProjectErrors.ProjectSaveFailed);
          }


─── src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs:61-61 ───
[security · high] Сопоставление имён точное (`HashSet.Contains`), поэтому реальные чувствительные
свойства проекта не маскируются: в `TodoistBinding` это `AccessTokenProtected`,
`RefreshTokenProtected` и `UnlinkRequestTokenHash` — ни одно не равно элементам списка
(`accesstoken`, `refreshtoken`, `token`). Для такого объекта `TryDestructure` вернёт `false`, и
Serilog залогирует его целиком своей штатной политикой, т.е. заявленная защита (FR-009) не работает
именно на той сущности, ради которой она нужна. Нужно сопоставление по подстроке/суффиксу либо явное
перечисление фактических имён (`accesstokenprotected`, `refreshtokenprotected`,
`unlinkrequesttokenhash`).

-     private static bool IsSensitive(PropertyInfo property) => SensitiveNames.Contains(property.Name);
+     private static bool IsSensitive(PropertyInfo property) =>
+         SensitiveNames.Any(name => property.Name.Contains(name, StringComparison.OrdinalIgnoreCase));


─── src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs:53-53 ───
[bug · high] `property.GetValue(value)` может бросить исключение, и оно уйдёт прямо в конвейер
логирования (Serilog не изолирует ошибки политик деструктуризации), из-за чего потеряется сама
запись лога, а в худшем случае — сорвётся обработка сообщения. Реалистичные случаи:
геттер-индексатор (например, `this[int]`/`Chars`) у типа, где есть хоть одно «чувствительное»
свойство, — `TargetParameterCountException`; геттер, обращающийся к освобождённому `DbContext`
(ленивая навигация EF Core) — `ObjectDisposedException`; любое иное исключение внутри геттера —
`TargetInvocationException`. Стоит перехватывать исключение чтения свойства и подставлять заглушку
вместо значения.

-                     IsSensitive(property) ? Mask : property.GetValue(value),
+                     IsSensitive(property) ? Mask : SafeGetValue(value, property),


─── src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs:166-171 ───
[bug · high] При редактировании не сбрасывается предыдущая inline-клавиатура: если в `reply_markup`
ничего не передать, Telegram оставляет клавиатуру от прошлого сообщения. Это реально, т.к.
fallback-путь (`TryEditTextWithKeyboardAsync`) как раз прикрепляет клавиатуру к этому же
`messageId`. После успешного rich-edit на таком сообщении останутся старые кнопки (со stale
callback_data прошлой страницы/снимка) плюс новые rich-кнопки из HTML — у пользователя появятся
дублирующие кнопки, и клик по устаревшей кнопке выполнит действие над задачей, которой в текущем
списке нет. При успешном rich-edit нужно явно очищать клавиатуру (пустой `InlineKeyboardMarkup` в
`ReplyMarkup`).



─── src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs:30-32 ───
[bug · high] Операция «заменить запрос» не атомарна и не соответствует unit-of-work контракту:
`ExecuteDeleteAsync` немедленно и необратимо удаляет строку в БД, а новый
`TodoistAuthorizationRequest` только добавляется в change tracker. Сохранение выполняется чужим
репозиторием (`IUserRepository.SaveChangesAsync` в `StartTodoistAuthorizationService`), то есть
существование записи зависит от постороннего вызова. Если `SaveChangesAsync` не будет вызван или
упадёт (например, из-за уникального индекса по `UserId` при двух одновременных `/link`), у
пользователя не останется ни старого, ни нового state — ссылка из сообщения станет недействительной.
Лучше выполнять удаление+вставку+сохранение в одной транзакции внутри этого метода.



─── src/TodoistBot.Infrastructure/Todoist/TodoistOAuthClient.cs:161-163 ───
[bug · high] Транзиентные сбои при refresh маппятся в `RelinkRequired`: таймаут/сетевая ошибка
(`TimeoutRejectedException`/`HttpRequestException`) и любой не-429 ответ (включая 500/502/503 от
упавшего Todoist) превращаются в `RelinkRequired`, а `TodoistTokenManager.ForceRefreshAsync` на
`RelinkRequired` вызывает `MarkInvalidAsync`, т.е. привязка помечается недействительной навсегда.
Один сетевой блип или 10-секундный таймаут приводит к необходимости повторного `/link`. Для refresh
транзиентные ошибки (сеть, таймаут, 5xx) должны возвращаться как временная ошибка
(`Unavailable`/`StatusUnavailable`), а `RelinkRequired` — только для явного отказа (invalid_grant,
400/401/403), как это уже сделано для ветки exchange.

              _logger.LogWarning("Истёк таймаут OAuth-запроса Todoist (refresh={IsRefresh})", isRefresh);
-             return Result.Failure<TodoistTokenSet>(
-                 isRefresh ? TodoistErrors.RelinkRequired : TodoistErrors.Unavailable);
+             return Result.Failure<TodoistTokenSet>(TodoistErrors.Unavailable);


─── src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs:88-89 ───
[bug · high] Разбор профиля не проверяет `ValueKind`. `JsonElement.TryGetProperty` бросает
`InvalidOperationException`, если корень не объект, а `GetString()` — если `full_name`/`name` не
строка и не null (например, число). Ловятся только
`OperationCanceledException`/`TimeoutRejectedException`/`HttpRequestException`/`JsonException`,
поэтому такое исключение уйдёт из метода наружу вместо `Result.Failure`.

+             if (root.ValueKind != JsonValueKind.Object)
+             {
+                 _logger.LogWarning("Ответ Todoist user имеет неожиданный формат");
+                 return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
+             }
+ 
              string? displayName = null;
-             if (root.TryGetProperty("full_name", out var fullName) && !string.IsNullOrWhiteSpace(fullName.GetString()))
+             if (root.TryGetProperty("full_name", out var fullName)
+                 && fullName.ValueKind == JsonValueKind.String
+                 && !string.IsNullOrWhiteSpace(fullName.GetString()))


─── src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs:324-325 ───
[bug · critical] `DateTimeStyles.RoundtripKind` не поддерживается для `DateTimeOffset`:
`DateTimeOffset.TryParse` сначала вызывает `ValidateStyles` и при недопустимом стиле бросает
`ArgumentException`, а не возвращает `false`. Исключение здесь не перехвачено (ловятся только
`TimeZoneNotFoundException`/`InvalidTimeZoneException`), поэтому любой срок с фиксированной зоной
(`...Z` или `...+03:00`) обрушит `MapAndSort` → `Render` → обработчик команды. Достаточно
`DateTimeStyles.None` (или `AssumeUniversal | AdjustToUniversal`) — оффсет из строки сохраняется и
так. Проверьте существующим тестом `MapAndSort_FormatsDueDates` (кейс `fixed`).

              if (hasFixedZone
-                 && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var fixedDue))
+                 && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fixedDue))



──────── Project Summary ────────

# Сводка по ревью проекта TodoistBot

### Top Issues

1. **Секреты утекают в логи и на диск — сквозная проблема, 4+ файла.**
   `TodoistTokenSet` и `TodoistAccessContext` объявлены как `record`, поэтому автогенерируемый `ToString()` печатает `AccessToken`/`RefreshToken` (`src/TodoistBot.Application/Abstractions/TodoistTokenSet.cs`, `src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs`). Защитная политика при этом не спасает: `SensitiveDataDestructuringPolicy` матчит имена точно и не маскирует реальные свойства (`AccessTokenProtected`, `RefreshTokenProtected`, `UnlinkRequestToken`), а сама может бросить исключение из `property.GetValue`. Дополнительно в `src/TodoistBot.Bot/Program.cs` ключи Data Protection хранятся на ФС без шифрования на Linux/macOS — компромисс хоста = компромисс всех токенов.

2. **Транзиентные сбои необратимо убивают привязку пользователя.**
   `TodoistOAuthClient.MapFailure` маппит таймауты, `HttpRequestException` и все не-429 ответы (500/502/503) в `RelinkRequired` (`src/TodoistBot.Infrastructure/Todoist/TodoistOAuthClient.cs`), а `TodoistTokenManager` по этому коду переводит привязку в `Invalid`. Та же линия в `StatusCommandHandler`: повторный 401 после `ForceRefreshAsync` и текст временной ошибки вместо retry. Один сетевой сбой = разрыв интеграции.

3. **Контракт ошибок не согласован между слоями.**
   В `ITelegramMessageSender` часть методов возвращает/бросает по-разному, `TelegramMessageSender` перехватывает только `ApiRequestException` (сетевые/таймауты уходят наружу), `TaskListLoader` глотает `Exception` без лога, `CallbackDispatcher` вообще не имеет обработки исключений, `StartTodoistAuthorizationService` всегда возвращает `Result.Success()`. Итог: часть сбоев молча теряется, часть роняет обработчик, часть оставляет UI в неопределённом состоянии.

4. **Неатомарные операции и «грязный» ChangeTracker.**
   `ProjectSelectionService` проглатывает неудачный `SaveChangesAsync`, оставляя изменённую сущность в трекере (следующий save протащит её молча); `TodoistAuthorizationRequestRepository` делает `ExecuteDeleteAsync` вне unit-of-work, из-за чего «замена запроса» не атомарна; `DialogStateGuard` делает `DeleteForUserAsync` + отдельный `SaveChanges`; `UserRegistrationService` — check-then-insert без защиты от гонки; `MemoryTaskListViewStore` обновляет индекс раньше записи в кэш; `TelegramUserLock` не освобождает `SemaphoreSlim`.

5. **Мультитенантность/идентификация ослаблена в Domain.**
   `ITodoistBindingRepository.GetByUserIdAsync(int userId)` позволяет получить чужую привязку вопреки принципу II (`src/TodoistBot.Domain/Abstractions/ITodoistBindingRepository.cs`); `TelegramUserId.From(0)/From(-1)/default` создают «пустой» ключ мультитенантности без валидации (`src/TodoistBot.Domain/ValueObjects/TelegramUserId.cs`); `ProjectSelectionService` для несуществующего `User` возвращает успешный Inbox-таргет.

6. **Лимиты Telegram (4096 / 200 / клавиатуры) нарушаются систематически.**
   `UnknownMessageHandler` вставляет ввод без ограничения длины; `TasksMessages` подставляет имя проекта без `Escape`/`TruncateName`; `ProjectMessages.TruncateName` возвращает на 1 символ больше лимита; `ProjectSelectionCallbackHandler` формирует текст ответа на callback без лимита 200 и в ветке `td:project:close` не убирает клавиатуру; `TelegramMessageSender` при edit не сбрасывает предыдущую клавиатуру и делает plain-text fallback даже на 429/401/403.

7. **Разбор ответов внешнего API и дат не защищён.**
   `TodoistApiClient` не проверяет `ValueKind` (исключение в `JsonElement`), не ограничивает пагинацию сверху, маппит любой 400 при `projectId` в `ProjectUnavailable` и использует `TaskErrors.ListUnavailable` для проектов; `TodoistOAuthClient` не ловит `JsonException`; `TaskListRenderer` передаёт неподдерживаемый `DateTimeStyles.RoundtripKind` в `DateTimeOffset.TryParse` (бросает `ArgumentException`) и трактует неразобранный срок как валидный `MinValue`; `StatusMessages.DescribeAccess` разыменовывает nullable `scopes`.

8. **Идемпотентность пользовательских сценариев нарушена.**
   `AddTaskFromListService` вызывает `TakeAsync` до подтверждения обновления списка — при сбое цель потеряна; ветки `CreationUncertain`/`OperationTimeoutCode` не предлагают проверить, создалась ли задача; `AddCommandHandler` после фактического создания задачи не защищает последующие шаги (refresh + подтверждение) от исключений; `UnlinkCommandHandler` фиксирует состояние и токен до отправки сообщения.

9. **Валидация конфигурации фактически не работает.**
   DataAnnotations в `TodoistOptions`/`TaskManagementOptions` не применяются, т.к. нет `.ValidateDataAnnotations()` (`src/TodoistBot.Bot/Program.cs`); `DatabaseOptions.Provider` — свободная строка, неизвестное значение молча падает в SQLite; `DatabaseOptions.ConnectionString` non-nullable, но биндер может присвоить `null`; в `AddInfrastructure` бюджет таймаутов несогласован (`MaxRetryAttempts × AttemptTimeout` > `TotalRequestTimeout`); в `AppDbContextFactory`/`PostgresDesignTimeDbContextFactory` захардкожены строки подключения и креды; путь `logs/` в `Program.cs` не привязан к `ContentRootPath`.

10. **Дублирование маппинга ошибок и текстов — источник будущих расхождений.**
    `MapError` продублирован в `AddCommandHandler`, `AddTaskFromListService` и частично в `TaskErrors.ToUserMessage`; вложенные тернарники `ProjectCommandHandler` повторяют `ProjectSelectionCallbackHandler.MapError`; `TodoistOAuthEndpoints` захардкодил коды, уже объявленные в `TodoistErrors`; проверка привязки/токена дважды реализована в `TodoistTaskAccess`; пустое состояние скопировано между `TasksCommandHandler` и `TaskListRenderer.RenderNotice`.

### Module Hotspots

- **`src/TodoistBot.Application/Todoist/`** — абсолютный максимум замечаний: `Authorization/` (`TodoistTokenManager`, `TodoistOAuthClient`-цепочка, `CompleteAuthorizationService`, `TodoistErrors`), `Tasks/` (`AddTaskFromListService`, `AddCommandHandler`, `TaskListRefresher`, `TaskListLoader`, `TaskListRenderer`, `TaskListView`), `Projects/` (`ProjectSelectionService`, `ProjectListRenderer`, `ProjectSelectionCallbackHandler`), `Link/`, `Status/`, `Unlink/`.
- **`src/TodoistBot.Bot/`** — `Messaging/TelegramMessageSender.cs`, `Messaging/RichMessageHtmlBuilder.cs`, `Logging/SensitiveDataDestructuringPolicy.cs`, `Endpoints/TodoistOAuthEndpoints.cs`, `Program.cs`, `Polling/LongPollingService.cs`. Здесь же наибольшая концентрация security-находок.
- **`src/TodoistBot.Infrastructure/Todoist/`** — `TodoistOAuthClient.cs` и `TodoistApiClient.cs`: маппинг ошибок, разбор JSON, пагинация.
- **`src/TodoistBot.Infrastructure/Persistence/` + `Caching/` + `Concurrency/`** — `TodoistAuthorizationRequestRepository`, `TodoistBindingRepository`, `TodoistAuthorizationRequestConfiguration`, `MemoryTaskListViewStore`, `MemoryTaskAddTargetStore`, `TelegramUserLock`: одна сквозная тема — неатомарность и утечки ресурсов.
- **`src/TodoistBot.Domain/`** — замечаний меньше, но все «дорогие»: `TelegramUserId`, `ITodoistBindingRepository`, `Result`/`Result<T>`.

### Cross-Cutting Concerns

- **Проглатывание ошибок без диагностики.** `TaskListLoader` (catch `Exception`), `ProjectCommandHandler` (код ошибки не логируется), `StatusCommandHandler` (ни одна ветка отказа не пишет в лог), `ProjectSelectionService` (исключение SaveChanges полностью скрыто). Сопоставьте с `TasksCommandHandler`, который логирует `ErrorCode` — единого правила нет.
- **Терминальные статусы для восстановимых ошибок.** Один и тот же паттерн в `TodoistOAuthClient` → `TodoistTokenManager` → `CompleteAuthorizationService` → `StatusCommandHandler`: сетевой/5xx/таймаут превращается в `RelinkRequired`/`Invalid` без различения.
- **Обход unit-of-work через `ExecuteDeleteAsync`.** `TodoistAuthorizationRequestRepository.DeleteExpiredAsync`/`TryConsumeAsync`, `DialogStateGuard`, удаление просроченных запросов в `StartTodoistAuthorizationService` — везде немедленный DELETE вне транзакции; вдобавок `DateTimeOffset` в SQLite не транслируется в SQL-фильтр, поэтому удаление выгружает всю таблицу в память.
- **Рассинхронизация захардкоженных списков и текстов.** `UnknownMessages` vs `CommandDispatcher` vs `DialogStateGuard.KnownCommands` (нет `/project`); неиспользуемые `LinkMessages.StartFailed`, `AddMessages.AddCancelledByCommand`, перегрузка `AddMessages.BuildCreated(string,string?)`; захардкоженные тосты в `UnlinkCallbackHandler`; литерал «Входящие» в `TaskListView` вместо `ProjectMessages.InboxName`.
- **Отсутствие защиты отмены.** `TodoistTokenManager` помечает привязку недействительной токеном вызывающего запроса; `TodoistOAuthEndpoints` ловит `OperationCanceledException` как ошибку; `CompleteAuthorizationService` после `TryConsumeAsync` не защищён от `OperationCanceledException` при обрыве браузера; `TryDeleteMessageAsync` в `AddTaskFromListService` ловит только `ApiRequestException`.
- **Мёртвый/недостижимый код.** Пустой `if` в `ProjectListRenderer`, обёртка в `UnknownMessages`, недостижимая ветка в `CommandDispatcher`, «ничего не делающий» `TaskErrors.ToUserMessage`, дублирующий `TodoistErrors.Unauthorized`/`RelinkRequired` маппинг.
- **Неконсистентная нормализация данных.** `TaskProjectFilter` сравнивает `Trim()`-значения, но `inboxId` берёт без `Trim()`; `ProjectSelectionService.SetSelectionAsync` возвращает id «как есть», а `GetSelectionAsync`/`ResolveTargetForCreateAsync` трактуют сохранённый Inbox как `null`; `CommandParser` по-разному трактует `char.IsWhiteSpace` и явные пробельные наборы (NBSP и др.).

### Quick Wins

- Сделать `TodoistTokenSet` и `TodoistAccessContext` `record`-ами с переопределённым `ToString()` (или `[DebuggerDisplay]`-безопасным), а в `SensitiveDataDestructuringPolicy` перейти на сопоставление по подстроке/суффиксу (`Token`, `Secret`, `Protected`) — закрывает самую критичную утечку минимальными правками.
- Оборачивать `property.GetValue` в try/catch внутри политики логирования и ограничить глубину рекурсии — иначе политика сама ломает логирование.
- В `ProjectMessages.TruncateName` заменить `MaxNameLength + 1` на строгий лимит и применить `Escape`/`TruncateName` в `TasksMessages` и `ProjectSelectionCallbackHandler` (лимит 200 для answerCallbackQuery).
- В `TelegramMessageSender` при edit всегда передавать явный `reply_markup` (в т.ч. пустой), чтобы сбрасывать клавиатуру, и не уходить в plain-fallback на 401/403/429.
- Разделить `RelinkRequired` в маппинге `TodoistOAuthClient` на «терминальный» и «временный» (5xx/таймаут → `Unavailable`) — самое дешёвое исправление проблемы №2.
- Заменить `DateTimeStyles.RoundtripKind` на `DateTimeStyles.None` (или `AssumeUniversal | AdjustToUniversal`) в `TaskListRenderer` и не считать `MinValue` валидным ключом сортировки.
- Удалить мёртвый код: пустой `if` в `ProjectListRenderer`, обёртку в `UnknownMessages`, неиспользуемые константы `LinkMessages.StartFailed` / `AddMessages.AddCancelledByCommand` / перегрузку `BuildCreated`.
- Добавить `/project` в `DialogStateGuard.KnownCommands` — однословный фикс против неверного сброса состояния диалога.
- Заменить строковые литералы кодов в `TodoistOAuthEndpoints` на `TodoistErrors.*` и добавить явные ветки вместо default-500.
- В `Program.cs`: `.ValidateDataAnnotations()` на `AddOptions<...>`, путь логов через `ContentRootPath`, перенести `GetMe`/проверку токена бота на старт приложения, освобождать `SemaphoreSlim` в `TelegramUserLock` при удалении записи.
- Ограничить длину ввода в `UnknownMessageHandler` и добавить `default`-ветку (или throw) в `switch` по `ITelegramRichInline` в `RichMessageHtmlBuilder`.
