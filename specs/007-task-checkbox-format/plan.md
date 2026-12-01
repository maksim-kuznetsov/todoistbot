# Implementation Plan: Строка задачи — чекбокс вместо эмодзи, приоритет жирным

**Branch**: `007-task-checkbox-format` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/007-task-checkbox-format/spec.md`

## Summary

Фича меняет **представление** строки задачи в `/tasks` (MVP 3 + фичи 004–006); набор задач, порядок, пагинация, фильтрация по проекту, ошибки и изоляция сохраняются. Изменения: (1) из строки убирается номер и эмодзи приоритета; (2) высокий приоритет (`P1`/`P2`) выделяется **жирным** начертанием названия; (3) действие завершения — чекбокс `⬜` в строке; (4) завершённая (в снимке) задача остаётся с `☑️` и возвращается в активные нажатием (Todoist `reopen`); (5) тексты `/help` и `/start` отражают формат.

Технический подход: представление уже формируется как транспортно-нейтральная модель `TelegramRichMessage` (фича 006) с инлайн-действиями (`TelegramRichAction`) внутри параграфа. Добавляется нейтральный инлайн **`TelegramRichBold(string Text)`**, который Bot-слой рендерит в HTML как `<b>…</b>`. Рендерер `TaskListRenderer` перестаёт выводить номер и `PriorityEmoji` (поле `TaskListItem` меняется на `IsBold`) и формирует строку `⬜/☑️ Название · Срок`, где чекбокс — инлайн-действие. Завершение (`close`) сохраняется, добавляется возврат: `TaskCallbackData.BuildReopen` (`td:tasks:reopen:<taskId>`) и метод `ITodoistApiClient.ReopenTaskAsync` (`POST /api/v1/tasks/{id}/reopen`). Единый `CompleteTaskCallbackHandler` обрабатывает оба направления (`⬜`→close, `☑️`→reopen) с сохранением проверки принадлежности и идемпотентности. Fallback (без rich-сообщений) — plain-текст + кнопки `⬜/☑️ <название>` и «Показать ещё».

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004–006.

**Primary Dependencies**: без новых пакетов. Используются существующие: `Telegram.Bot` 22.10.5 (Rich Messages), `Microsoft.Extensions.Options`, `System.Text.Json`, `Serilog`, EF Core 10.

**Storage**: без новых таблиц и миграций. Снимок списка — существующий `ITaskListViewStore` (`IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`). Формат представления не влияет на хранимые данные.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`. Юнит: маппинг приоритета в жирный, строка без номера/эмодзи, чекбокс `⬜/☑️`, `reopen`-сценарии (идемпотентность, 404, rate-limit, чужая задача), `TelegramRichBold`→HTML `<b>` и экранирование, fallback-кнопки, `/help`,`/start`. Интеграция (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`): завершение и возврат end-to-end, обновление сообщения, изоляция; запуск при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram.

**Performance Goals**: как в 006 — 95% первых порций `/tasks` ≤5 секунд, ошибка ≤15 секунд; смена формата не ухудшает показатели.

**Constraints**: rich message — HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах); `<b>` — единственная новая разметка; `callback_data` 1–64 байта (`td:tasks:done:<id>` и `td:tasks:reopen:<id>`); `taskId` — opaque `[A-Za-z0-9_-]` ≤ 40. При неподдержке rich — деградация к plain-тексту + inline-клавиатуре. Секреты и содержимое задач не попадают в callback/логи/постоянное хранилище. Todoist `reopen` — `POST /api/v1/tasks/{id}/reopen`.

**Scale/Scope**: многопользовательский бот; порция 10. Изменяются: `TaskListRenderer` (формат строки), `TaskListView.TaskListItem` (`PriorityEmoji`→`IsBold`), `TelegramRichMessage` (+`TelegramRichBold`), `RichMessageHtmlBuilder` (+`<b>`), `TaskCallbackData` (+reopen), `CompleteTaskCallbackHandler` (двунаправленный toggle), `ITodoistApiClient`/`TodoistApiClient` (+`ReopenTaskAsync`), `TaskErrors`/`CompleteTaskMessages`, `/help`,`/start`; тесты. 0 новых таблиц/миграций/команд/пакетов.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Формат и действия `/tasks` остаются в срезе `Application/Todoist/Tasks`; жирный — нейтральный `TelegramRichBold`; HTML `<b>` формирует Bot. Domain не меняется | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном; проверка принадлежности | `⬜/☑️` работают по снимку владельца (`TaskListView` + `TodoistAccountId`); чужие задачи не показываются/не завершаются/не возвращаются | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | `CloseTaskAsync`/`ReopenTaskAsync` — async с `CancellationToken`; `ITelegramUserLock`/`UpdateRouter` сериализует callback; операции идемпотентны | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше; Result для неожиданного | Новых шагов FSM нет; неожиданное/устаревшее нажатие → RU-сообщение; `DialogStateGuard` не меняется | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | HTML экранирует пользовательский текст; `callback_data` — только `td:tasks:{done\|reopen}:<id>`; токены/содержимое не логируются | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | `ReopenTaskAsync`/`CloseTaskAsync` возвращают `Result`; ошибки маппятся в RU-сообщения; исключения — только инфраструктурные | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает жирный приоритет, чекбоксы, возврат, идемпотентность, fallback, экранирование, изоляцию, `/help`,`/start`; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/task-row-checkbox.md](./contracts/task-row-checkbox.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md), [quickstart.md](./quickstart.md) подтверждают принципы I–VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/007-task-checkbox-format/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── task-row-checkbox.md       # контракт формата строки/действий-чекбоксов
│   └── telegram-rich-message.md   # дополнение нейтральной модели (жирный) + fallback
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
│   │   ├── TelegramRichMessage.cs            # ИЗМЕНЕНО: + TelegramRichBold(string Text) : ITelegramRichInline
│   │   └── ITodoistApiClient.cs              # ИЗМЕНЕНО: + ReopenTaskAsync(accessToken, taskId, ct)
│   ├── Todoist/Tasks/
│   │   ├── Common/
│   │   │   ├── TaskListRenderer.cs           # ИЗМЕНЕНО: строка без номера/эмодзи; чекбокс ⬜/☑️; жирный для P1/P2;
│   │   │   │                                 # IsHighPriority; fallback-подписи ⬜/☑️ <название>
│   │   │   ├── TaskListView.cs               # ИЗМЕНЕНО: TaskListItem.PriorityEmoji → IsBold(bool)
│   │   │   ├── TaskCallbackData.cs           # ИЗМЕНЕНО: + BuildReopen/TryParseReopen (td:tasks:reopen:<id>)
│   │   │   └── TaskErrors.cs                 # ИЗМЕНЕНО: + ReopenFailed, ReopenUncertain (RU)
│   │   └── Complete/
│   │       ├── CompleteTaskCallbackHandler.cs # ИЗМЕНЕНО: двунаправленный toggle (close/reopen), MapError(completed)
│   │       └── CompleteTaskMessages.cs        # ИЗМЕНЕНО: + Reopened/AlreadyActive/ReopenFallback
│   └── Commands/
│       ├── Help/HelpMessages.cs              # ИЗМЕНЕНО: чекбокс ⬜/☑️, жирный приоритет
│       └── Start/StartMessages.cs            # ИЗМЕНЕНО: то же
├── TodoistBot.Bot/
│   └── Messaging/RichMessageHtmlBuilder.cs   # ИЗМЕНЕНО: TelegramRichBold → <b>…</b> (экранирование)
└── TodoistBot.Infrastructure/
    └── Todoist/TodoistApiClient.cs           # ИЗМЕНЕНО: CloseTaskAsync/ReopenTaskAsync через общий ChangeTaskStateAsync
tests/
├── TodoistBot.UnitTests/
│   ├── Tasks/TaskListRendererTests.cs        # ИЗМЕНЕНО: жирный P1/P2, чекбоксы, reopen-действие
│   ├── Tasks/TaskCallbackDataTests.cs        # ИЗМЕНЕНО: + reopen round-trip/валидация
│   ├── Tasks/CompleteTaskCallbackHandlerTests.cs # ИЗМЕНЕНО: + reopen-сценарии
│   ├── Tasks/RichMessageHtmlBuilderTests.cs  # ИЗМЕНЕНО: <b>, экранирование
│   ├── Tasks/TaskTestContext.cs              # ИЗМЕНЕНО: Item без эмодзи, + IsBold
│   ├── Commands/HelpCommandHandlerTests.cs   # ИЗМЕНЕНО: текст справки
│   └── Commands/StartCommandHandlerTests.cs  # ИЗМЕНЕНО: текст /start
└── TodoistBot.IntegrationTests/
    ├── TaskCompletionTests.cs                # ИЗМЕНЕНО: чекбокс + сценарий возврата (reopen)
    ├── TaskListTests.cs                      # ИЗМЕНЕНО: формат без номера/эмодзи
    ├── TaskIsolationTests.cs                 # ИЗМЕНЕНО: кнопка-чекбокс
    └── Infrastructure/RecordingTelegramMessageSender.cs # ИЗМЕНЕНО: Flatten учитывает TelegramRichBold
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Представление `/tasks` остаётся в `Application/Todoist/Tasks`; жирный выражается нейтральным `TelegramRichBold` (Application не зависит от `Telegram.Bot`), а HTML `<b>` и fallback-клавиатуру формирует Bot-слой. Возврат задачи — это та же доменная операция изменения статуса, что и завершение, поэтому оба направления обслуживает один обработчик; `ITodoistApiClient` дополняется `ReopenTaskAsync`. Domain не меняется; новых таблиц/миграций/endpoint-ов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
