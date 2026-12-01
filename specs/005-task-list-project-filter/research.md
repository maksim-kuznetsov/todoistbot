# Phase 0 Research: Список задач зависит от выбранного проекта (фича 005)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже. Решения принимаются поверх фактического кода проекта (`.NET 10`, Clean Architecture + Vertical Slice, `ITodoistApiClient`, `TodoistTaskAccess`, `ProjectSelectionService` фичи 004, `Result`, per-user lock), MVP 3 (`specs/003-todoist-task-management/`, `contracts/todoist-tasks-api.md`, `contracts/bot-commands.md`), фичи 004 (`specs/004-todoist-project-selection/`, `contracts/project-selection.md`, `contracts/todoist-projects-api.md`, `data-model.md`) и конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/003-todoist-task-management/spec.md` (MVP 3: `/tasks`, FR-009…FR-022, FR-023…FR-041, SC-001…SC-012) + `contracts/todoist-tasks-api.md`, `contracts/bot-commands.md`.
- `specs/004-todoist-project-selection/spec.md` (фича 004: `/project`, FR-001…FR-026, `User.SelectedProjectId`, эффективный проект, `ProjectUnavailable`, no silent Inbox, per-user, `ProjectSelectionService`) + `contracts/project-selection.md`, `contracts/todoist-projects-api.md`, `data-model.md`.
- `specs/005-task-list-project-filter/spec.md` (фича 005, в т.ч. FR-001…FR-028, FR-028 переопределение).
- Код: `src/TodoistBot.Application/Todoist/Tasks/List/*`, `.../Tasks/Common/*`, `.../Tasks/Complete/*`, `src/TodoistBot.Application/Todoist/Projects/*`, `src/TodoistBot.Application/Abstractions/ITodoistApiClient.cs`, `TodoistTask`, `TodoistProject`, `src/TodoistBot.Application/Todoist/Tasks/Common/TodoistTaskAccess.cs`, `TaskManagementOptions`, `src/TodoistBot.Domain/Entities/User.cs`, `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`, `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`, `src/TodoistBot.Infrastructure/Concurrency/TelegramUserLock.cs`, `src/TodoistBot.Application/Commands/Help/*`, `.../Commands/Start/*`, `src/TodoistBot.Application/Routing/BotCommands.cs`, `UpdateRouter`.

---

## R1. Эффективный проект и переиспользование фичи 004

**Decision**: `/tasks` всегда фильтруется по **эффективному проекту**. Эффективный проект per-user = `User.SelectedProjectId` (стабильный `TodoistProject.Id`, не название; `null`/пусто = «Входящие»; явный id Inbox = эквивалент сброса; фича 004 FR-002/FR-010/FR-015). Выбор читается в контексте `TelegramUserId`. Переиспользуется `ProjectSelectionService` фичи 004 (`GetSelectedProjectIdAsync`, `GetSelectionAsync`, семантика `ProjectSelection`, `ProjectErrors.ProjectUnavailable`, нормализация `null`/trim); новый выбор/хранилище/поле не вводятся. Чтение выбора выполняется внутри `TodoistTaskAccess.ExecuteAsync` (под per-user lock) согласованно с уже загружаемыми задачами/проектами (см. R3).

**Rationale**: требование пользователя «список тасков тоже должен зависеть от выбранного проекта» + фича 004 уже определяет эффективный проект и no-silent-Inbox. Повторное использование устраняет дублирование и расхождения. Не меняется `/add` (фича 004 `ResolveTargetForCreateAsync`).

**Alternatives considered**: (а) новое поле/хранилище фильтра списка — отклонено (принцип «ничего нового не хранить», фича 004 уже хранит выбор; дублирование источников истины); (б) фильтровать только при явном выборе, иначе все задачи (MVP3) — отклонено: противоречит фиче 004 no-selection==Inbox и зафиксированной трактовке spec FR-002/FR-028; выбрана трактовка «всегда эффективный проект»; (в) отдельный переключатель «фильтр/всё» — вне объёма.

## R2. Трактовка запроса и границы изменения

**Decision**: Меняется **только** набор задач в `/tasks` и заголовок. Всё из MVP 3 сохраняется (активные; источник Todoist; поля; «Входящие»/«Без срока»; P1–P4; порядок MVP3-FR-012 внутри отфильтрованного набора; порция 10 + «Показать ещё»; «Выполнить»; идемпотентность; устаревшие кнопки; ошибки `Result`+RU; per-user изоляция/сериализация; без секретов; без постоянной копии задач; `/help`,`/start`-обновление про `/tasks`+`/project`). `/add`, `/project`, `/link`, `/unlink`, `/status`, `/cancel`, привязка, завершение, создание — без изменений. Явное переопределение: фича 004 FR-013 «просмотр задач не ограничивается выбранным проектом» + фича004-контракт §5/§10/§11 «`/tasks` не фильтруется» + MVP3-FR-009 «все активные» **заменяются для `/tasks`** фильтрацией по эффективному проекту; сохраняется фича 004 FR-013 в части «завершение и прочие действия не ограничиваются» (spec FR-013/FR-028). Прежние файлы фич не редактируются этой командой; согласование контрактов — `contracts/tasks-list-filtering.md`.

**Rationale**: spec FR-001…FR-028; минимальное изменение; обратная совместимость кроме зафиксированного переопределения.

**Alternatives considered**: расширить завершение/другие действия фильтром — отклонено (FR-013); показывать фильтрованный + нефильтрованный список одновременно — отклонено; менять `/add`/`/project` — вне объёма.

## R3. Точка фильтрации и источник данных

**Decision**: Фильтрация выполняется в Application-слое в срезе `/tasks`, **до** `TaskListRenderer.MapAndSort`, по стабильному `TodoistTask.ProjectId`. Используются уже существующие параллельные вызовы `ITodoistApiClient.GetActiveTasksAsync` (все страницы активных задач) + `GetProjectsAsync`. Из задач удаляются `Checked`/`IsDeleted`/пустой `Id` (как `MapAndSort`). Из актуального **своего** списка проектов строится множество `projectId → project`, определяется Inbox (`TodoistProject.IsInbox`), находится эффективный проект; затем задачи фильтруются по `ProjectId`. Проекты загружаются целиком; **нет частичного списка**; при ошибке задач **или** проектов `/tasks` не показывает частичный список (FR-020) и не применяет фильтр к неполным данным. Задачи-дубликаты/пустые id отбрасываются. Отсутствие привязки проверяется **до** вызова Todoist (`TodoistTaskAccess`).

**Rationale**: `GET /api/v1/tasks` (Todoist API v1) возвращает `project_id`; `GET /api/v1/projects` — актуальные свои проекты + `is_inbox`. Фильтрация на стороне приложения не требует новых методов `ITodoistApiClient`, не меняет Todoist-контракт, сохраняет переиспользование, позволяет проверить принадлежность и no-foreign-leak. Порядок и поля не меняются — сортировка `MapAndSort` применяется к отфильтрованному набору.

**Alternatives considered**: передавать `project_id`-фильтр в Todoist `GET /tasks` — отклонено (текущий `ITodoistApiClient` так не умеет; нужен также список проектов для проверки Inbox/доступности и имён; app-level фильтр проще и тестируемее; лишний API-параметр не нужен); отдельный новый метод API-клиента — отклонено; фильтровать после рендера — отклонено (пагинация/счётчики должны считать отфильтрованный набор).

## R4. Правила matching по проекту и «Входящие»

**Decision** (spec FR-003):
- Задача принадлежит эффективному проекту X ⇔ `Task.ProjectId == X.ProjectId` (ordinal, стабильный id).
- Эффективное «Входящие» ⇔ `Task.ProjectId` пустой/`null` **или** `== Inbox.Id`. (Сейчас `TodoistApiClient` маппит пустой `project_id`→`null`, задачи без проекта → Inbox.)
- Задача, чья `ProjectId` непуста и **не найдена** в актуальном своём списке проектов, **не показывается** и **не считается** задачей Inbox (no fallback; нельзя показать чужое; полный список проектов загружен, иначе ошибка).
- Отображаемое имя проекта берётся актуальным из Todoist (Inbox → «Входящие»); переименование не сбрасывает фильтр; длинные имена обрезаются для показа; фильтр по id, не по имени.

**Rationale**: соответствует фиче 004 (выбор по id; не молча Inbox; чужое недоступно) и текущему маппингу `TodoistApiClient`. Детали — `contracts/tasks-list-filtering.md`, `data-model.md`.

**Alternatives considered**: считать задачу с неизвестным `ProjectId` Inbox-задачей (как `ResolveProjectName` для имени сейчас) — отклонено для **фильтрации**: это могло бы «подсунуть» чужое в «Входящие»; отображаемое имя сохраняет fallback «Входящие», но matching строгий; отбрасывать `Checked`/`IsDeleted` — сохранено.

## R5. Выбранный проект недоступен — `ProjectUnavailable`, no silent fallback

**Decision**: Если выбранный `SelectedProjectId` непуст, **не** является Inbox и **не найден** в актуальном своём `GET /projects` (удалён/архивирован/недоступен/отозван/не свой), `/tasks` возвращает `ProjectErrors.ProjectUnavailable` (RU + `/project` пере-выбрать/сбросить), **не** показывает задачи других проектов, **не** молча во «Входящие», **не** все задачи, **не** пустой-список-как-норму, **не** сбрасывает `SelectedProjectId`, **не** меняет ничего. При ошибке загрузки `GET /projects` (список проектов) нельзя подтвердить эффективный проект → ошибка загрузки (см. R8), выбор не теряется, частичный список не показывается. Отсутствие привязки → `NotLinked` + `/link` без обращения к Todoist; недействительная привязка/401→`RelinkRequired`+`/link`; 403→`InsufficientScope`+`/link` (см. R8).

**Rationale**: фича 004 FR-018/FR-020 + spec FR-018/FR-019; безопасность; честность; предсказуемость; принцип VI.

**Alternatives considered**: молча показывать все/Inbox при недоступном выбранном — отклонено; автосброс выбора — отклонено; показывать пустой список — отклонено (маскирует проблему).

## R6. Пагинация и краткоживущий снимок

**Decision**: Порция не меняется (`TaskManagementOptions.PageSize`, по умолчанию 10). «Показать ещё» (`TaskCallbackData.More`) и «Выполнить N» применяются к **отфильтрованному** отсортированному набору; счётчики и `Показать ещё` — по отфильтрованному `total`; без повторов в пределах просмотра; страницы не теряют фильтр. Краткоживущий снимок `TaskListView` (per-user, `ITaskListViewStore`, TTL `ViewLifetimeMinutes`, `MessageId`) хранит **отфильтрованный** набор + служебные поля фильтра для заголовка/согласованности (имя эффективного проекта, `ProjectFilterId`, признак Inbox). Снимок — не источник истины; при расхождении с Todoist приоритет Todoist; устаревшие/неизвестные callback → `ViewExpired`/`NotInView` RU + `/tasks`; перезапуск не блокирует; привязка к `TodoistAccountId` сохраняется; смена выбора после открытия не переписывает открытое сообщение; новый `/tasks` — новый снимок по актуальному выбору; снимок не сохраняется в БД как копия задач и не содержит секретов. **Сохраняемые данные о задачах в собственном постоянном хранилище по-прежнему отсутствуют** (MVP3-FR-016, spec FR-010/FR-013/FR-015, SC-010).

**Rationale**: минимальное расширение существующего снимка для корректного заголовка и пагинации отфильтрованного набора; совместимо с `MemoryTaskListViewStore`, `TasksPageCallbackHandler`, `CompleteTaskCallbackHandler`; не нарушает принципы II/V. Сейчас `TaskListView` = (OwnerTelegramUserId, TodoistAccountId, MessageId, PageIndex, CreatedAtUtc, Items); добавляются служебные поля фильтра.

**Alternatives considered**: хранить нефильтрованный набор и фильтровать при рендере каждой страницы — отклонено (тогда пагинация/счётчики считают лишнее); перечитывать Todoist на каждой странице с фильтром — отклонено (поведение MVP3-снимка; сохраняется); не хранить имя проекта — отклонено (заголовок теряется на страницах).

## R7. Завершение задачи в отфильтрованном списке

**Decision**: «Выполнить N» работает как MVP 3. Фильтрация **не** блокирует завершение; задача проверяется в аккаунте текущего пользователя (`view.TodoistAccountId` vs `TodoistAccountId`, задача есть в снимке); **выбор проекта при завершении не перепроверяется** и не ограничивает задачу (фича 004 FR-013 в части завершения сохранена); закрывается ровно один раз; `TaskNotFound`→нормальное сообщение; повторные/одновременные/поздние нажатия идемпотентны; `IsCompleted` в снимке + повторный рендер; завершённая задача исчезает из активного списка; остальные задачи/страницы работают; отфильтрованные поля снимка сохраняются; без привязки → `NotLinked`+`/link`; ошибки как MVP 3. Завершение не расширяет доступ (из снимка/повторная проверка аккаунта).

**Rationale**: spec FR-012/FR-013; сохранить MVP3-поведение без лишних Todoist-вызовов и без связи завершения с фильтром.

**Alternatives considered**: при завершении перепроверять выбранный проект — отклонено; блокировать завершение задач не из текущего фильтра — отклонено (кнопки есть только у показанных; MVP3-идемпотентность); ограничивать завершение фильтром — отклонено.

## R8. Ошибки, `Result`, и переиспользование существующих кодов

**Decision**: Ожидаемые ошибки — `Result`/`Result<T>`, RU, без техдеталей/секретов; `MapError` в `TasksCommandHandler` расширяется. Переиспользуются: `TodoistErrors.NotLinked`→«+/link»; `RelinkRequired`/`Unauthorized`→`RelinkRequired`+`/link` (привязка помечается недействительной, как `TodoistTaskAccess`); `TaskErrors.InsufficientScope`→+`/link`; `TodoistErrors.RateLimited`→повторить позже; `TaskErrors.ListUnavailable`/`OperationTimeout`→понятно+повторить; `TaskErrors.ViewExpired`/`NotInView`→`/tasks`; `ProjectErrors.ProjectUnavailable`→+`/project`. Ошибка загрузки списка **проектов** (`GET /projects`, нужно для эффективного проекта и имён) → понятная ошибка + повторить; сейчас `/tasks` уже возвращает `projects.*`-ошибки; фича 004 `ProjectListUnavailable`-семантика учитывается для согласования контракта; **не показывается частичный список**; выбор не теряется; ничего не создаётся/не меняется. Никаких новых кодов ошибок, секретов в сообщениях.

**Rationale**: принцип VI + фича 004 + MVP3; меньше дублирования.

**Alternatives considered**: вводить отдельные новые коды для фичи 005 — отклонено; показывать частичный список при ошибке проектов — отклонено.

## R9. Порядок, поля, отображение, тексты (RU)

**Decision**: Порядок MVP3-FR-012 внутри отфильтрованного набора; поля MVP3-FR-010/FR-015; пусто MVP3-FR-014 адаптируется к проекту; плюс **заголовок**: указать проект, чьи задачи показаны (актуальное имя или «Входящие»). Все сообщения/кнопки — русский; без секретов/техдеталей; команды латиницей; длинные имена обрезаются; `TaskListRenderer` добавляет строку проекта, не ломая текущие форматы; конкретные формулировки — на реализацию, но зафиксированы в `contracts/tasks-list-filtering.md`. `/help`,`/start` отражают `/tasks` по текущему проекту + `/project` (MVP3-FR-038, фича004-FR-025).

**Rationale**: spec FR-007/FR-008/FR-009/FR-011/FR-021/FR-022/FR-026/FR-027; принцип V; сохранение читаемости.

**Alternatives considered**: не менять заголовок — отклонено (пользователь должен знать, какой проект показан); показывать проект только в шапке одной страницы — заголовок сохраняется на всех страницах через снимок.

## R10. Параллелизм и гонки

**Decision**: Сохраняется per-user сериализация (`ITelegramUserLock`, `UpdateRouter`) + фича 004 принцип: смена выбора и `/tasks` одного пользователя сериализованы; чтение `SelectedProjectId` и формирование отфильтрованного списка согласованы; последнее успешное изменение выбора побеждает; разные пользователи независимы/параллельны; снимок помечен владельцем; устаревшие кнопки безопасны; повторные нажатия идемпотентны; снимок+завершение под тем же per-user lock. async + `CancellationToken`.

**Rationale**: принцип III + фича 004 FR-022 + MVP3 FR-033/FR-034; конкурентность `MemoryTaskListViewStore`; согласованность.

**Alternatives considered**: оптимистичная блокировка/версии — не требуется поверх per-user lock; доп. транзакции — не нужны.

## R11. Работа без привязки Todoist

**Decision**: Без активной привязки `/tasks` **не** обращается к Todoist, `NotLinked`+`/link`; не показывает кэшированные задачи; `SelectedProjectId` при отсутствии привязки/после `/unlink` очищен (фича 004) и не даёт доступа; недействительная привязка → `RelinkRequired`+`/link`. (MVP3-FR-026, фича004-FR-017/FR-024.)

**Rationale**: принципы II/V.

## R12. Без новых данных, зависимостей, миграций

**Decision**: Новых полей/таблиц/EF-миграций нет; `User.SelectedProjectId` (фича 004, `AddUserSelectedProjectId`) переиспользуется; нет новых внешних пакетов; `ITodoistApiClient` не расширяется; транспорт/инфраструктура не меняются; конституция не поправляется. Изменения: `TasksCommandHandler`, `TasksPageCallbackHandler` (без изменений логики, если снимок расширен), `CompleteTaskCallbackHandler` (сохранить поля фильтра в снимке; логика завершения не меняется), `TaskListRenderer`, `TaskListView`, `TasksMessages`, `/help`,`/start`, тесты. (По факту реализации список может быть уточнён, но архитектурно изменений слоёв нет.)

**Rationale**: минимальный диф; принципы I–VII.

**Alternatives considered**: отдельное хранилище фильтра — отклонено; новые зависимости — отклонено; отдельная сущность «список задач» — отклонено (MVP3).

## R13. Согласование контрактов фичи 003/004 (spec FR-028)

**Decision**: Фича 005 явно уточняет/переопределяет для `/tasks`:
- MVP3 `specs/003.../contracts/todoist-tasks-api.md` / FR-009: «`/tasks` показывает все активные задачи» → теперь **отфильтрованный по эффективному проекту** набор; прочее поведение списка без изменений; MVP3-инварианты (FR-016/SC-012, no persistent copy, etc.) сохраняются.
- фича 004 `contracts/project-selection.md` §5 last bullet «влияет только на создание новых задач; `/tasks` … не фильтруются», §10 «`/tasks` не зависит от выбора», §11 «фильтрация `/tasks`», и spec-004 FR-013/«Что НЕ входит» → для **`/tasks`-фильтрации** переопределяются фичей 005; **всё остальное фичи 004 сохраняется**, включая FR-013 в части «завершение и прочие действия не ограничиваются» и FR-024 совместимость.
Этой командой прежние файлы **не редактируются**; согласование фиксируется в `specs/005-.../contracts/tasks-list-filtering.md` + spec FR-028 + `Влияние на конституцию`; при реализации/планировании следующих фич приоритет у фичи 005 для `/tasks`. Constitution-поправок не требуется.

**Rationale**: спецификация 005 требует явно зафиксировать переопределение; избежать расхождения документов; не мутировать прежние артефакты задним числом.

## R14. Тест-стратегия (принцип VII)

**Decision**: unit (`xUnit`+`NSubstitute`+`FluentAssertions`): чистый фильтр по проекту; no-selection→Inbox; явный Inbox; `null`/empty `ProjectId`→Inbox; неизвестный `ProjectId` исключён; `Checked`/`IsDeleted`/empty id исключены; порядок MVP3 сохранён; `ProjectUnavailable`; no silent Inbox/all; not linked; relink; insufficient scope; rate-limit; timeout; `ListUnavailable`; `ViewExpired`/`NotInView`; завершение в отфильтрованном списке + идемпотентность; `/add` не сломан; `/project`→фильтр; смена выбора не переписывает открытое; per-user изоляция; per-user сериализация; рендеринг заголовка/пусто/обрезка; `/help`,`/start`; callback-безопасность; секреты не в логах. Integration (`Testcontainers` PostgreSQL + `WireMock.Net`): `GET /tasks`+`GET /projects` happy/403/401/404/429/5xx/timeout/empty; `POST /tasks` не затронут; сохранённый `SelectedProjectId`; per-user; снимок; `/tasks` по проекту end-to-end. Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования. Совместимость сценариев MVP1–3 + фичи 004 (кроме FR-028).

**Rationale**: принцип VII; покрыть все новые ветки фильтрации и no-silent-fallback.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 (data-model + contracts + quickstart):

- **I PASS** — фильтрация в срезе `/tasks`, чистый матчинг; слои не нарушены; переиспользование `ProjectSelectionService`.
- **II PASS** — всё под `TelegramUserId` + персональной привязкой; выбор per-user; проверка принадлежности задачи/проекта; no foreign leak; фильтр не расширяет доступ; снимок помечен владельцем.
- **III PASS** — async + `CancellationToken`; per-user lock; чтение выбора + формирование списка атомарны; последнее успешное изменение побеждает; идемпотентность; устаревшие кнопки.
- **IV PASS** — `DialogState` не меняется; снимок не часть FSM; неожиданное состояние → RU-сброс; `/cancel` не трогает выбор.
- **V PASS** — без секретов/ПДн в сообщениях/логах/callback/snapshot; `project_id` перепроверяется; `/link`-пути; no silent fallback; OAuth2/токены не трогаются; `/unlink` чистит выбор; POST вне фичи.
- **VI PASS** — ожидаемые ошибки `Result`, RU; переиспользованные коды; нет частичного списка; нет silent-fallback.
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration планируются; изоляция `TelegramUserId`; `!`/`#pragma` не требуются; нет изменения бизнес-логики без тестов.
- **Governance PASS** — поправок конституции не нужно; переопределение фичи 004 для `/tasks` зафиксировано (R13, spec FR-028); прежние файлы не правятся этой командой; Complexity Tracking пуст.

**Result: PASS.**
