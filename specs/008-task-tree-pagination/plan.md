# Implementation Plan: Дерево вложенных задач и увеличенная страница списка

**Branch**: `008-task-tree-pagination` | **Date**: 2026-12-01 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/008-task-tree-pagination/spec.md`

## Summary

Фича меняет **представление списка** `/tasks`: вложенные задачи отображаются деревом (подзадача — под родителем с отступом по уровню вложенности, обход «в глубину»), а размер порции по умолчанию увеличивается (10 → 20), чтобы уменьшить число страниц. Набор задач, порядок задач одного уровня (фичи 006/007), фильтрация по проекту (005), формат строки-чекбокса (007), действия завершения/возврата, ошибки, изоляция и заголовок сохраняются.

Технический подход: read-model `TodoistTask` дополняется необязательным `ParentId` (Todoist `parent_id`). `TaskListRenderer.MapAndSort` вместо плоской сортировки строит дерево в рамках уже отфильтрованного набора: определяет корней (нет родителя / родитель отсутствует в наборе / цикл), сортирует задачи каждого уровня существующим компаратором (срок ↑ → без срока новые ↓; при равенстве — `P1`→`P4`, затем название, затем `TaskId`) и обходит дерево в глубину, присваивая элементу `TaskListItem.Depth`. Рендер добавляет отступ (неразрывные пробелы `\u00A0` × уровень) перед чекбоксом; жирный приоритет и инлайн-действия не меняются. Порог `PageSize` (по умолчанию 20) и новый `TreeIndentSize` живут в `TaskManagementOptions`; `TasksPageCallbackHandler` не меняет логику пагинации. Fallback (plain-текст + кнопки) сохраняет отступы и порядок. Циклы/самородитель и очень большая глубина обрабатываются безопасно (задачи не теряются, отступ ограничивается).

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`), как в MVP 1–3 и фичах 004–007.

**Primary Dependencies**: без новых пакетов. Используются существующие: `Telegram.Bot` 22.10.5 (Rich Messages), `Microsoft.Extensions.Options`, `System.Text.Json`, `Serilog`, EF Core 10.

**Storage**: без новых таблиц и миграций. Снимок списка — существующий `ITaskListViewStore` (`IMemoryCache`, ключ `tasks:view:{TelegramUserId}:{MessageId}`); в снимок попадает уже развёрнутое дерево (элементы с `Depth`), `ParentId` используется только при построении. Постоянной копии задач нет.

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions`. Юнит: построение дерева (`MapAndSort`) — вложенность, уровни, порядок задач одного уровня, «сироты», цикл/самородитель, глубокая вложенность; рендер — отступ `\u00A0` для подзадач, отсутствие отступа у корней, чекбокс на любом уровне, жирный приоритет, чекбоксы `⬜/☑️`, fallback; пагинация при `PageSize=20` и «Показать ещё»; `/help`,`/start`. Интеграция (`Testcontainers.PostgreSql`, `WireMock.Net`, `WebApplicationFactory`): дерево end-to-end по `parent_id` из Todoist, завершение родителя с активными подзадачами, изоляция; запуск при `RUN_INTEGRATION_TESTS=1`.

**Target Platform**: кроссплатформенный серверный процесс .NET 10 в Docker; Telegram Long Polling; публичный OAuth callback MVP 2 без изменений.

**Project Type**: long-running web-service (Minimal API) с фоновым потребителем Telegram.

**Performance Goals**: как в 006/007 — 95% первых порций `/tasks` ≤5 секунд, ошибка ≤15 секунд; построение дерева и увеличенная порция не ухудшают показатели (построение — O(n) по числу отфильтрованных задач).

**Constraints**: rich message — HTML требует экранирования `&`, `<`, `>` (и `"` в атрибутах); отступ — только из нейтральных элементов (`TelegramRichText` с `\u00A0`), без нового HTML; `callback_data` 1–64 байта (`td:tasks:done:<id>`, `td:tasks:reopen:<id>`, `td:tasks:more`); `taskId` — opaque `[A-Za-z0-9_-]` ≤ 40; `PageSize` ограничен допустимым диапазоном (по умолчанию 20, безопасно укладывается в лимиты rich message ≤ 32768 символов и ≤ 500 блоков). Секреты и содержимое задач не попадают в callback/логи/постоянное хранилище.

**Scale/Scope**: многопользовательский бот; порция по умолчанию 10 → 20. Изменяются: `TodoistTask` (+`ParentId`), `TaskListItem` (+`Depth`), `TaskListRenderer` (построение дерева + отступ), `TaskManagementOptions` (`PageSize`=20, +`TreeIndentSize`, +`MaxIndentDepth`), `TodoistApiClient` (`TaskDto.parent_id` + `MapTask`), `appsettings.json` (`Tasks:PageSize`), `HelpMessages`/`StartMessages`; тесты. 0 новых таблиц/миграций/команд/пакетов.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь | Построение дерева и отступ — в срезе `Application/Todoist/Tasks`; иерархия из внешнего read-model (`ParentId`); отступ — нейтральный текст, HTML формирует Bot. Domain не меняется | PASS |
| II. Мультитенантность и изоляция | `TelegramUserId` в каждом запросе; доступ только своим токеном | Дерево строится из задач эффективного проекта пользователя под per-user lock; `ParentId` не расширяет доступ; чужие задачи не показываются/не изменяются | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Загрузка/действия остаются async с `CancellationToken`; построение дерева — чистая функция O(n); per-user сериализация сохраняется | PASS |
| IV. Персистентный FSM | Состояние диалога в БД/кэше; Result для неожиданного | Новых шагов FSM нет; устаревшие/неожиданные действия → RU-сообщение; `DialogStateGuard` не меняется | PASS |
| V. Безопасность секретов | Секреты только в защищённом виде; без ПДн в логах/сообщениях | Отступ и порядок не раскрывают данных; `callback_data` без секретов; `ParentId` — стабильный id, не секрет; логи без PII | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | Ошибки загрузки/действий остаются через `Result`; построение дерева не вводит исключений для ожидаемых случаев (циклы/«сироты» — штатные ветки) | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит-/интеграционные тесты | План покрывает дерево, уровни, порядок, «сирот», циклы, отступ, пагинацию, действия на всех уровнях, fallback, изоляцию; миграции не нужны | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. `Complexity Tracking` не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/task-tree-list.md](./contracts/task-tree-list.md), [contracts/tasks-pagination.md](./contracts/tasks-pagination.md), [quickstart.md](./quickstart.md) подтверждают принципы I–VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/008-task-tree-pagination/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── task-tree-list.md       # контракт формата дерева задач и действий
│   └── tasks-pagination.md     # контракт размера порции и «Показать ещё»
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
│   │   └── TodoistTask.cs                     # ИЗМЕНЕНО: + ParentId(string?) в read-model
│   ├── Configuration/
│   │   └── TaskManagementOptions.cs           # ИЗМЕНЕНО: PageSize 10→20; + TreeIndentSize; + MaxIndentDepth
│   ├── Commands/
│   │   ├── Help/HelpMessages.cs               # ИЗМЕНЕНО: упоминание вложенных задач (дерево)
│   │   └── Start/StartMessages.cs             # ИЗМЕНЕНО: то же
│   └── Todoist/Tasks/
│       ├── Common/
│       │   ├── TaskListRenderer.cs            # ИЗМЕНЕНО: MapAndSort строит дерево (корни, циклы, DFS, Depth);
│       │   │                                  #   Render — отступ \u00A0 × depth перед чекбоксом (rich + fallback)
│       │   └── TaskListView.cs                # ИЗМЕНЕНО: TaskListItem + Depth(int)
│       └── List/
│           └── TasksPageCallbackHandler.cs    # без изменений (использует PageSize из опций)
├── TodoistBot.Bot/
│   └── appsettings.json                       # ИЗМЕНЕНО: Tasks:PageSize 10→20
└── TodoistBot.Infrastructure/
    └── Todoist/TodoistApiClient.cs            # ИЗМЕНЕНО: TaskDto + parent_id; MapTask пробрасывает ParentId
tests/
├── TodoistBot.UnitTests/
│   ├── Tasks/
│   │   ├── TaskListRendererTests.cs           # ИЗМЕНЕНО: дерево (уровни, порядок, «сироты», цикл), отступ, пагинация 20
│   │   ├── TaskTestContext.cs                 # ИЗМЕНЕНО: Task(+parentId), Item(+depth); PageSize в опциях
│   │   ├── TasksCommandHandlerTests.cs        # ИЗМЕНЕНО: дерево в отправленном сообщении, порция 20
│   │   └── TasksPageCallbackHandlerTests.cs   # ИЗМЕНЕНО: пагинация при PageSize=20
│   └── Commands/
│       ├── HelpCommandHandlerTests.cs         # ИЗМЕНЕНО: текст справки
│       └── StartCommandHandlerTests.cs        # ИЗМЕНЕНО: текст /start
└── TodoistBot.IntegrationTests/
    ├── TaskListTests.cs                        # ИЗМЕНЕНО: дерево end-to-end по parent_id; порция 20
    └── TaskIsolationTests.cs                   # ИЗМЕНЕНО: дерево изолировано per-user
```

**Structure Decision**: сохраняются Clean Architecture и вертикальные срезы. Построение дерева и отступ — в `Application/Todoist/Tasks` (чистая логика, без зависимости от `Telegram.Bot`); иерархия приходит из внешнего read-model Todoist (`ParentId`), а не из локальной сущности БД. Отступ выражается нейтральным `TelegramRichText` (неразрывные пробелы), HTML формирует Bot-слой. `TaskListView`/`TasksPageCallbackHandler` уже работают со снимком и `PageSize`, поэтому пагинация не меняет логику, а лишь использует увеличенный размер порции. Domain не меняется; новых таблиц/миграций/endpoint-ов/пакетов нет.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.
