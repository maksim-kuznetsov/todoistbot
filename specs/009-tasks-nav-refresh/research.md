# Phase 0 Research: Навигация по страницам, приглушённый срок и кнопка обновления (фича 009)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже. Решения принимаются поверх фактического кода после фичи 008: `TaskListRenderer`, `TaskListView`/`TaskListItem`, `TasksCommandHandler`, `TasksPageCallbackHandler`, `TaskCallbackData`, `TaskProjectFilter`, `TodoistTaskAccess`, `TelegramRichMessage`/`RichMessageHtmlBuilder`, `CallbackDispatcher`, `MemoryTaskListViewStore`, конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/009-tasks-nav-refresh/spec.md` (FR-001…FR-027, US1–US4, SC-001…SC-006, Assumptions).
- Фичи 006–008: `specs/006-task-list-format/*`, `specs/007-task-checkbox-format/*`, `specs/008-task-tree-pagination/*` (формат строки, чекбокс, дерево, порция 20, `td:tasks:more`).
- Фича 004: `specs/004-todoist-project-selection/*` (абсолютная постраничность `td:project:page:<N>` и кнопка «‹ Назад» — образец навигации).
- Код: `src/TodoistBot.Application/Todoist/Tasks/**`, `src/TodoistBot.Application/Abstractions/TelegramRichMessage.cs`, `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`, `src/TodoistBot.Bot/Messaging/RichMessageHtmlBuilder.cs`, `src/TodoistBot.Infrastructure/Caching/MemoryTaskListViewStore.cs`.
- `Telegram.Bot` 22.10.5: rich message HTML; rich-text типы `RichTextBold` (`<b>`), `RichTextItalic` (`<i>`), `RichTextUnderline`, `RichTextStrikethrough`, `RichTextSpoiler`, `RichTextMarked`, `RichTextCode` и др. Отдельного «приглушённого цвета» среди инлайн-типов нет.

---

## R-01. Навигация: абсолютная целевая страница, а не относительная

**Decision**: Постраничность переводится на **абсолютную целевую страницу** в callback-данных: `td:tasks:page:<N>`, где `N` — 0-based индекс целевой страницы (`0 ≤ N ≤ totalPages-1`). Кнопки формирует рендерер:
- «‹ Назад» (если `PageIndex > 0`) → `td:tasks:page:<PageIndex-1>`;
- «Показать ещё» (если `PageIndex < totalPages-1`) → `td:tasks:page:<PageIndex+1>`.

`TasksPageCallbackHandler` парсит целевую страницу, **клампит** её к `[0, totalPages-1]` и, если она совпадает с текущей, отвечает понятным RU-сообщением без перерисовки; иначе перерисовывает сообщение на целевой странице и сохраняет `PageIndex`.

**Rationale**: spec FR-001/FR-002/FR-005. Абсолютная страница делает повторные/устаревшие/быстрые нажатия идемпотентными (двойное нажатие «Показать ещё» не уводит на 2 страницы), а краевые нажатия — безопасным no-op. Это ровно тот приём, что уже применён в выборе проекта (фича 004): `ProjectCallbackData.BuildPage`/`TryParsePage` и кнопка «‹ Назад».

**Alternatives considered**: относительные `td:tasks:prev`/`td:tasks:more` (инкремент/декремент от снимка) — проще, но повторное/устаревшее нажатие может «перепрыгнуть» страницу (нарушает FR-005); хранение обеих кнопок без номера — невозможно отличить устаревшую цель; отклонено.

## R-02. Совместимость: legacy `td:tasks:more`

**Decision**: `TaskCallbackData.More` (`td:tasks:more`) **сохраняется** как распознаваемый legacy-алиас и трактуется как «следующая страница» (`PageIndex + 1`). Новые сообщения его не эмитят. `CanHandle` обработчика страниц = `IsPage(data) || IsMore(data)`.

**Rationale**: снимки живут в памяти процесса (15 минут) и умирают при рестарте; тем не менее алиас стоит копейки и делает раскатку безопасной для ещё живых старых сообщений. Соответствует принципу «минимальный диф» и spec FR-027.

**Alternatives considered**: удалить `More` полностью — ломает уже отправленные сообщения до рестарта; плодить отдельный обработчик для `More` — избыточно.

## R-03. Приглушённый срок: инлайн-тип Italic

**Decision**: Нейтральная модель rich-сообщения дополняется инлайн-элементом `TelegramRichMuted(string Text)`. Bot-слой (`RichMessageHtmlBuilder`) рендерит его как `<i>` + экранированный текст + `</i>`. Строка задачи формируется как отдельные инлайны: `[отступ?] [чекбокс-действие] " " [TelegramRichBold|TelegramRichText](название) " · " [TelegramRichMuted](срок)`. Название остаётся главным акцентом (жирное для `P1`/`P2`, фича 007); срок — второстепенным (курсив).

**Rationale**: spec FR-007/FR-008/FR-011. Среди инлайн-типов rich message (`Bold`, `Italic`, `Underline`, `Strikethrough`, `Spoiler`, `Marked`, `Code`) **нет управления цветом**; курсив — общепринятый способ второстепенного (менее настойчивого) выделения без потери читаемости и без изменения содержимого. Именование `Muted` отражает **намерение** («второстепенный»), а не конкретный тег, поэтому при появлении в rich message приглушённого цвета маппинг меняется в Bot-слое без правок Application/Domain (принцип I).

**Alternatives considered**: `Marked`/`<mark>` — подсветка фона, делает текст **заметнее** (противоположно цели); `Code`/`<code>` — моноширинный, выглядит чужеродно для даты; `Spoiler` (`<tg-spoiler>`) — скрывает текст, не годится; `blockquote`/`footer` — блочные элементы, ломают однострочность строки задачи; HTML-атрибут цвета — не поддерживается rich message; отклонено.

## R-04. Fallback: сохранение читаемости без HTML

**Decision**: Plain-fallback (`TelegramRichFallback.Text` + inline-клавиатура) **не меняет механизм отправки** (по-прежнему plain-текст без `parse_mode`). Строка fallback остаётся `[отступ]⬜/☑️ <название> · <срок>`; второстепенность срока в fallback передаётся тем же нейтральным разделителем ` · ` и тем, что срок не выделяется жирным. В fallback-клавиатуру добавляются кнопки навигации («‹ Назад»/«Показать ещё» — что применимо) и «🔄 Обновить».

**Rationale**: spec FR-010/FR-018/FR-025. Fallback — для клиентов без rich-сообщений; смена его на HTML `parse_mode` потребовала бы экранирования пользовательского текста и правки общей отправки (влияет на другие сценарии) — избыточно для декоративного эффекта. Требование FR-010 («оставаясь читаемым») выполняется: срок не сливается с названием за счёт разделителя и отсутствия жирного.

**Alternatives considered**: HTML `parse_mode` с `<i>` в fallback — расширяет диф на общий транспорт и другие сценарии; текстовые скобки/звёздочки вокруг срока — портят содержимое; отклонено.

## R-05. Кнопка «Обновить»: перезагрузка и edit того же сообщения

**Decision**: Новый `TasksRefreshCallbackHandler` (callback `td:tasks:refresh`):
1. Берёт снимок по `(TelegramUserId, MessageId)`; нет/истёк/чужой аккаунт → `ViewExpired` (RU), без сети.
2. Через `TodoistTaskAccess.ExecuteAsync` (под per-user lock, свой токен, общий таймаут) загружает задачи текущего **эффективного** проекта (перечитывает выбор пользователя, фича 004) и строит дерево (`TaskListLoader`, R-06).
3. Ошибка/лимит/таймаут → ответ понятным RU-сообщением, **текущий список не перерисовывается** (сохраняется).
4. Пусто → редактирует то же сообщение в уведомление об отсутствии задач (`EmptyInProject`, RU) без кнопок; снимок удаляется.
5. Иначе — формирует новый снимок (те же `MessageId`/`OwnerTelegramUserId`, обновлённые `Items`/проект, `CreatedAtUtc = now`, `PageIndex` клампится к `[0, totalPages-1]`), редактирует **то же** сообщение и перезаписывает снимок. Ответ — «Список обновлён».

Во всех случаях новое сообщение **не отправляется**; `EditMessageText` применяется к существующему `MessageId`.

**Rationale**: spec FR-012…FR-017. Переиспользование `TryEditRichMessageAsync` идентично действиям завершения/возврата (фича 007) и постраничности; снимок под тем же ключом перезаписывается, поэтому число сообщений в чате не растёт (SC-004).

**Alternatives considered**: отправлять новое сообщение и удалять старое — мигание и лишние API-вызовы; не перечитывать выбор проекта — тогда «Обновить» не отражал бы смену фильтра (FR-014); обновлять только по таймеру — не соответствует запросу (кнопка); отклонено.

## R-06. Общий загрузчик `TaskListLoader`

**Decision**: Логика загрузки из `TasksCommandHandler.LoadTasksAsync` выносится в `TaskListLoader.LoadAsync(TelegramUserId, TodoistAccessContext, CancellationToken) → Result<TaskListSnapshot>`, где `TaskListSnapshot(Items, ProjectFilterId, ProjectName, IsInbox)`. `TasksCommandHandler` и `TasksRefreshCallbackHandler` вызывают его внутри `TodoistTaskAccess.ExecuteAsync`.

**Rationale**: spec FR-013; устраняет дублирование загрузки/фильтрации/построения дерева между `/tasks` и обновлением; единая точка правды для «какие задачи и какой проект».

**Alternatives considered**: продублировать загрузку в refresh-обработчике — риск расхождения поведения; вынести в Domain — нарушает слои; отклонено.

## R-07. Индекс страницы и заголовок

**Decision**: `TaskListView.PageIndex` остаётся 0-based. `TaskListRenderer.Render` вычисляет `totalPages = max(1, ceil(Items.Count / PageSize))`, `safePage = clamp(PageIndex, 0, totalPages-1)` и рендерит страницу `safePage`; счётчики заголовка — глобальные (`Показаны X–Y`) от `safePage`. Клампинг в рендере защищает от недопустимого индекса после обновления, сократившего список.

**Rationale**: spec FR-003/FR-012/FR-014; сохраняет существующий формат заголовка; предотвращает пустой экран при уменьшении списка.

**Alternatives considered**: 1-based индекс (как в `/project`) — пришлось бы конвертировать на границах; оставить как есть (0-based) проще и совпадает со снимком.

## R-08. Callback-данные

**Decision**: `TaskCallbackData` дополняется:
- `PagePrefix = "td:tasks:page:"`; `BuildPage(int index ≥ 0)` → `"td:tasks:page:<index>"`; `TryParsePage(data, out int index)` (неотрицательное целое);
- `Refresh = "td:tasks:refresh"`; `IsRefresh(data)`;
- `IsPage(data)` = корректный `td:tasks:page:<N>`;
- `More = "td:tasks:more"` и `IsMore` сохраняются как legacy (R-02).

Существующие `done`/`reopen` без изменений. Все данные ≤ 64 байт, без секретов/содержимого задач.

**Rationale**: spec FR-024; единый стиль с `ProjectCallbackData`; идемпотентность (R-01).

**Alternatives considered**: закодировать дельту — теряет идемпотентность; отклонено.

## R-09. Маршрутизация обработчиков

**Decision**: `CallbackDispatcher` после `TasksPageCallbackHandler` добавляет `TasksRefreshCallbackHandler` (специфичный до ловушки). `CanHandle` страниц = `IsPage || IsMore`; обновления = `IsRefresh`. Регистрация обоих — в `Application/DependencyInjection`.

**Rationale**: spec FR-019; сохраняет существующий порядок «специфичные до fallback».

**Alternatives considered**: один обработчик на страницы+обновление — смешивает разные сценарии; отклонено.

## R-10. Тексты справки

**Decision**: `HelpMessages`/`StartMessages` дополняются кратким упоминанием, что в списке `/tasks` можно листать назад/вперёд и обновлять список кнопкой «🔄 Обновить», а срок показан второстепенно. Остальные формулировки сохраняются.

**Rationale**: spec FR-026.

**Alternatives considered**: не менять справку — новое поведение не отражено; подробно расписывать формат — избыточно.

## R-11. Тест-стратегия (принцип VII)

**Decision**:
- **Unit** (`TaskListRendererTests`): первая страница — только «Показать ещё» + «Обновить»; средняя — «‹ Назад» + «Показать ещё» + «Обновить»; последняя — только «‹ Назад» + «Обновить»; одна страница — только «Обновить»; callback-данные страниц корректны; срок — `TelegramRichMuted`, название — `TelegramRichBold`/`TelegramRichText`; `RenderNotice`; fallback с навигацией/обновлением.
- **Unit** (`TaskCallbackDataTests`): `BuildPage`/`TryParsePage` (границы, некорректные значения), `IsRefresh`, legacy `More`.
- **Unit** (`TasksPageCallbackHandlerTests`): вперёд/назад, клампинг, краевой no-op с RU-сообщением, устаревший/чужой снимок, ошибка edit.
- **Unit** (`TasksRefreshCallbackHandlerTests`): обновление редактирует **то же** сообщение (нет `SendRichMessageAsync`), пусто → уведомление, ошибка → список сохраняется и ответ RU, клампинг страницы, изоляция по аккаунту.
- **Unit** (`RichMessageHtmlBuilderTests`): `<i>…</i>` для срока, экранирование внутри `<i>`.
- **Unit** (`TasksCommandHandlerTests`, `HelpCommandHandlerTests`, `StartCommandHandlerTests`): поведение через `TaskListLoader` (без регрессий), обновлённые тексты.
- **Integration** (`TaskListTests`, `TaskIsolationTests`): навигация «вперёд‑назад» end-to-end, обновление после изменения задач в WireMock, изоляция per-user.
- Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования.

**Rationale**: принцип VII; покрыть новые ветки (навигация, срок, обновление), не сломав 003–008.

## R-12. Что сохраняется и что переопределяется

**Decision**: Переопределяются для `/tasks` только: постраничность MVP 3/фичи 008 (было — только «Показать ещё») в части **направления** (добавляется «‹ Назад»); формат строки фич 006–008 дополняется **приглушённым стилем срока**; добавляется **кнопка «Обновить»**. Сохраняются: только активные задачи эффективного проекта; дерево и порядок 006–008; чекбокс `⬜/☑️` и семантика завершения/возврата; порция 20; заголовок и счётчики; ошибки `Result` + RU; per-user изоляция/сериализация; без секретов и постоянной копии задач. Прежние спецификации не редактируются (spec FR-027).

**Rationale**: spec FR-027; минимальный диф; обратная совместимость кроме явно зафиксированных изменений.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 ([data-model.md](./data-model.md), [contracts/tasks-list-navigation.md](./contracts/tasks-list-navigation.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md), [quickstart.md](./quickstart.md)):

- **I PASS** — навигация/обновление/формат в Application, HTML `<i>` — в Bot; `TelegramRichMuted` — нейтральный инлайн; Domain не меняется.
- **II PASS** — навигация/обновление в контексте `TelegramUserId` и своего токена; чужой снимок недоступен.
- **III PASS** — обновление async + `CancellationToken` под per-user lock; навигация — чтение снимка; повторные/устаревшие нажатия идемпотентны (абсолютная страница).
- **IV PASS** — новых шагов FSM нет; неожиданные/устаревшие действия → RU-сообщение.
- **V PASS** — `callback_data` без секретов; HTML из нейтральной модели; логи без PII.
- **VI PASS** — ошибки через `Result` (устаревший снимок, ошибки/таймауты/лимиты Todoist).
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration запланированы; миграции не требуются.
- **Governance PASS** — поправок конституции не нужно; переопределение для `/tasks` зафиксировано (R-12, spec FR-027); Complexity Tracking пуст.

**Result: PASS.**
