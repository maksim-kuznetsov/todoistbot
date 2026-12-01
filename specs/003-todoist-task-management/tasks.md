# Tasks: Управление задачами Todoist (MVP 3)

**Input**: Design documents from `/specs/003-todoist-task-management/`

**Prerequisites**: [plan.md](./plan.md) (required), [spec.md](./spec.md) (required), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: Included because конституция проекта (принцип VII) требует юнит- и интеграционные тесты для изменения бизнес-логики. Тесты пишутся до реализации и должны падать до её завершения.

**Organization**: Задачи сгруппированы по пользовательским историям, чтобы каждую можно было реализовать и проверить независимо. Приоритеты: US1 (P1) → US2 (P2) → US3 (P3) → US4 (P4).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: можно выполнять параллельно (разные файлы, нет зависимостей от незавершённых задач)
- **[Story]**: принадлежность к истории (US1–US4); в Setup, Foundational и Polish метки нет
- В описании указан точный путь к файлу

## Path Conventions

Проект — многопроектное решение Clean Architecture:

- `src/TodoistBot.Domain/` — сущности, enum, Result, абстракции (без изменений)
- `src/TodoistBot.Application/` — вертикальные срезы и абстракции
- `src/TodoistBot.Infrastructure/` — HTTP-клиент Todoist, кэш, EF Core
- `src/TodoistBot.Bot/` — Telegram-транспорт, Minimal API, конфигурация
- `tests/TodoistBot.UnitTests/`, `tests/TodoistBot.IntegrationTests/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Подготовка зависимостей и конфигурации, общих для всех историй.

- [X] T001 Добавить пакет `Microsoft.Extensions.Caching.Memory` 11.0.0 в `src/TodoistBot.Infrastructure/TodoistBot.Infrastructure.csproj`
- [X] T002 [P] Создать `TaskManagementOptions` с параметрами PageSize=10, ViewLifetimeMinutes=15, MaxContentLength=500, MaxTitleLength=120, OverallTimeoutSeconds=15 и валидацией в `src/TodoistBot.Application/Configuration/TaskManagementOptions.cs`
- [X] T003 Зарегистрировать `TaskManagementOptions` с валидацией в `src/TodoistBot.Bot/Program.cs`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Общие модели, транспорт, HTTP-клиент, снимок списка и access-сервис, без которых не работает ни одна история.

**⚠️ CRITICAL**: Пока этот этап не завершён, реализация историй не начинается.

- [X] T004 [P] Добавить read-model `TodoistTask`, `TodoistProject`, `TodoistDue` в `src/TodoistBot.Application/Abstractions/` и расширить `ITodoistApiClient` методами списка задач, списка проектов, создания и закрытия; поля и ограничения — `data-model.md`, `TodoistTask.Id`, `TodoistTask.Content`, `TodoistTask.ProjectId`, `TodoistTask.Priority`, `TodoistTask.Due`, `TodoistTask.Checked`, `TodoistTask.IsDeleted`, `TodoistDue.Date`, `TodoistDue.Timezone`, `TodoistDue.IsRecurring`, `TodoistProject.Id`, `TodoistProject.Name`, `TodoistProject.IsInbox`
- [X] T005 [P] Добавить `TelegramSentMessage` и расширить `ITelegramMessageSender` методами отправки с клавиатурой (возвращает MessageId) и безопасного редактирования с `Result` в `src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs` и `src/TodoistBot.Application/Abstractions/TelegramSentMessage.cs`
- [X] T006 [P] Добавить порт `ITaskListViewStore` и модели `TaskListView`, `TaskListItem` в `src/TodoistBot.Application/Todoist/Tasks/Common/`; поля — `data-model.md`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.PageIndex`, `TaskListView.CreatedAtUtc`, `TaskListView.Items`, `TaskListItem.TaskId`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`
- [X] T007 Реализовать `MemoryTaskListViewStore` на `IMemoryCache` с TTL по `TimeProvider` и ключом `tasks:view:{TelegramUserId}:{MessageId}` в `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`; проверка TTL — `data-model.md`, `TaskListView.CreatedAtUtc`
- [X] T008 Реализовать в `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs` чтение активных задач и проектов с курсорной пагинацией, дедупликацией по `id` и маппингом ошибок; контракт — `contracts/todoist-tasks-api.md`
- [X] T009 Реализовать в `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs` создание задачи в Inbox и закрытие задачи с маппингом 400/401/403/404/429/5xx/таймаута; контракт — `contracts/todoist-tasks-api.md`
- [X] T010 Настроить `AddMemoryCache`, регистрацию `ITaskListViewStore` и `DisableForUnsafeHttpMethods()` для POST в `src/TodoistBot.Infrastructure/DependencyInjection.cs`
- [X] T011 Добавить публичный идемпотентный `InvalidateAsync(TelegramUserId)` в `src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs`
- [X] T012 Реализовать `TodoistTaskAccess` с загрузкой привязки, контекстом (токен + `TodoistUserId`), общим таймаутом, однократным refresh при 401 и инвалидацией при повторном 401 в `src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs`
- [X] T013 [P] Создать `TaskErrors`, `TaskMessages` и `TaskContentValidator` (trim, пустой текст, предел 500 графем, сохранение текста после `/`) в `src/TodoistBot.Application/Todoist/Tasks/Common/`; ограничение — `data-model.md`, `TodoistTask.Content`
- [X] T014 [P] Реализовать `TaskCallbackData` для `td:tasks:more` и `td:tasks:done:<taskId>` с проверкой формата и лимита 64 байта в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskCallbackData.cs`; ограничение — `data-model.md`, `TaskListItem.TaskId`
- [X] T015 Реализовать `TaskListRenderer` и маппинг задачи в элемент списка: нормализация названия, срок, проект, P1–P4, ключи сортировки, кнопки и completed-отметка, в `src/TodoistBot.Application/Todoist/Tasks/Common/TaskListRenderer.cs`; поля — `data-model.md`, `TaskListItem.Title`, `TaskListItem.ProjectName`, `TaskListItem.DueText`, `TaskListItem.DueSortKey`, `TaskListItem.PriorityLabel`, `TaskListItem.PrioritySortKey`, `TaskListItem.IsCompleted`, `TodoistTask.Priority`, `TodoistDue.Date`, `TodoistDue.Timezone`, `TodoistProject.IsInbox`
- [X] T016 Расширить `TelegramMessageSender` отправкой с сеткой кнопок и MessageId и безопасным редактированием с `Result` в `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs`
- [X] T017 Обновить `RecordingTelegramMessageSender` и юнит-тестовые двойники под новые методы транспорта и фейковый `ITaskListViewStore`, добавить хелперы для чтения отправленных клавиатур и редактирований в `tests/TodoistBot.IntegrationTests/Infrastructure/RecordingTelegramMessageSender.cs` и `tests/TodoistBot.UnitTests/TestDoubles/TestDoubles.cs`
- [X] T018 [P] Добавить `/add`, `/tasks` в `src/TodoistBot.Application/Routing/BotCommands.cs`, расширить `KnownCommands` в `src/TodoistBot.Application/Routing/DialogStateGuard.cs` и реализовать `ExtractArguments` в `src/TodoistBot.Application/Routing/CommandParser.cs`
- [X] T019 Зарегистрировать `TodoistTaskAccess`, `TaskContentValidator` и `TaskListRenderer` в `src/TodoistBot.Application/DependencyInjection.cs`; store регистрируется в Infrastructure

**Checkpoint**: Общие модели, транспорт, HTTP-клиент, снимок и access-сервис готовы; истории можно реализовывать по приоритету.

---

## Phase 3: User Story 1 — Создание задачи (Priority: P1) 🎯 MVP

**Goal**: Пользователь с активной привязкой создаёт задачу в Inbox через `/add`, получает подтверждение с названием и ссылкой; пустой и слишком длинный текст отклоняются.

**Independent Test**: Привязать аккаунт, отправить `/add Купить молоко` и проверить задачу в Inbox, подтверждение и ссылку; отдельно проверить пустой/длинный текст, `/`-текст, отсутствие привязки, 401/403/429/таймаут и отсутствие дубликата при таймауте.

### Tests for User Story 1 (write first, expect failure)

- [X] T020 [P] [US1] Юнит-тесты `TaskContentValidator` (границы 500, эмодзи, trim, `/`), `CommandParser.ExtractArguments` (`@botname`, пустой, многострочный) и `AddCommandHandler` (пустой текст, 501 символ, `/`-текст, нет привязки, invalid-привязка, успех, 400/401/403/429/таймаут без повтора) в `tests/TodoistBot.UnitTests/Tasks/TaskContentValidatorTests.cs`, `tests/TodoistBot.UnitTests/Routing/CommandParserTests.cs` и `tests/TodoistBot.UnitTests/Tasks/AddCommandHandlerTests.cs`
- [X] T021 [P] [US1] Интеграционные тесты `/add` через WireMock: точный `content`, отсутствие `project_id`, ссылка, 401/403/429/5xx/таймаут, ровно один POST при таймауте в `tests/TodoistBot.IntegrationTests/TaskCreateTests.cs`; контракты — `contracts/bot-commands.md`, `contracts/todoist-tasks-api.md`

### Implementation for User Story 1

- [X] T022 [US1] Создать русские тексты `/add`: успех, пустой текст, слишком длинный, нет привязки, 403, 429, неоднозначный результат, 400 в `src/TodoistBot.Application/Todoist/Tasks/Add/AddMessages.cs`
- [X] T023 [US1] Реализовать `AddCommandHandler`: разбор аргумента, `TaskContentValidator`, `TodoistTaskAccess`, создание с `Content` (`data-model.md`, `TodoistTask.Content`), подтверждение с URL и обработка ошибок без повторов в `src/TodoistBot.Application/Todoist/Tasks/Add/AddCommandHandler.cs`
- [X] T024 [US1] Зарегистрировать `AddCommandHandler` в `src/TodoistBot.Application/DependencyInjection.cs` и добавить подсказку `/add` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs`, `src/TodoistBot.Application/Commands/Start/StartMessages.cs` и `src/TodoistBot.Application/Commands/Unknown/UnknownMessages.cs`; окончательная сверка текстов — T054

**Checkpoint**: US1 полностью функциональна и проверяема без `/tasks` и кнопок завершения.

---

## Phase 4: User Story 2 — Список активных задач (Priority: P2)

**Goal**: `/tasks` показывает активные задачи с названием, проектом, сроком и приоритетом, по 10 за страницу, с кнопкой «Показать ещё» и пустым состоянием.

**Independent Test**: Привязать аккаунт с 12+ задачами (проект/без, срок/без, разные приоритеты), проверить порядок, поля, лимит 10, пагинацию без повторов, последнюю страницу и пустой список.

### Tests for User Story 2 (write first, expect failure)

- [X] T025 [P] [US2] Юнит-тесты `TaskListRenderer`: 10 задач, длинные названия/проекты, P1–P4, сроки, plain text, лимит 4096, кнопки и глобальные номера в `tests/TodoistBot.UnitTests/Tasks/TaskListRendererTests.cs`
- [X] T026 [P] [US2] Юнит-тесты `MemoryTaskListViewStore`: ключ по `TelegramUserId` + `MessageId`, TTL через `TimeProvider`, проверка владельца и `TodoistAccountId` в `tests/TodoistBot.UnitTests/Tasks/MemoryTaskListViewStoreTests.cs`; поля — `data-model.md`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListView.MessageId`, `TaskListView.CreatedAtUtc`
- [X] T027 [P] [US2] Юнит-тесты `TasksCommandHandler`: пустой список, сортировка, проект/«Входящие», «Без срока», 10 задач, несколько страниц, 401/403/429/5xx, отсутствие привязки в `tests/TodoistBot.UnitTests/Tasks/TasksCommandHandlerTests.cs`; поля — `data-model.md`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`
- [X] T028 [P] [US2] Юнит-тесты `TasksPageCallbackHandler`: следующая страница, последняя страница, истёкший снимок, чужой владелец, смена аккаунта, ошибка редактирования в `tests/TodoistBot.UnitTests/Tasks/TasksPageCallbackHandlerTests.cs`
- [X] T029 [P] [US2] Интеграционные тесты `/tasks` и «Показать ещё» через WireMock: поля, порядок, пагинация, пустой список, проекты и ошибки в `tests/TodoistBot.IntegrationTests/TaskListTests.cs`; контракт — `contracts/bot-commands.md`

### Implementation for User Story 2

- [X] T030 [US2] Создать русские тексты списка: заголовок, пустое состояние, диапазон страниц, 403, 429, недоступность, устаревший снимок в `src/TodoistBot.Application/Todoist/Tasks/List/TasksMessages.cs`
- [X] T031 [US2] Реализовать `TasksCommandHandler`: загрузка всех активных задач и проектов через `TodoistTaskAccess`, дедупликация, сортировка, построение снимка, отправка первой страницы и сохранение view в `src/TodoistBot.Application/Todoist/Tasks/List/TasksCommandHandler.cs`; поля — `data-model.md`, `TaskListView.Items`, `TaskListItem.DueSortKey`, `TaskListItem.PrioritySortKey`, `TaskListItem.Title`, `TaskListItem.TaskId`
- [X] T032 [US2] Реализовать `TasksPageCallbackHandler`: загрузка снимка, проверка владельца и аккаунта, переход к следующей странице, редактирование сообщения и обработка промаха/ошибок в `src/TodoistBot.Application/Todoist/Tasks/List/TasksPageCallbackHandler.cs`; поля — `data-model.md`, `TaskListView.PageIndex`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`
- [X] T033 [US2] Добавить маршрутизацию `td:tasks:more` и обновить fallback-текст в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`
- [X] T034 [US2] Зарегистрировать `TasksCommandHandler` и `TasksPageCallbackHandler` в `src/TodoistBot.Application/DependencyInjection.cs`, добавить подсказку `/tasks` в `src/TodoistBot.Application/Commands/Help/HelpMessages.cs`, `src/TodoistBot.Application/Commands/Start/StartMessages.cs` и `src/TodoistBot.Application/Commands/Unknown/UnknownMessages.cs` и обновить сборку зависимостей в `tests/TodoistBot.UnitTests/Routing/UpdateRouterTests.cs`; окончательная сверка текстов — T054

**Checkpoint**: US2 работает независимо: список, страницы и пустое состояние проверяются без завершения задач.

---

## Phase 5: User Story 3 — Завершение задачи (Priority: P3)

**Goal**: У каждой задачи в списке есть кнопка «Выполнить N»; нажатие закрывает задачу, обновляет сообщение и идемпотентно обрабатывает повторные/устаревшие нажатия.

**Independent Test**: Открыть `/tasks`, нажать «Выполнить» у задачи, проверить закрытие в Todoist и обновление сообщения; повторно нажать старую кнопку, закрыть задачу в другом клиенте и проверить 404, истёкший снимок и чужой/подделанный `taskId`.

### Tests for User Story 3 (write first, expect failure)

- [X] T035 [P] [US3] Юнит-тесты `TaskCallbackData` (формат, длина ≤64, недопустимый `taskId`) и `CompleteTaskCallbackHandler`: успех, повтор, 404, подделанный/чужой `taskId`, истёкший снимок, смена аккаунта, 401/403/429/таймаут, ошибка редактирования, отсутствие второго close в `tests/TodoistBot.UnitTests/Tasks/TaskCallbackDataTests.cs` и `tests/TodoistBot.UnitTests/Tasks/CompleteTaskCallbackHandlerTests.cs`
- [X] T036 [P] [US3] Интеграционные тесты завершения через WireMock: 204, повторная кнопка, 404, 401/403/429/5xx, обновление сообщения и идемпотентность в `tests/TodoistBot.IntegrationTests/TaskCompletionTests.cs`; контракт — `contracts/bot-commands.md`

### Implementation for User Story 3

- [X] T037 [US3] Создать русские тексты завершения: успех, уже выполнена, не найдена, устаревший снимок, 401/403/429/неоднозначный результат в `src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskMessages.cs`
- [X] T038 [US3] Реализовать `CompleteTaskCallbackHandler`: загрузка снимка, проверка владельца/аккаунта, поиск `TaskListItem.TaskId`, ранний ответ для `TaskListItem.IsCompleted`, close, 404, обновление снимка и редактирование сообщения в `src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs`; поля — `data-model.md`, `TaskListView.TodoistAccountId`, `TaskListItem.TaskId`, `TaskListItem.IsCompleted`
- [X] T039 [US3] Добавить маршрутизацию `td:tasks:done:<taskId>` в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`
- [X] T040 [US3] Зарегистрировать `CompleteTaskCallbackHandler` в `src/TodoistBot.Application/DependencyInjection.cs` и обновить сборку зависимостей в `tests/TodoistBot.UnitTests/Routing/UpdateRouterTests.cs`

**Checkpoint**: US3 работает поверх US2: кнопка закрывает задачу, сообщение обновляется, повторные нажатия безопасны.

---

## Phase 6: User Story 4 — Ошибки, изоляция и устойчивость (Priority: P4)

**Goal**: Все ожидаемые отказы дают понятные русские ответы, привязка корректно инвалидируется, чужие задачи недоступны, секреты и содержимое задач не попадают в логи, действия одного пользователя сериализуются.

**Independent Test**: Прогнать матрицу отказов (нет привязки, 401/отозванный доступ, 403, 429, таймаут, 5xx, подделанная кнопка, смена аккаунта, одновременные действия) и проверить отсутствие доступа к чужим задачам, отсутствие PII/секретов в логах и консистентное состояние.

### Tests for User Story 4 (write first, expect failure)

- [X] T041 [P] [US4] Юнит-тесты `TodoistTaskAccess`: нет привязки, invalid, успешный refresh после 401, неудачный refresh → invalid, повторный 401 → invalid, 403 без refresh, общий таймаут в `tests/TodoistBot.UnitTests/Tasks/TodoistTaskAccessTests.cs`
- [X] T042 [P] [US4] Юнит-тесты изоляции задач: разные пользователи, разные `MessageId`, подделанный `taskId`, смена `TodoistAccountId`, отсутствие пересечения снимков в `tests/TodoistBot.UnitTests/Tenancy/TaskIsolationTests.cs`; поля — `data-model.md`, `TaskListView.OwnerTelegramUserId`, `TaskListView.TodoistAccountId`, `TaskListItem.TaskId`
- [X] T043 [P] [US4] Интеграционные тесты отказов: 401 с успешным refresh, 401 с invalid_grant → binding Invalid, 403, 429, таймаут, 5xx, недоступность Todoist, понятные русские ответы в `tests/TodoistBot.IntegrationTests/TaskFailureTests.cs`
- [X] T044 [P] [US4] Интеграционные тесты изоляции и параллелизма: два пользователя, одновременные `/add`, `/tasks`, завершение, отсутствие доступа к чужим задачам, сериализация одного пользователя в `tests/TodoistBot.IntegrationTests/TaskIsolationTests.cs`
- [X] T045 [P] [US4] Интеграционные тесты приватности логов: отсутствие токенов, `Bearer`, названий/содержимого задач, проектов, сроков, URL и `taskId` в `tests/TodoistBot.IntegrationTests/TaskLogsPrivacyTests.cs`

### Implementation for User Story 4

- [X] T046 [US4] Дополнить `TaskErrors`, `TaskMessages`, `AddMessages`, `TasksMessages`, `CompleteTaskMessages` едиными русскими сообщениями для 401/403/429/таймаута/5xx/400/404 без технических деталей в `src/TodoistBot.Application/Todoist/Tasks/`
- [X] T047 [US4] Довести `TodoistTaskAccess` до полного сценария 401: refresh один раз, повтор операции, инвалидация при неудаче/повторе, идемпотентный `InvalidateAsync` в `src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs` и `src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs`
- [X] T048 [US4] Расширить `SensitiveDataDestructuringPolicy` именами `content`, `taskcontent`, `tasktitle`, `projectname`, `duedate` в `src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs` и обновить `tests/TodoistBot.UnitTests/Logging/SensitiveDataDestructuringPolicyTests.cs`
- [X] T049 [US4] Провести аудит логирования в срезах и `TodoistApiClient`: логировать только `TelegramUserId`, тип операции, результат, длительность и количества; убрать названия, проекты, сроки, URL и тела ошибок в `src/TodoistBot.Application/Todoist/Tasks/` и `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`
- [X] T050 [US4] Добавить/обновить тесты `DialogStateGuard` для `/add`, `/tasks`, отмены ожиданий MVP 2 и сброса неожиданного состояния в `tests/TodoistBot.UnitTests/Routing/DialogStateGuardTests.cs`
- [X] T051 [US4] Добавить проверку `TaskListView.TodoistAccountId` против активной привязки в обработчиках страницы и завершения, чтобы старые кнопки после перепривязки не действовали в `src/TodoistBot.Application/Todoist/Tasks/List/TasksPageCallbackHandler.cs` и `src/TodoistBot.Application/Todoist/Tasks/Complete/CompleteTaskCallbackHandler.cs`
- [X] T052 [US4] Добавить тесты маршрутизации команд и callback-ов и обновить сборку зависимостей `CallbackDispatcher` в `tests/TodoistBot.UnitTests/Routing/UpdateRouterTests.cs` и `tests/TodoistBot.UnitTests/TestDoubles/TestDoubles.cs`

**Checkpoint**: Матрица отказов, изоляция, приватность и конкурентность подтверждены тестами; все сообщения на русском.

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Документация, справка, финальная проверка качества и безопасности.

- [X] T053 [P] Обновить `README.md`: команды `/add`, `/tasks`, сценарии, архитектура срезов, настройки `Tasks` и ограничения MVP 3
- [X] T054 [P] Финализировать `HelpMessages`, `StartMessages`, `UnknownMessages` и fallback `CallbackDispatcher` с учётом `/add`, `/tasks` и состояния привязки в `src/TodoistBot.Application/Commands/` и `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`
- [X] T055 Запустить `dotnet build -warnaserror` и `dotnet test tests/TodoistBot.UnitTests`, исправить предупреждения и падения в `TodoistBot.slnx`
- [X] T056 Запустить интеграционные тесты с `RUN_INTEGRATION_TESTS=1` и исправить расхождения с WireMock/Testcontainers в `tests/TodoistBot.IntegrationTests/`
- [X] T057 Пройти [quickstart.md](./quickstart.md): ручные сценарии, замеры времени, проверка логов и изоляции; зафиксировать результаты
- [X] T058 Провести финальный security-review по `specs/003-todoist-task-management/quickstart.md` и исходникам `src/TodoistBot.Application/Todoist/Tasks/`: длины callback ≤64, отсутствие секретов/PII в логах и кэше, отсутствие задач в БД, отсутствие новых миграций, проверка `TaskListView.TodoistAccountId`
- [X] T059 Выполнить очистку и рефакторинг общих сообщений/маппинга без изменения поведения в `src/TodoistBot.Application/Todoist/Tasks/`
- [X] T060 Финально проверить сборку, юнит- и интеграционные тесты и соответствие конституции v1.2.0 по `TodoistBot.slnx`, `tests/` и `specs/003-todoist-task-management/plan.md`

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей, начинается сразу.
- **Foundational (Phase 2)**: зависит от Setup; **блокирует все истории**.
- **US1 (Phase 3)**: после Foundational; не зависит от US2/US3.
- **US2 (Phase 4)**: после Foundational; использует общий рендерер и снимок; не зависит от US1.
- **US3 (Phase 5)**: после Foundational и US2 (кнопки создаются в списке); использует общий снимок.
- **US4 (Phase 6)**: после US1–US3 для полной матрицы отказов; отдельные проверки доступа можно начинать после Foundational.
- **Polish (Phase 7)**: после всех выбранных историй.

### User Story Dependencies

- **US1 (P1)**: независима; даёт MVP «создать задачу».
- **US2 (P2)**: независима от US1; даёт обзор задач и кнопки.
- **US3 (P3)**: зависит от US2 на уровне пользовательского сценария (нужен список с кнопками), но использует общие Foundational-компоненты.
- **US4 (P4)**: cross-cutting; проверяет US1–US3 и добавляет недостающую обработку отказов/приватности.

### Within Each User Story

- Сначала тесты (должны падать), затем сообщения, затем реализация, затем регистрация в DI и интеграционные проверки.
- Модели/сообщения — до обработчиков; обработчики — до маршрутизации и DI.
- После каждого этапа — checkpoint и независимая проверка.

### Parallel Opportunities

- Setup: T001 и T002 параллельны; T003 после T002.
- Foundational: T004, T005, T006, T013, T014, T018 параллельны; T008/T009 — один файл, последовательно; T007 зависит от T006; T012 зависит от T011; T015 зависит от T006.
- US1: T020 и T021 параллельны; T022 → T023 → T024.
- US2: T025–T029 параллельны; T030 → T031/T032; T033 → T034.
- US3: T035 и T036 параллельны; T037 → T038 → T039 → T040.
- US4: T041–T045 параллельны; T046–T052 — последовательные исправления по результатам.
- Polish: T053 и T054 параллельны; T055 → T056 → T057 → T058 → T059 → T060.

---

## Parallel Example: User Story 1

```text
T020 Юнит-тесты AddCommandHandler в tests/TodoistBot.UnitTests/Tasks/AddCommandHandlerTests.cs
T021 Интеграционные тесты /add в tests/TodoistBot.IntegrationTests/TaskCreateTests.cs
```

## Parallel Example: User Story 2

```text
T025 Тесты TaskListRenderer
T026 Тесты MemoryTaskListViewStore
T027 Тесты TasksCommandHandler
T028 Тесты TasksPageCallbackHandler
T029 Интеграционные тесты /tasks
```

## Parallel Example: User Story 3

```text
T035 Тесты CompleteTaskCallbackHandler
T036 Интеграционные тесты завершения
```

## Parallel Example: User Story 4

```text
T041 Тесты TodoistTaskAccess
T042 Юнит-тесты изоляции
T043 Интеграционные тесты отказов
T044 Интеграционные тесты изоляции и параллелизма
T045 Интеграционные тесты приватности логов
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1: Setup (T001–T003).
2. Phase 2: Foundational (T004–T019) — обязательно.
3. Phase 3: US1 (T020–T024).
4. **STOP and VALIDATE**: `/add` создаёт задачу в Inbox, подтверждает название и ссылку, отклоняет пустой/длинный текст, не дублирует при таймауте.
5. Демонстрация MVP.

### Incremental Delivery

1. Setup + Foundational → инфраструктура задач готова.
2. US1 → независимая проверка → демо (MVP).
3. US2 → проверка списка/пагинации → демо.
4. US3 → проверка завершения/идемпотентности → демо.
5. US4 → матрица отказов, изоляция, приватность → допуск к ревью.
6. Polish → документация, справка, финальные прогоны.

### Parallel Team Strategy

- После Foundational:
  - Developer A: US1 (Add).
  - Developer B: US2 (List).
  - Developer C: US4-тесты, не зависящие от UI (Access, isolation, logs).
- US3 начинается после US2 или параллельно с ней, если снимок/рендерер уже готовы.
- US4-исправления и Polish — после интеграции историй.

---

## Notes

- [P] — разные файлы и отсутствие зависимостей от незавершённых задач.
- Тесты включены, потому что конституция (принцип VII) требует их для изменения бизнес-логики.
- Данные задач не сохраняются в БД; `data-model.md` — канонический источник полей и ограничений.
- Все пользовательские сообщения — на русском; токены, названия/содержимое задач, проекты и сроки не логируются.
- После каждого checkpoint проверяйте независимость истории и отсутствие регрессий MVP 1–2.

---

## Execution Notes

- Реализация и автоматизированные проверки завершены: `dotnet build -warnaserror` — без предупреждений; юнит-тесты — 168/168; интеграционные — 30/30.
- T057: автоматизированные эквиваленты сценариев, проверка логов, изоляции и таймаутов пройдены. Ручной прогон с реальным Telegram-ботом и живым аккаунтом Todoist, а также замеры на реальной сети остаются за приёмкой.
- T058: новых таблиц и миграций нет; callback-данные ограничены 64 байтами; тест приватности логов подтверждает отсутствие токенов, названий задач, проектов и сроков в логах.

