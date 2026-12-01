# Phase 0 Research: Выбор проекта Todoist

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md)

Цель Phase 0 — разрешить все `NEEDS CLARIFICATION` и зафиксировать технические решения. Неизвестных, блокирующих планирование, нет. Решения опираются на проектную конституцию v1.2.0 и уже принятый стек/стиль репозитория (MVP 1–3). Каждый пункт: `Decision` / `Rationale` / `Alternatives considered`.

## R1. Где хранить выбор проекта

**Decision**: Добавить в существующий профиль пользователя `User` nullable-поле `SelectedProjectId` (`string?`). `null` = проект не выбран ⇒ создание задачи во «Входящих». Хранится только стабильный идентификатор проекта Todoist, **не название** и **не секрет**. Запись per-user по `TelegramUserId` через существующий `IUserRepository`. Персистентность — EF Core миграция в `TodoistBot.Migrations.Postgres` (add nullable column; SQLite локально тем же кодом). Актуальное название проекта всегда берётся из Todoist, а не из кэша.

**Rationale**: Спецификация говорит «сохранять в профиле» и делает выбор per-user. `User` уже профиль per `TelegramUserId` (принцип II). Nullable-скаляр — минимальная модель; `null` естественно значит «Входящие». Не дублируем данные проекта (источник правды — Todoist; FR-007 переименование не сбрасывает выбор; хранение по id достаточно). Не новая таблица — не нужна (одно значение на пользователя).

**Alternatives considered**:
- Отдельная таблица `UserProjectSelection` — избыточно для одного значения.
- Хранить на `TodoistBinding` — выбор логично привязан к аккаунту Todoist, но спецификация требует «профиль» per-user и сохранение между сессиями; `User` проще; при отвязке очищаем (см. R9). Выбран `User`.
- Хранить снимок названия проекта — не нужно; имя берём актуальным; риск устаревания.
- In-memory/distributed cache вместо БД — нарушает персистентность (FR-005); отклонено.

## R2. Пользовательский сценарий и имя команды

**Decision**: Новый вертикальный срез `TodoistBot.Application/Todoist/Projects/*`. Команда **`/project`** (`BotCommands.Project = "/project"`), поддержка `/project@botname`, как `/add`/`/tasks`. Открытие показывает актуальный список своих проектов Todoist + «Входящие» + текущий выбор + кнопки. `/project` отражается в `/help` и `/start` (FR-025). Без привязки Todoist — не обращаемся к Todoist, сообщаем и предлагаем `/link` (FR-017). 

**Rationale**: Спецификация допускает любое имя; `/project` коротко, согласуется со стилем (`/tasks`, `/link`), на русском UI — подписи кнопок. Сценарий пользовательски-видим → вынесен в contracts.

**Alternatives considered**: `/select_project`, `/projects`, `/choose_project`, кнопка-only без команды. Выбран `/project`.

## R3. FSM: новый шаг диалога нужен?

**Decision**: **Не добавляем** новый `DialogState`. Выбор проекта реализуется через inline-callback без промежуточного состояния (как `/tasks`/`/unlink`-пагинация/подтверждения). `DialogState` остаётся `{ None, AwaitingTodoistAuthorization, AwaitingTaskText, AwaitingUnlinkConfirmation }`. `/project` требует активной привязки; при `AwaitingTodoistAuthorization` привязки ещё нет → `NotLinked`. `/cancel` не трогает сохранённый выбор. Некорректные/устаревшие callback-данные → `Result.Failure` + понятное сообщение, без исключений потока (принципы IV/VI).

**Rationale**: Принцип IV требует персистентности FSM, но не новых шагов. Снимок списка для пагинации не является состоянием диалога (см. R4); выбор персистентен отдельно. Меньше состояния — меньше гонок.

**Alternatives considered**: `AwaitingProjectSelection` — не нужно, список самодостаточен. Отклонено.

## R4. Пагинация списка проектов

**Decision**: Загружаем **полный** актуальный список `GetProjectsAsync` (сервер сам постранично тянет `next_cursor`, `limit=200`); страницы для Telegram нарезаем **в памяти**, размер страницы — `TaskManagementOptions`-подобная настройка, по умолчанию **8** (FR-003; MVP3 «отдельный сценарий с пагинацией»). Навигация `td:project:page:<n>`; на каждой странице сообщение редактируется (`TryEditTextWithKeyboardAsync`); кнопки «‹ Назад»/«Вперёд ›»; текущий выбор показан; **снимок не храним** — список перезапрашивается на каждый клик; выбор читается из `User`, не теряется (FR-003, FR-020). «Входящие» закрепляется первым элементом. Очень длинные названия обрезаются для отображения; выбор — по id.

**Rationale**: Проектов обычно немного; полный список + in-memory slicing проще и всегда актуален; не нужен `IDistributedCache`-snapshot как в `/tasks`. Callback остаётся маленьким (≤64 байт). 

**Alternatives considered**: snapshot в `IDistributedCache` с TTL (как `/tasks`, `ITaskListViewStore`) — сложнее; серверная постраничность Todoist для UI — `next_cursor` непрозрачен и нестабилен для кнопок. Отклонено. 

**Note (honesty)**: реальная страница Telegram успешно отредактируется только если сообщение ещё существует; при неудаче редактирования — `Result`, fallback-сообщение; выбор не теряется.

## R5. Callback-данные (Telegram ≤64 байт)

**Decision**: префикс `td:project:`. Константы/формат в `ProjectCallbackData`; id проекта Todoist (короткие строки; `Uri`-кодирование не требуется, но парсинг строгий):
- `td:project:select:<projectId>` — выбрать проект;
- `td:project:inbox` — выбрать «Входящие» (= сброс; эквивалент `td:project:reset`);
- `td:project:reset` — сбросить выбор (⇒ `null`, «Входящие»); кнопка показывается, если выбран не-Inbox проект;
- `td:project:page:<n>` — страница N (0-based/1-based фиксируем в contracts; `n≥0`);
- `td:project:noop` — неактивные разделители;
- (опц.) `td:project:close` — закрыть список; не меняет выбор.
Кнопка выбора идемпотентна; повторный клик по уже выбранному — то же состояние, подтверждение. `projectId` в callback **не секрет**, но при обработке **перепроверяется** принадлежность пользователю и существование (R6). Callback не содержит токенов/секретов/содержимого задач.

**Rationale**: Стиль MVP3 (`td:tasks:more`, `td:tasks:done:<id>`, префикс `td:`); лимит Telegram 64 байта; принцип V.

**Alternatives considered**: хранить черновик выбора в FSM/cache и передавать opaque key — избыточно. Отклонено.

## R6. Проверка принадлежности проекта и обработка недоступного выбранного проекта

**Decision**:
- **При выборе** (`td:project:select:<id>`): заново запрашиваем `GetProjectsAsync` для текущего `TelegramUserId`; сохраняем только если `id` есть в актуальном списке; иначе `ProjectUnavailable`, **не сохраняем**; `IsInbox`-проект выбирается как «Входящие».
- **При создании задачи** `/add` при выбранном `SelectedProjectId` (не `null`): перед `POST` проверяем, что проект есть в актуальном `GetProjectsAsync` и доступен пользователю. Если выбранный `id` не найден (удалён/архивирован/доступ отозван) → **`ProjectUnavailable`, задача НЕ создаётся, НЕ создаётся в чужом проекте, НЕ молча переносится во «Входящие»** (FR-018); сообщение на русском + предложение `/project` пере-выбрать или сбросить выбор; выбор не сбрасывается автоматически (можно предложить сброс). 
- Если `GetProjectsAsync` сам падает (Todoist недоступен/таймаут/429/401/403) → `ProjectListUnavailable`/`RelinkRequired`/`InsufficientScope`/`RateLimited`, задача не создаётся, выбор не теряется.
- На `POST /tasks` с `project_id` Todoist-ошибки (400/403/404/429/5xx/таймаут/сеть) → `CreationRejected`/`ProjectUnavailable`/`InsufficientScope`/`RateLimited`/`CreationUncertain`, **no silent Inbox**, **no auto POST retry**; `CreationUncertain` предлагает проверить `/tasks`, не ретраить вслепую.

**Rationale**: FR-018 — главный риск безопасности/правильности. Нельзя полагаться на то, что Todoist молча проигнорирует неизвестный `project_id` и создаст в Inbox. Предварительная проверка по актуальному списку + обработка ошибок POST + no silent fallback. 

**Honesty note**: точное поведение Todoist API v1 при невалидном `project_id` в этой среде **не проверено** (нет сетевого доступа к живому Todoist). План не полагается на него: предварительная проверка по `GET /projects`, обработка ошибок POST и отсутствие silent-Inbox обеспечивают FR-018 независимо. Интеграционные тесты на WireMock моделируют 400/403/404. 

**Alternatives considered**: полагаться только на Todoist-ошибку POST; молча откатываться в Inbox при недоступном проекте (**запрещено** FR-018); сохранять `project_id` без проверки. Отклонено.

## R7. Контракт `ITodoistApiClient`

**Decision**: `CreateTaskAsync(string accessToken, string content, string? projectId, CancellationToken cancellationToken)`. `projectId == null/пусто` ⇒ **не** отправлять `project_id` (Todoist создаёт в Inbox); иначе отправлять `"project_id": "<id>"` в JSON. `GetProjectsAsync` переиспользуется без изменений; `TodoistProject(Id, Name, IsInbox)` без изменений. `TodoistApiClient` добавляет `[JsonPropertyName("project_id")]`. Остальное поведение создания (401→refresh→401→invalidate `/link`, 403 insufficient_scope, 429, 400 `CreationRejected`, no-POST-retry, `CreationUncertain`, link `https://app.todoist.com/app/task/{id}`) сохраняется. 

**Rationale**: Минимальное расширение контракта. Замечание MVP3-контракта «не передаём `project_id`» **уточняется фичей 004**: теперь передаём только при выбранном проекте; Inbox по умолчанию сохраняется. `labels/due_*/priority/description` по-прежнему не передаём.

**Alternatives considered**: отдельный `CreateTaskInProjectAsync` — избыточно. Отклонено.

## R8. `/add`: чтение выбора и подтверждение

**Decision**: `AddCommandHandler` под per-user lock читает `User.SelectedProjectId` (через `IUserRepository`, `TelegramUserId`), передаёт в `CreateTaskAsync`. Подтверждение `AddMessages.BuildCreated(...)` сообщает **проект**: «Задача создана в проекте «X»» или «Задача создана во «Входящих»»; ссылка/отсутствие ссылки как MVP3. Название проекта берётся актуальным (из проверки R6; fallback — сохранённый/показанный ранее/«Входящие»); секреты не выводятся. Остальное создание (валидация 500, пустой текст, `/`-текст, no-POST-retry, ошибки MVP3) не меняется (FR-012). Выбор влияет **только** на создание новых задач; `/tasks`, завершение и прочее не фильтруются (FR-013). Ранее созданные задачи не трогаем (FR-014). `CreationUncertain` — `Result`, предложение `/tasks`, без авто-retry POST. 

**Rationale**: FR-009..FR-014. Чтение под тем же per-user lock, что и запись выбора → согласованность (принцип III). 

## R9. Очистка выбора при отвязке/смене аккаунта Todoist

**Decision**: При успешном `/unlink` (`UnlinkCallbackHandler`) устанавливаем `User.SelectedProjectId = null`. При недействительной привязке (`TodoistBindingStatus.Invalid`, 401/403) выбор **не используется** (операции требуют `/link`), не утекает; при повторной привязке к **другому** аккаунту Todoist `SelectedProjectId` перепроверяется по новому списку; недействительный id не используется. При Todoist-недоступности выбор **сохраняется** (FR-020). 

**Rationale**: Принцип V (жизненный цикл авторизации, отвязка) + FR-024 (прочее не меняется) + FR-020. Не оставляем «висячий» id от другого аккаунта. **Уточнение** поведения отвязки в рамках фичи, без ослабления принципа V. Не запрещено спецификацией (она требует только сохранять выбор и не терять при Todoist-сбое). 

**Alternatives considered**: не трогать при отвязке — оставляет риск; при повторной привязке валидируем. Частично принято (валидация) + очистка при unlink. 

**Honesty note**: спецификация не требует явно очистки при отвязке; это решение плана, не выдуманное требование пользователя.

## R10. Обработка ошибок и Result

**Decision**: ожидаемые ошибки — `Result`/`Result<T>`, понятные русские сообщения, без секретов/техдеталей. Переиспользуем `TodoistErrors` (`NotLinked`, `RelinkRequired`, `Unauthorized`, `InsufficientScope`, `RateLimited`, `StatusUnavailable`, `OperationTimeout`) и `TaskErrors` (`CreationUncertain`, `CreationRejected`, `InsufficientScope`, `OperationTimeout`, `ListUnavailable`, `NotLinked`...). Добавляем в срез `ProjectErrors`/`ProjectSelectionErrors`: `ProjectUnavailable`, `ProjectListUnavailable`, `ProjectSaveFailed`, `ProjectNotFound`, `CallbackInvalid`. `/project`: ошибка загрузки списка → сообщение + повторить, выбор не теряется (FR-020); нет привязки → `/link`. См. contracts. 401→refresh→401→invalidate→`/link`; 403→insufficient scope; 429→rate-limited, no retry; таймаут/сеть→понятное, no duplicates. 

**Rationale**: принципы V/VI, паритет с MVP2/MVP3.

## R11. Изоляция, гонки, идемпотентность

**Decision**: `TelegramUserId` в каждом запросе; per-user lock `ITelegramUserLock` (под ним `UpdateRouter`) сериализует смену выбора + `/add` + повторные клики одного пользователя; разные пользователи параллельны. `/add` читает актуальный `SelectedProjectId`. `/project` клики идемпотентны; **no POST retry** для `/add`. Последнее успешное изменение выбора побеждает. `SelectedProjectId` выбирается только из своих проектов; чужой `project_id` отклоняется. Сохранение выбора — атомарная запись `User`; ошибка сохранения → `ProjectSaveFailed`, состояние не повреждается. 

**Rationale**: принципы II/III, FR-021/FR-022. 

## R12. Todoist API v1 детали

**Decision**: `GET /api/v1/projects?limit=200`, постранично `next_cursor`; `Authorization: Bearer <token>`; JSON; `inbox_project`→`IsInbox`; `id`/`name`; проекты не сохраняются в БД; дедуп по `id`; пустые `id`/`name` отбрасываются. `POST /api/v1/tasks`, `Content-Type: application/json`, тело `{ "content": ..., "project_id": ...? }`. Таймауты существующие (overall 15с, attempt 5с, total 10с); retry GET; 429 `Retry-After`, no retry POST. `project_id` — строка Todoist; не персональные данные; не в URL/query callback с секретами. 

**Rationale**: соответствует текущему `TodoistApiClient` и MVP3-контракту `todoist-tasks-api.md`; принцип V. См. contracts/todoist-projects-api.md. 

## R13. Локализация и UX-тексты

**Decision**: Весь UI/ошибки на русском (конституция; FR-026). Названия команд `/project`, `/add`, `/link`... латиницей; подписи кнопок русские. Тексты фиксируются в `ProjectMessages`, обновления `AddMessages`, `/help`, `/start`, `CallbackDispatcher` fallback (добавить `/project`). Конкретные формулировки — contracts. Точное слово для «сброс»/«Входящие» фиксируется в contracts. 

**Rationale**: конституция «весь интерфейс ... на русском». (В спецификации оставлено, что точные формулировки — на этапе планирования/реализации; здесь зафиксированы.)

## R14. Тестирование (принцип VII)

**Decision**: unit (xUnit+NSubstitute+FluentAssertions): парсинг `/project`, callback-данные, `project_id` формирование/null→Inbox, `TodoistProject` маппинг, `ProjectUnavailable`, no silent Inbox, reset, `/add` подтверждение с проектом, `/help`/`/start`, unlink-очистка, изоляция `TelegramUserId`, no-secrets, FSM. integration (Testcontainers PostgreSQL + WireMock.Net): миграция + сохранение/чтение `SelectedProjectId`, per-user, Todoist `GET /projects`, `POST /tasks` + `project_id`, 403/404/429/5xx/таймаут, 401→refresh. Покрытие обязательно; бизнес-логика без тестов не проходит. `dotnet test`. 

**Rationale**: принцип VII + constitution testing requirements. 

## R15. Стек и ограничения (конституция + репозиторий)

**Decision**: C#/.NET 10, Minimal API, Docker; `Telegram.Bot`; `IHttpClientFactory`+Polly; EF Core Code First + `TodoistBot.Migrations.Postgres` (PostgreSQL; SQLite local); `IDistributedCache`; Data Protection; Serilog + маскировка; Options `IOptions<T>`; `Nullable=enable`, `TreatWarningsAsErrors=true`; Clean + Vertical Slice; `Result`. **Без новых внешних зависимостей.** Сообщения пользователю RU. Секреты через env/User Secrets. 

**Rationale**: конституция §Технологический стек; уже реализовано в MVP1–3.

## Open unknowns

**None.** Нет `NEEDS CLARIFICATION`. Явно отмечены honesty-примечания: (а) поведение Todoist API v1 при невалидном `project_id` **не верифицировано** вживую, но план не зависит от него (R6); (б) очистка выбора при отвязке — решение плана, не явное требование пользователя (R9); (в) точные формулировки кнопок фиксируются contracts; ранее в спецификации они оставлены на этап планирования. Остальное прочитано из кода/конституции/спецификации; выводы, не проверенные выполнением, помечены.

## Constitution Check re-check (post-design)

Сверка после Phase 1 с принципами конституции v1.2.0:

- **I Clean + Vertical Slice** — новый срез `Todoist/Projects/*`; слои не нарушены; `ITodoistApiClient` — абстракция Application; `User.SelectedProjectId` скаляр в Domain. PASS.
- **II Мультитенантность** — `TelegramUserId` везде; per-user чтение/запись; Todoist только токен пользователя; перепроверка `project_id`; нет чужих проектов. PASS.
- **III Async + race** — async/`CancellationToken`; per-user lock; no POST retry; идемпотентность; last-wins. PASS.
- **IV FSM** — persisted `DialogState`; без изменений; нет in-memory; некорректные callback → `Result`. PASS.
- **V Секреты/OAuth2** — секреты не меняются; `SelectedProjectId` не секрет; очистка при unlink; 401/403/refresh/rate-limit; no leaks; `project_id` callback перепроверяется; no silent Inbox. PASS.
- **VI Result** — новые ошибки через `Result`; no exceptions for flow; no POST retry; RU messages. PASS.
- **VII Качество** — `Nullable`/`TreatWarningsAsErrors`; unit+integration; миграция; изоляция; no `!`/`#pragma`. PASS.
- **Governance** — поправка не нужна; конфликт с MVP3 «только Inbox» разрешён явным уточнением фичи 004 с сохранением обратной совместимости. PASS.

**Итог: PASS. Complexity Tracking пуст.**
