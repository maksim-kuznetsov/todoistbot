# Implementation Plan: Управление задачами Todoist (MVP 3)

**Branch**: `003-todoist-task-management` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/003-todoist-task-management/spec.md`

## Summary

Третий инкремент добавляет базовое управление задачами Todoist поверх уже готовой OAuth2-привязки MVP 2. Пользователь создаёт задачу в Inbox командой `/add <текст>`, просматривает активные задачи командой `/tasks` с постраничным выводом и завершает задачу inline-кнопкой «Выполнить». Все операции выполняются только от имени активной привязки текущего `TelegramUserId`, источник истины — Todoist, локальная БД задач не дублирует.

Технический подход: новые вертикальные срезы в `TodoistBot.Application` (`Todoist/Tasks/Add`, `List`, `Complete`, общий `Common`), расширение `ITodoistApiClient` методами списка задач, списка проектов, создания и закрытия задачи, расширение Telegram-транспорта отправкой и редактированием сообщений с клавиатурой. Снимок списка на время просмотра хранится в `IMemoryCache` (TTL 15 минут, ключ по `TelegramUserId` и `MessageId`), чтобы кнопки «Показать ещё» и «Выполнить» работали без повторной загрузки и без сохранения задач в БД. Новые таблицы и миграции не требуются. Все HTTP-вызовы асинхронны, с `CancellationToken`, общим таймаутом и политиками устойчивости; POST-запросы создания и завершения не ретраятся автоматически, чтобы исключить дубликаты. Ожидаемые ошибки возвращаются через `Result<T>` и сопровождаются понятными русскими сообщениями.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–2.

**Primary Dependencies**: `Telegram.Bot` 22.10.5 (существующая), `Microsoft.Extensions.Http.Resilience` 11.0.1 (существующая), `Microsoft.Extensions.Caching.Memory` 11.0.0 (новая, для снимка списка), `Microsoft.Extensions.Options`, `System.Text.Json` (в составе framework), `Serilog.AspNetCore` 11.0.0, Entity Framework Core 10.0.15. Новых внешних сервисов нет.

**Storage**: Новых таблиц и миграций нет. Используются существующие `Users` и `TodoistBindings` из MVP 1–2. Задачи, проекты, сроки и приоритеты в БД не сохраняются. Снимок списка — краткоживущий `IMemoryCache` (TTL по умолчанию 15 минут, ключ `tasks:view:{TelegramUserId}:{MessageId}`); он не переживает перезапуск и при промахе пользователь получает предложение обновить `/tasks`.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions` для юнит-тестов срезов, рендерера, валидации, callback-ов и изоляции; существующий `tests/TodoistBot.IntegrationTests` (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`) для проверки HTTP-контракта Todoist, 401/403/429/таймаутов, идемпотентности, отсутствия дубликатов и отсутствия содержимого задач в логах. Интеграционные тесты запускаются при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: Кроссплатформенный серверный процесс .NET 10 в Docker-образе; Telegram Long Polling; публичный OAuth callback MVP 2 остаётся без изменений.

**Project Type**: Long-running web-service (Minimal API) с фоновым потребителем Telegram и существующим публичным OAuth callback.

**Performance Goals**: 95% успешных `/add` подтверждаются в чате за ≤5 секунд; 95% запросов `/tasks` показывают первую порцию за ≤5 секунд; 95% нажатий «Выполнить» отражаются в чате и Todoist за ≤5 секунд; в любом случае пользователь получает понятный ответ не позднее 15 секунд (общий таймаут операции).

**Constraints**: Для детерминированного порядка, заданного спецификацией, `/tasks` загружает все активные задачи пользователя постранично (лимит Todoist 200 за страницу) и сортирует их в памяти; это осознанный компромисс, задокументированный в [research.md](./research.md). Показывается 10 задач за порцию. Название задачи — до 500 видимых символов. Inline-callback ограничен 64 байтами, текст сообщения — 4096 символами. POST-запросы Todoist не ретраятся автоматически (`DisableForUnsafeHttpMethods`), GET-запросы ретраятся. Токены и содержимое задач не попадают в логи, callback-данные и БД.

**Scale/Scope**: Многопользовательский бот; типичный аккаунт — десятки–сотни активных задач, край — несколько тысяч (загрузка может занять больше времени и завершится понятным сообщением при таймауте). 2 новые команды (`/add`, `/tasks`), 2 новых callback-действия (`more`, `done`), 4 новые HTTP-операции Todoist (список задач, список проектов, создание, закрытие), 1 краткоживущий снимок списка, 0 новых таблиц.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь, сценарии как срезы | Новые срезы `Todoist/Tasks/Add`, `List`, `Complete` и общий `Common` — в Application; HTTP-адаптер и кэш — в Infrastructure; Telegram-транспорт — в Bot. Domain не получает зависимостей и новых сущностей; меняется только Application/Infrastructure/Bot | PASS |
| II. Мультитенантность и изоляция | Каждый запрос несёт `TelegramUserId`; выборки по владельцу; только авторизация конкретного пользователя | Каждая команда и callback получают `TelegramUserId` из профиля; токен берётся только через `TodoistTokenManager`; снимок списка ключуется `TelegramUserId` + `MessageId`; завершение проверяет, что `taskId` есть в снимке этого пользователя; глобального клиента/токена нет | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Все вызовы асинхронны и принимают `CancellationToken`; общий таймаут операции; существующий `ITelegramUserLock` в `UpdateRouter` сериализует команды и callback-и одного пользователя; снимки разных пользователей независимы; статического изменяемого состояния нет | PASS |
| IV. Персистентный FSM | Состояние диалога в БД, явные переходы, Result для неожиданных шагов | Новых шагов FSM нет: `/add` требует текст в том же сообщении, список и завершение не переводят диалог в ожидание. `DialogStateGuard` расширяется известными командами `/add`, `/tasks`; неожиданное состояние по-прежнему сбрасывается сообщением. Снимок списка — не состояние диалога, а краткоживущее представление | PASS |
| V. Безопасность и жизненный цикл авторизации | Секреты только в защищённом виде, 401 → недействительная привязка, запрет секретов и персональных данных в логах | Токены не покидают `TodoistTokenManager`; при 401 выполняется однократное продление, при неудаче привязка помечается недействительной; callback-данные содержат только тип действия и ID задачи; заголовки/содержимое задач и проектов не логируются; URL задачи формируется по официальному формату Todoist | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | HTTP-клиент возвращает `Result` для 400/401/403/404/429/5xx/таймаутов; транспорт редактирования сообщения возвращает `Result`; валидация текста и промахи снимка — через `Result`; исключения остаются для инфраструктурных сбоев | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит- и интеграционные тесты | `Directory.Build.props` действует; план покрывает срезы, рендерер, валидацию, callback-идемпотентность, изоляцию, HTTP-контракт, 401/403/429/таймауты, отсутствие дубликатов и PII в логах. Миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/bot-commands.md](./contracts/bot-commands.md), [contracts/todoist-tasks-api.md](./contracts/todoist-tasks-api.md) и [quickstart.md](./quickstart.md) подтверждают: слои и зависимости — принцип I; изоляция по `TelegramUserId` и проверка задачи по снимку — принцип II; общий таймаут, отмена и существующая блокировка — принцип III; отсутствие новых шагов FSM и корректный guard — принцип IV; токен-менеджер, инвалидация при 401 и запрет PII в логах — принцип V; Result-контракты — принцип VI; план тестов — принцип VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/003-todoist-task-management/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── bot-commands.md
│   └── todoist-tasks-api.md
├── checklists/
│   └── requirements.md
├── spec.md
└── tasks.md             # Phase 2 output (/speckit.tasks — НЕ создаётся здесь)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Domain/
│   ├── Entities/                             # без изменений: User, TodoistBinding
│   ├── Enums/                                # без изменений: DialogState, TodoistBindingStatus
│   ├── Abstractions/                         # без изменений: репозитории с фильтром по владельцу
│   └── Results/                              # без изменений: Result, Error
├── TodoistBot.Application/
│   ├── Abstractions/
│   │   ├── ITodoistApiClient.cs              # + GetActiveTasksAsync, GetProjectsAsync, CreateTaskAsync, CloseTaskAsync
│   │   ├── TodoistTask.cs                    # НОВЫЙ: read-model задачи Todoist
│   │   ├── TodoistProject.cs                 # НОВЫЙ: read-model проекта
│   │   ├── TodoistDue.cs                     # НОВЫЙ: срок (дата/время/часовой пояс)
│   │   ├── ITelegramMessageSender.cs         # + отправка с клавиатурой и возвратом MessageId, + Result-редактирование
│   │   ├── TelegramSentMessage.cs            # НОВЫЙ: транспортно-независимый MessageId
│   │   └── ITaskListViewStore.cs             # НОВЫЙ: порт краткоживущего снимка списка
│   ├── Configuration/
│   │   └── TaskManagementOptions.cs          # НОВЫЙ: PageSize, ViewLifetime, MaxContentLength, MaxTitleLength, OverallTimeout
│   ├── Todoist/Tasks/
│   │   ├── Common/
│   │   │   ├── TaskCallbackData.cs           # НОВЫЙ: разбор/сборка td:tasks:*
│   │   │   ├── TaskContentValidator.cs       # НОВЫЙ: trim, пустой текст, предел 500 символов
│   │   │   ├── TaskErrors.cs                 # НОВЫЙ: коды и русские сообщения ошибок задач
│   │   │   ├── TaskListView.cs               # НОВЫЙ: снимок списка (владелец, MessageId, страница, элементы)
│   │   │   ├── TaskListItem.cs               # НОВЫЙ: элемент снимка
│   │   │   ├── TaskListRenderer.cs           # НОВЫЙ: текст и клавиатура страницы
│   │   │   ├── TodoistTaskAccess.cs          # НОВЫЙ: токен + 401 refresh/инвалидация + общий таймаут + контекст (токен, TodoistUserId)
│   │   │   └── TaskMessages.cs               # НОВЫЙ: общие русские тексты
│   │   ├── Add/
│   │   │   ├── AddCommandHandler.cs          # НОВЫЙ: /add
│   │   │   └── AddMessages.cs                # НОВЫЙ
│   │   ├── List/
│   │   │   ├── TasksCommandHandler.cs        # НОВЫЙ: /tasks
│   │   │   ├── TasksPageCallbackHandler.cs   # НОВЫЙ: «Показать ещё»
│   │   │   └── TasksMessages.cs              # НОВЫЙ
│   │   └── Complete/
│   │       ├── CompleteTaskCallbackHandler.cs # НОВЫЙ: «Выполнить»
│   │       └── CompleteTaskMessages.cs        # НОВЫЙ
│   ├── Routing/
│   │   ├── BotCommands.cs                    # + Add, Tasks
│   │   ├── CallbackDispatcher.cs             # + маршрутизация td:tasks:more и td:tasks:done, обновлённый fallback
│   │   ├── CommandParser.cs                  # + ExtractArguments
│   │   └── DialogStateGuard.cs               # + /add, /tasks в KnownCommands
│   ├── Commands/Help/HelpMessages.cs         # + /add, /tasks
│   ├── Commands/Start/StartMessages.cs       # + подсказки про /add, /tasks при активной привязке
│   ├── Commands/Unknown/UnknownMessages.cs   # + /add, /tasks в списке доступных
│   └── DependencyInjection.cs                # регистрация срезов, access-сервиса, рендерера
├── TodoistBot.Infrastructure/
│   ├── Caching/MemoryTaskListViewStore.cs    # НОВЫЙ: IMemoryCache, TTL по TimeProvider, ключ по пользователю и сообщению
│   ├── Todoist/TodoistApiClient.cs           # + tasks/projects/create/close, DTO, маппинг ошибок
│   ├── DependencyInjection.cs                # + AddMemoryCache, store, DisableForUnsafeHttpMethods
│   └── Persistence/                          # без изменений и без новых миграций
└── TodoistBot.Bot/
    ├── Messaging/TelegramMessageSender.cs    # + отправка с клавиатурой и MessageId, + безопасное редактирование
    ├── Logging/SensitiveDataDestructuringPolicy.cs # + content/tasktitle/projectname/duedate
    └── Program.cs                            # + регистрация TaskManagementOptions
tests/
├── TodoistBot.UnitTests/
│   ├── Tasks/AddCommandHandlerTests.cs
│   ├── Tasks/TasksCommandHandlerTests.cs
│   ├── Tasks/TasksPageCallbackHandlerTests.cs
│   ├── Tasks/CompleteTaskCallbackHandlerTests.cs
│   ├── Tasks/TaskContentValidatorTests.cs
│   ├── Tasks/TaskListRendererTests.cs
│   ├── Tasks/MemoryTaskListViewStoreTests.cs
│   ├── Tasks/TaskCallbackDataTests.cs
│   ├── Tasks/TodoistTaskAccessTests.cs
│   ├── Routing/CommandParserTests.cs
│   ├── Routing/UpdateRouterTests.cs          # обновить сборку CallbackDispatcher с новыми обработчиками
│   ├── Tenancy/TaskIsolationTests.cs
│   └── TestDoubles/TestDoubles.cs            # + fake store, обновлённый отправитель
└── TodoistBot.IntegrationTests/
    ├── TaskListTests.cs
    ├── TaskCreateTests.cs
    ├── TaskCompletionTests.cs
    ├── TaskFailureTests.cs
    ├── TaskIsolationTests.cs
    ├── TaskLogsPrivacyTests.cs
    └── Infrastructure/RecordingTelegramMessageSender.cs # + MessageId, клавиатуры, редактирование
```

**Structure Decision**: Сохраняется Clean Architecture и вертикальные срезы MVP 1–2. Новые сценарии группируются в `Application/Todoist/Tasks/<сценарий>/`, общая логика задач — в `Todoist/Tasks/Common`. Domain остаётся без изменений и внешних зависимостей: задачи Todoist — внешняя read-model, а не локальная сущность БД. Infrastructure получает HTTP-адаптер и in-memory снимок, Bot — расширение Telegram-транспорта. Новых публичных endpoint-ов и миграций нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
