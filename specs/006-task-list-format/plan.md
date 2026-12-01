# Implementation Plan: Формат списка задач: компактные строки, приоритет-эмодзи, сортировка по новизне и кнопка в строке

**Branch**: `006-task-list-format` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/006-task-list-format/spec.md`

## Summary

Фича меняет **представление и порядок** списка `/tasks` (MVP 3 + фичи 004/005); набор задач, пагинация, завершение, фильтрация по проекту, ошибки и изоляция сохраняются. Изменения: (1) из строки задачи убирается название проекта (оно уже в заголовке); (2) приоритет выводится цветным эмодзи `🔴/🟠/🔵/⚪` вместо текста `P1–P4` и размещается **перед названием**; (3) действие завершения отображается **эмодзи-кнопкой ✅ прямо в строке задачи**; (4) порядок: сначала задачи **со сроком** (по возрастанию срока), затем **без срока** — по убыванию даты создания (самая новая выше), при равенстве — `P1`→`P4`, затем название.

Технический подход: список `/tasks` отправляется как **Rich Message** (Telegram Bot API 10.1+, поддержана в `Telegram.Bot` 22.10.5 = Bot API 10.5). Rich Messages позволяют размещать интерактивные `<tg-button type="callback_data">` **внутри текста сообщения**; кнопка со `style="link"` выглядит как обычная ссылка без рамки — «красивый эмодзи ✅» в строке задачи. Callback-данные и весь конвейер завершения (`td:tasks:done:<taskId>`, снимок `TaskListView`, `MessageId` из callback) сохраняются. Application остаётся независимым от Telegram: рендерер формирует транспортно-нейтральную модель rich-сообщения, а слой `TodoistBot.Bot` переводит её в rich-message HTML с экранированием пользовательского текста. Для сортировки «новые выше» внешний read-model `TodoistTask` дополняется датой создания (`AddedAt` = `added_at` из Todoist API) — поле read-model, в БД не сохраняется. При недоступности rich-сообщений (старый клиент/ошибка API) отправитель деградирует к прежнему виду: plain-текст + inline-клавиатура с пронумерованными кнопками завершения.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004/005.

**Primary Dependencies**: без новых пакетов. Используется уже подключённый `Telegram.Bot` 22.10.5 (Bot API 10.5: `InputRichMessage`, `RichMessageButton`, `sendRichMessage`, `editMessageText` с `rich_message`). Прочие зависимости (`Microsoft.Extensions.Options`, `System.Text.Json`, `Serilog`, EF Core 10) — без изменений.

**Storage**: без новых таблиц и миграций. Снимок списка — существующий `ITaskListViewStore` (`IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`). Формат представления не влияет на хранимые данные.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions` (юнит: порядок «срок ↑ → новизна ↓ → важность → название», задача без даты создания, рендеринг строки без проекта, приоритет-эмодзи перед названием, привязка действия к задаче, отсутствие нумерованного ряда, пагинация, пусто, ошибки, изоляция, идемпотентность, fallback, HTML-экранирование, отсутствие секретов). `tests/TodoistBot.IntegrationTests` (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`) — end-to-end `/tasks` (формат и порядок) и завершение, обновление сообщения. Интеграционные тесты запускаются при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram и существующим публичным OAuth callback.

**Performance Goals**: как в MVP 3/фиче 005 — 95% первых порций `/tasks` за ≤5 секунд, ошибка ≤15 секунд; смена формата не ухудшает показатели.

**Constraints**: порядок — «со сроком ↑ → без срока (по дате создания ↓), при равенстве — `P1`→`P4` → название» (spec FR-006…FR-009a); источник даты создания — `added_at` Todoist API. Rich message — текст до 32768 UTF-8 символов, до 500 блоков, до 8 кнопок в строке, кнопки `callback_data` 1–64 байта; HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах). Rich Messages требуют поддержки клиентом Bot API 10.1+; при ошибке/неподдержке — деградация к plain-тексту с inline-клавиатурой. Секреты, названия/содержимое задач не попадают в callback, логи и постоянное хранилище. Приватные чаты (Long Polling), `callback_query_mode` по умолчанию → callback приходит с `message` (есть `MessageId`).

**Scale/Scope**: многопользовательский бот; порция по умолчанию 10. Изменяются: `TaskListRenderer` (формат и порядок), read-model `TodoistTask` (+`AddedAt`) и маппинг `TodoistApiClient` (`added_at`); добавляются нейтральная модель rich-сообщения и 2 метода отправителя (`SendRichMessageAsync`, `TryEditRichMessageAsync`) + HTML-билдер и fallback в Bot-слое; 0 новых таблиц, 0 новых команд, 0 новых callback-действий.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Меняются представление и порядок среза `/tasks`; Application формирует нейтральную модель rich-сообщения (без типов `Telegram.Bot`), Bot переводит её в HTML rich message. Domain не меняется; Infrastructure дополняет маппинг Todoist (`added_at`) без новых зависимостей | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном; проверка принадлежности | Формат рендерится в контексте пользователя; callback по-прежнему проверяется по снимку владельца (`TaskListView`) + `TodoistAccountId`; чужие задачи не отображаются и не завершаются | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Отправка/редактирование rich message — async с `CancellationToken`; существующий `ITelegramUserLock`/`UpdateRouter` сериализует команды и callback; завершение идемпотентно | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше, явные переходы, Result для неожиданного | Новых шагов FSM нет; `/tasks` и кнопки остаются stateless; неожиданное/устаревшее нажатие → RU-сообщение; `DialogStateGuard` не меняется | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | Rich-message HTML экранирует пользовательский текст; `callback_data` содержит только `td:tasks:done:<id>` (без секретов/содержимого); заголовки/содержимое задач не логируются; OAuth2/токены не трогаются | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | `TryEditRichMessageAsync` возвращает `Result`; при ошибке rich-сообщения — fallback и/или понятное RU-сообщение; исключения только для инфраструктурных сбоев | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает рендеринг/эмодзи/привязку действия/пагинацию/пусто/ошибки/изоляцию/идемпотентность/fallback/экранирование; `Directory.Build.props` действует; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/task-list-rendering.md](./contracts/task-list-rendering.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md) и [quickstart.md](./quickstart.md) подтверждают принципы I–VII: слои и нейтральная модель — I; проверка владельца и отсутствие чужих данных — II; async/`CancellationToken`/per-user lock — III; отсутствие новых шагов FSM — IV; экранирование и отсутствие секретов/PII — V; `Result` для редактирования и fallback — VI; план тестов — VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/006-task-list-format/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── task-list-rendering.md     # контракт формата списка /tasks
│   └── telegram-rich-message.md   # контракт нейтральной модели ↔ Telegram rich message + fallback
├── checklists/
│   └── requirements.md
├── spec.md
└── tasks.md             # Phase 2 output (/speckit.tasks — НЕ создаётся здесь)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Application/
│   ├── Abstractions/
│   │   ├── TelegramRichMessage.cs            # НОВЫЙ: нейтральная модель насыщенного сообщения
│   │   │                                     # (параграфы, инлайн-элементы, кнопка-строки, стили)
│   │   ├── TelegramButtonStyle.cs            # НОВЫЙ: Default/Primary/Success/Danger/Link
│   │   ├── TodoistTask.cs                    # ИЗМЕНЕНО: + AddedAt (дата создания, added_at)
│   │   └── ITelegramMessageSender.cs         # + SendRichMessageAsync, + TryEditRichMessageAsync
│   ├── Todoist/Tasks/
│       ├── Common/
│       │   ├── TaskListRenderer.cs           # ИЗМЕНЕНО: строка без проекта, приоритет-эмодзи ПЕРЕД названием,
│       │   │                                 # инлайн ✅-действие, «Показать ещё» кнопкой в сообщении,
│       │   │                                 # порядок «срок ↑ → новизна ↓ → важность → название»,
│       │   │                                 # MapAndSort без карты имён проектов
│       │   ├── TaskListView.cs               # ИЗМЕНЕНО: TaskListItem без ProjectName; PriorityLabel→PriorityEmoji
│       │   └── TasksMessages.cs              # при необходимости: тексты пустого списка/подсказок
│       ├── List/
│       │   ├── TasksCommandHandler.cs        # ИЗМЕНЕНО: отправка rich message; обновлённый вызов MapAndSort
│       │   └── TasksPageCallbackHandler.cs   # ИЗМЕНЕНО: редактирование rich message
│       └── Complete/
│           └── CompleteTaskCallbackHandler.cs # ИЗМЕНЕНО: редактирование rich message; отметка «выполнено»
│   └── Commands/
│       ├── Help/HelpMessages.cs              # ИЗМЕНЕНО: упомянуть эмодзи приоритета и действие в строке
│       └── Start/StartMessages.cs            # ИЗМЕНЕНО: то же
├── TodoistBot.Bot/
│   └── Messaging/
│       ├── TelegramMessageSender.cs          # ИЗМЕНЕНО: реализация SendRichMessageAsync/TryEditRichMessageAsync
│       │                                     # (sendRichMessage / editMessageText с rich_message) + fallback
│       └── RichMessageHtmlBuilder.cs         # НОВЫЙ: нейтральная модель → HTML (экранирование) и
│                                             # plain-текст + inline-клавиатура для fallback
├── TodoistBot.Infrastructure/
│   └── Todoist/TodoistApiClient.cs           # ИЗМЕНЕНО: + маппинг added_at → TodoistTask.AddedAt
└── (Domain — без изменений; новых таблиц и миграций нет)
tests/
├── TodoistBot.UnitTests/
│   ├── Tasks/TaskListRendererTests.cs        # ИЗМЕНЕНО: без проекта, эмодзи приоритета, инлайн-действие
│   ├── Tasks/RichMessageHtmlBuilderTests.cs  # НОВЫЙ: HTML-структура, экранирование, стили, лимиты
│   ├── Tasks/TasksCommandHandlerTests.cs     # ИЗМЕНЕНО: ожидает rich-сообщение
│   ├── Tasks/TasksPageCallbackHandlerTests.cs# ИЗМЕНЕНО: редактирование rich-сообщения
│   ├── Tasks/CompleteTaskCallbackHandlerTests.cs # ИЗМЕНЕНО: rich-редактирование, идемпотентность
│   └── TestDoubles/TestDoubles.cs            # ИЗМЕНЕНО: отправитель поддерживает rich-методы
└── TodoistBot.IntegrationTests/
    ├── TaskListTests.cs                      # ИЗМЕНЕНО: формат /tasks
    ├── TasksFilteredByProjectTests.cs        # ИЗМЕНЕНО: заголовок + строки без проекта
    ├── TaskCompletionTests.cs                # ИЗМЕНЕНО: завершение через инлайн-действие
    └── Infrastructure/RecordingTelegramMessageSender.cs # ИЗМЕНЕНО: запись rich-сообщений
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Представление и порядок `/tasks` остаются в срезе `Application/Todoist/Tasks`, но чтобы Application не зависел от `Telegram.Bot`, вводится транспортно-нейтральная модель `TelegramRichMessage` в `Application/Abstractions`; её разбор в HTML `tg-button`/`tg-button-row` и деградацию к inline-клавиатуре выполняет Bot-слой. Дата создания приходит через read-model `TodoistTask` (`Infrastructure` маппит `added_at`); Domain не меняется, новых таблиц/миграций и публичных endpoint-ов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
