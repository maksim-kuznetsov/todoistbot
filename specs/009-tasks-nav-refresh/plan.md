# Implementation Plan: Навигация по страницам, приглушённый срок и кнопка обновления списка

**Branch**: `009-tasks-nav-refresh` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/009-tasks-nav-refresh/spec.md`

## Summary

Фича дорабатывает экран `/tasks`: (1) добавляет переход **назад** по страницам рядом с существующим «Показать ещё»; (2) выводит **срок** задачи (дата/«Без срока») **второстепенным (приглушённым) стилем**, отличным от названия; (3) добавляет кнопку **«Обновить»**, которая заново загружает задачи текущего эффективного проекта и **обновляет то же сообщение**, не плодя сообщения в чате. Набор задач, дерево и порядок (фичи 006–008), фильтрация по проекту (005), формат строки-чекбокса (007), действия завершения/возврата, ошибки, изоляция и заголовок сохраняются.

Технический подход: постраничность переводится на **абсолютную целевую страницу** в callback-данных (`td:tasks:page:<index>`, 0-based — как в выборе проекта `/project`), что делает навигацию идемпотентной и устойчивой к устаревшим/повторным нажатиям; `TaskListRenderer.Render` формирует строку-навигацию («‹ Назад» при наличии предыдущей страницы, «Показать ещё» при наличии следующей) и отдельную строку с кнопкой «Обновить». Нейтральная модель rich-сообщения дополняется инлайн-элементом `TelegramRichMuted(text)` (второстепенный срок), который Bot-слой рендерит как `<i>…</i>`. Загрузка списка (задачи + проекты + эффективный проект + фильтрация + сортировка/дерево) выносится в общий `TaskListLoader`, который переиспользуют `/tasks` и новый `TasksRefreshCallbackHandler`; обновление редактирует существующее сообщение (`TryEditRichMessageAsync`) и перезаписывает снимок под тем же `MessageId`. Отдельного обновления по таймеру нет; обновление выполняется только по нажатию.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004–008.

**Primary Dependencies**: без новых пакетов. Используются существующие: `Telegram.Bot` 22.10.5 (Rich Messages: rich-text `Bold`/`Italic`, `InputRichMessage.Html`, `<tg-button>`), `Microsoft.Extensions.Options`, `System.Text.Json`, `Serilog`, EF Core 10.

**Storage**: без новых таблиц и миграций. Снимок списка — существующий `ITaskListViewStore` (`IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`); в снимке уже есть `PageIndex`, `Items` (развёрнутое дерево), фильтр проекта. Обновление перезаписывает снимок под тем же `MessageId`. Постоянной копии задач нет.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`. Юнит: навигация в рендерере (первая/средняя/последняя/единственная страница; callback-данные страниц; кнопка «Обновить»), приглушённый срок (`TelegramRichMuted` для срока, `TelegramRichBold`/`TelegramRichText` для названия), fallback (кнопки навигации и обновления), `TaskCallbackData` (page/refresh/legacy more), `TasksPageCallbackHandler` (назад/вперёд, клампинг, краевые no-op, устаревший снимок), `TasksRefreshCallbackHandler` (перезагрузка + edit того же сообщения, пусто → уведомление, ошибка → сохранить список, клампинг страницы), `/help`,`/start`. Интеграция (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`): навигация «вперёд‑назад» end-to-end, обновление после изменения задач на стороне Todoist, изоляция; запуск при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram.

**Performance Goals**: как в 006–008 — 95% первых порций `/tasks` и обновлений ≤5 секунд, ошибка ≤15 секунд; навигация по снимку (in-memory) не выполняет сетевых вызовов; обновление выполняет один проход загрузки задач проекта.

**Constraints**: rich message — HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах); срок — нейтральный инлайн `<i>`; `callback_data` 1–64 байта (`td:tasks:page:<N>`, `td:tasks:refresh`, `td:tasks:done:<id>`, `td:tasks:reopen:<id>`, legacy `td:tasks:more`); `taskId` — opaque `[A-Za-z0-9_-]` ≤ 40; индекс страницы — целое 0..totalPages-1; `PageSize` = 20 (без изменений). Секреты и содержимое задач не попадают в callback/логи/постоянное хранилище.

**Scale/Scope**: многопользовательский бот; порция по умолчанию 20 (без изменений). Изменяются: `TelegramRichMessage` (+`TelegramRichMuted`), `RichMessageHtmlBuilder` (`<i>`), `TaskCallbackData` (+page/refresh), `TaskListRenderer` (навигация + приглушённый срок + уведомления), `TasksPageCallbackHandler` (направление), `TasksCommandHandler` (через `TaskListLoader`), `TasksMessages` (+тексты), `CallbackDispatcher` (+refresh), `Application/DependencyInjection`, `HelpMessages`/`StartMessages`; тесты. Новые: `TaskListLoader`, `TasksRefreshCallbackHandler`. 0 новых таблиц/миграций/команд/пакетов.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Навигация, приглушённый срок и обновление — в срезе `Application/Todoist/Tasks`; срок — нейтральный инлайн `TelegramRichMuted`, HTML `<i>` формирует Bot-слой. Domain не меняется | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном | Навигация/обновление работают по снимку владельца (`TelegramUserId` + `MessageId`); обновление — под своим токеном через `TodoistTaskAccess`; чужой снимок недоступен | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Обновление — async с `CancellationToken` и общим таймаутом; выполняется под per-user lock; навигация — чистое чтение снимка; устаревшие/повторные нажатия идемпотентны (абсолютная страница) | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше; Result для неожиданного | Новых шагов FSM нет; устаревшие/неожиданные действия → RU-сообщение; `DialogStateGuard` не меняется | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | `callback_data` без секретов (только индекс страницы/маркер обновления); HTML из нейтральной модели; логи без PII | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | Ошибки обновления/навигации — через `Result` (устаревший снимок, ошибка/таймаут/лимит Todoist); исключений для ожидаемых случаев нет | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает навигацию (границы, раунд-трип), приглушённый срок (rich/fallback), обновление (in-place, пусто, ошибка), идемпотентность, изоляцию; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/tasks-list-navigation.md](./contracts/tasks-list-navigation.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md), [quickstart.md](./quickstart.md) подтверждают принципы I–VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/009-tasks-nav-refresh/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── tasks-list-navigation.md   # контракт навигации (назад/вперёд) и кнопки «Обновить»
│   └── telegram-rich-message.md   # дополнение нейтральной модели: второстепенный срок
├── checklists/
│   └── requirements.md
├── spec.md
└── tasks.md             # Phase 2 output (/speckit.tasks)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Application/
│   ├── Abstractions/
│   │   └── TelegramRichMessage.cs             # ИЗМЕНЕНО: + TelegramRichMuted(string)
│   ├── Commands/
│   │   ├── Help/HelpMessages.cs               # ИЗМЕНЕНО: навигация назад/вперёд + «Обновить» + приглушённый срок
│   │   └── Start/StartMessages.cs             # ИЗМЕНЕНО: то же
│   ├── Routing/
│   │   └── CallbackDispatcher.cs              # ИЗМЕНЕНО: маршрутизация TasksRefreshCallbackHandler
│   ├── DependencyInjection.cs                 # ИЗМЕНЕНО: регистрация TaskListLoader и TasksRefreshCallbackHandler
│   └── Todoist/Tasks/
│       ├── Common/
│       │   ├── TaskCallbackData.cs            # ИЗМЕНЕНО: + BuildPage/TryParsePage, + Refresh (More — legacy)
│       │   ├── TaskListRenderer.cs            # ИЗМЕНЕНО: строка навигации, строка «Обновить»,
│       │   │                                  #   приглушённый срок, RenderNotice для пустого обновления
│       │   └── TaskListLoader.cs              # НОВОЕ: общая загрузка (задачи+проекты+фильтр+дерево)
│       └── List/
│           ├── TasksCommandHandler.cs         # ИЗМЕНЕНО: использует TaskListLoader
│           ├── TasksPageCallbackHandler.cs    # ИЗМЕНЕНО: навигация по абсолютной странице (prev/next)
│           ├── TasksRefreshCallbackHandler.cs # НОВОЕ: обновление на месте по кнопке «Обновить»
│           └── TasksMessages.cs               # ИЗМЕНЕНО: + тексты (первая страница, список обновлён, ошибка обновления)
├── TodoistBot.Bot/
│   └── Messaging/RichMessageHtmlBuilder.cs    # ИЗМЕНЕНО: TelegramRichMuted → <i>…</i>
tests/
├── TodoistBot.UnitTests/
│   ├── Tasks/
│   │   ├── TaskListRendererTests.cs           # ИЗМЕНЕНО: навигация, «Обновить», приглушённый срок, RenderNotice
│   │   ├── TaskCallbackDataTests.cs           # ИЗМЕНЕНО: page/refresh/legacy more
│   │   ├── TasksPageCallbackHandlerTests.cs   # ИЗМЕНЕНО: назад/вперёд, клампинг, краевые no-op
│   │   ├── TasksRefreshCallbackHandlerTests.cs# НОВОЕ: обновление, пусто, ошибка, клампинг, изоляция
│   │   ├── TasksCommandHandlerTests.cs        # ИЗМЕНЕНО: загрузка через TaskListLoader (поведение то же)
│   │   ├── RichMessageHtmlBuilderTests.cs     # ИЗМЕНЕНО: <i> для срока
│   │   └── TaskTestContext.cs                 # ИЗМЕНЕНО: RefreshHandler, Loader; хелперы страниц
│   └── Commands/
│       ├── HelpCommandHandlerTests.cs         # ИЗМЕНЕНО: текст справки
│       └── StartCommandHandlerTests.cs        # ИЗМЕНЕНО: текст /start
└── TodoistBot.IntegrationTests/
    ├── TaskListTests.cs                        # ИЗМЕНЕНО: навигация и обновление end-to-end
    └── TaskIsolationTests.cs                   # ИЗМЕНЕНО: чужие навигация/обновление недоступны
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Вся логика навигации, обновления и форматирования строки — в `Application/Todoist/Tasks` (чистая логика без зависимости от `Telegram.Bot`); HTML формирует Bot-слой (`RichMessageHtmlBuilder`). Общая загрузка списка выносится в `TaskListLoader`, чтобы `/tasks` и обновление использовали один код (без дублирования фильтрации/дерева). Навигация и обновление работают по снимку (`TaskListView`), принадлежащему `TelegramUserId`; новых таблиц/миграций/endpoint-ов/пакетов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
