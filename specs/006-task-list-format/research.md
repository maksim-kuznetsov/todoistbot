# Phase 0 Research: Формат списка задач (фича 006)

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-01

Все `NEEDS CLARIFICATION` из Technical Context закрыты ниже. Решения принимаются поверх фактического кода: `TaskListRenderer`, `TaskListView`/`TaskListItem`, `TasksCommandHandler`, `TasksPageCallbackHandler`, `CompleteTaskCallbackHandler`, `TaskCallbackData`, `ITelegramMessageSender`, `TelegramMessageSender`, `UpdateRouter`/`CallbackDispatcher`, конституции v1.2.0. Новых внешних зависимостей нет.

## Источники

- `.specify/memory/constitution.md` (I–VII, Governance, v1.2.0).
- `specs/006-task-list-format/spec.md` (FR-001…FR-023, US1–US5, SC-001…SC-008, Assumptions; порядок «срок ↑ → новые», позиция приоритета перед названием).
- MVP 3: `specs/003-todoist-task-management/spec.md` (FR-010/FR-012/FR-015/FR-017…FR-022), `research.md` (R-03 приоритет, R-08 снимок, R-09…R-11 транспорт/callback/идемпотентность, R-19 лимиты), `contracts/bot-commands.md`.
- Фича 004: `specs/004-todoist-project-selection/*` (эффективный проект, `/project`).
- Фича 005: `specs/005-task-list-project-filter/spec.md` (FR-007/FR-012/FR-021), `research.md` (R6 снимок, R9 поля/отображение), `contracts/tasks-list-filtering.md`.
- Код: `src/TodoistBot.Application/Todoist/Tasks/**`, `src/TodoistBot.Application/Abstractions/{ITelegramMessageSender,TelegramButton,TelegramCallback,TelegramSentMessage}.cs`, `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs`, `src/TodoistBot.Bot/Polling/LongPollingService.cs`.
- Telegram Bot API 10.5 (ноябрь 2026): [Rich Messages](https://core.telegram.org/bots/api#rich-messages), [sendRichMessage](https://core.telegram.org/bots/api#sendrichmessage), [RichMessageButton](https://core.telegram.org/bots/api#richmessagebutton), [editMessageText](https://core.telegram.org/bots/api#editmessagetext); changelog 10.1–10.5.
- Todoist API v1 — Tasks (`GET /api/v1/tasks`, схема `ItemSyncView`): поле `added_at` («Date and time when the task was created») — ключ сортировки «новые выше».
- `Telegram.Bot` 22.10.5 (Bot API 10.5): типы `InputRichMessage`, `RichMessageButton`, `RichTextButton`, `InputRichBlockButtons`, `RichMessageButtonStyle`; методы `SendRichMessage(...)`, `EditMessageText(..., InputRichMessage richMessage, ...)` (проверено по XML-документации пакета).

---

## R-01. Механизм «кнопки в тексте»: Telegram Rich Messages

**Decision**: Список `/tasks` отправлять и редактировать как **Rich Message** (`sendRichMessage` / `editMessageText` с полем `rich_message`), а действие завершения размещать **инлайн-кнопкой внутри строки задачи**:

```html
<p>1. Купить молоко · Сегодня · 🔴 <tg-button type="callback_data" data="td:tasks:done:abc123" style="link">✅</tg-button></p>
```

`type="callback_data"` шлёт боту callback-запрос; `style="link"` делает кнопку без рамки — визуально «красивая ссылка-эмодзи», как и просил пользователь.

**Rationale**: вариант C, выбранный пользователем (эмодзи-ссылка внутри строки задачи), раньше казался невозможным, потому что классические inline-клавиатуры Telegram не встраиваются в текст. Bot API 10.1 (июнь 2026) добавил Rich Messages, где кнопки живут **внутри** сообщения (`<tg-button>` в параграфе и `<tg-button-row>` как блок). Проект уже использует `Telegram.Bot` 22.10.5, соответствующий Bot API 10.5, — механизм доступен «из коробки». Callback-конвейер (`td:tasks:done:<taskId>`, снимок, `MessageId`) переиспользуется без изменений: callback приходит с `message` (режим по умолчанию), значит `callback.MessageId` доступен.

**Alternatives considered**:
- **Deep-link `https://t.me/<bot>?start=done_<taskId>`** (единственный способ «ссылки в тексте» до Rich Messages) — отклонён: отправляет в чат команду `/start …`, конфликтует с онбордингом, не даёт `MessageId` для обновления исходного сообщения и требует знать username бота. Избыточно при доступных Rich Messages.
- **HTML parse mode + `<a href>` в обычном сообщении** — отклонён: ссылка открывает браузер/чат и не может вызвать callback бота.
- **Оставить отдельную inline-клавиатуру** — отклонён: это и есть текущее поведение, которое пользователь просил изменить («кнопку разместить в тексте рядом с задачей»).

## R-02. Приоритет: цветной эмодзи перед названием

**Decision**: Заменить текстовую метку `P1–P4` на эмодзи: `P1`→🔴, `P2`→🟠, `P3`→🔵, `P4`→⚪ (`P1` — наивысший) и размещать эмодзи приоритета **перед названием задачи**, а не в конце строки. Формат строки: `N. <эмодзи приоритета> <название> · <срок> [✅]`. Маппинг — в одном месте (`TaskListRenderer`), поле `TaskListItem.PriorityLabel` переименовано в `PriorityEmoji`. Приоритет (`prioritySortKey = 5 - apiPriority`) сохраняется как **вторичный** ключ порядка (при равенстве основных ключей, R-14).

**Rationale**: spec FR-004/FR-005; требование пользователя «приоритет вынеси перед названием, чтобы не было 2 эмодзи рядом» — при приоритете в начале и действии `✅` в конце строки два эмодзи разделены названием и сроком. Цвета соответствуют привычным цветам флагов приоритета Todoist.

**Alternatives considered**: оставить приоритет в конце (`… · срок · 🔴 ✅`) — отклонено (два эмодзи рядом, ровно то, что просили убрать); `P1–P4` + эмодзи вместе — отклонено (spec требует эмодзи вместо текста); флажки 🚩/«!» — допустимы, но круги читаемее; кастомные emoji (`<tg-emoji>`) требуют Premium владельца бота — отклонено.

## R-03. Строка задачи без проекта

**Decision**: `TaskListItem` больше не хранит и не выводит `ProjectName`; строка задачи = `номер`, `эмодзи приоритета` (перед названием), `название`, `срок`, `инлайн-действие ✅`. Заголовок («Проект «X». / Задачи: N. Показаны X–Y.») сохраняется без изменений. `MapAndSort` перестаёт принимать карту имён проектов и `ResolveProjectName`. Фильтрация по проекту (фича 005) не затрагивается — она работает по `TodoistTask.ProjectId` в `TaskProjectFilter` до рендера.

**Rationale**: spec FR-001/FR-002/FR-003; проект уже назван в заголовке; меньше данных в представлении; сортировка/пагинация не зависят от имени проекта.

**Alternatives considered**: оставить `ProjectName` в модели «на будущее» — отклонено (мёртвое поле, риск случайного вывода); показывать проект только в «Входящих» — отклонено (spec: проект не выводится в строках).

## R-04. Инлайн-действие завершения

**Decision**: Для каждой активной задачи в её параграфе — `<tg-button type="callback_data" data="td:tasks:done:<taskId>" style="link">✅</tg-button>`. Текст кнопки — эмодзи ✅; никакого «Выполнить N» и нумерации в подписи. `callback_data` **не меняется** (`TaskCallbackData.BuildDone`), поэтому `CallbackDispatcher`, `CompleteTaskCallbackHandler`, лимит 64 байта и проверка `taskId` по снимку сохраняются.

**Rationale**: spec FR-006/FR-007/FR-008; пользователь просил «эмодзи-ссылку, не текстовую»; переиспользование callback снижает риск и объём изменений.

**Alternatives considered**: отдельный `callback_data`-формат для rich-кнопок — отклонён (не нужно, конвейер тот же); `style="success"` (зелёная кнопка) — допустимо, но у пользователя запрос «не текстовая ссылка», поэтому `link` (без рамки) ближе; текст кнопки только plain-text + `<tg-time>`/`<tg-emoji>` — обычный ✅ подходит.

## R-05. «Показать ещё» внутри rich-сообщения

**Decision**: Кнопку «Показать ещё» оформить как блок `<tg-button-row align="center"><tg-button type="callback_data" data="td:tasks:more">Показать ещё</tg-button></tg-button-row>` в конце rich-сообщения. `reply_markup` для списка задач не используется. `TaskCallbackData.More` не меняется.

**Rationale**: единый способ действий внутри сообщения; сохраняет «кнопки в тексте»; убирает смешение клавиатуры и rich-кнопок.

**Alternatives considered**: оставить `reply_markup` для «Показать ещё» — отклонено (два разных механизма кнопок в одном сообщении, путаница); кнопка-строка внутри того же параграфа — отклонено (пагинация логически отдельный блок).

## R-06. Отметка «выполнено» и конфликт с ✅

**Decision**: Чтобы ✅ не путался с действием, завершённая (в снимке) задача отображается без кнопки, с **отдельной** отметкой: префикс `✔` и зачёркнутое название (`<s>…</s>`), плюс поясняющий текст «(выполнено)» при необходимости. Действие-эмодзи остаётся `✅`.

**Rationale**: MVP 3 (R-11) сохраняла завершённую задачу в сообщении с отметкой; но теперь ✅ занят действием. Разные глифы исключают двусмысленность и случайные повторные нажатия.

**Alternatives considered**: удалять завершённую задачу из сообщения совсем — допустимо спеком («исчезает из списка»), но сильнее расходится с MVP3-поведением снимка; оставить ✅ для обоих — отклонено (путаница); сменить действие на 🎯 — отклонено (менее очевидно).

## R-07. Нейтральная модель rich-сообщения (сохранение слоёв)

**Decision**: В `Application/Abstractions` ввести транспортно-нейтральное представление:

- `TelegramRichMessage(IReadOnlyList<TelegramRichParagraph> Paragraphs, IReadOnlyList<TelegramRichButtonRow> ButtonRows)`;
- `TelegramRichParagraph(IReadOnlyList<ITelegramRichInline> Inlines)`; `ITelegramRichInline` реализуют `TelegramRichText(string Text)` и `TelegramRichAction(string Label, string CallbackData, TelegramButtonStyle Style)`;
- `TelegramRichButtonRow(IReadOnlyList<TelegramRichButton> Buttons)`, `TelegramRichButton(string Label, string CallbackData, TelegramButtonStyle Style)`;
- `enum TelegramButtonStyle { Default, Primary, Success, Danger, Link }`.

`RenderedTaskList` становится `(TelegramRichMessage Message)` (плюс, при необходимости, plain-text fallback-представление). Слой `TodoistBot.Bot` переводит модель в HTML (`sendRichMessage`/`editMessageText`) и в plain-текст + inline-клавиатуру для деградации.

**Rationale**: принцип I — Application не должен зависеть от `Telegram.Bot`. Rich-message HTML-теги (`tg-button`) — деталь Telegram; их генерацию держим в Bot-слое.

**Alternatives considered**: возвращать готовый HTML из Application — отклонено (телеграм-специфика в Application); отдавать `InputRichMessage` из Application — отклонено (прямая зависимость от `Telegram.Bot`); сериализовать блоки в Application — избыточно.

## R-08. HTML-билдер, экранирование и лимиты

**Decision**: `RichMessageHtmlBuilder` собирает HTML из нейтральной модели: параграф → `<p>…</p>`; `TelegramRichAction` → `<tg-button type="callback_data" data="…" style="…">label</tg-button>`; `TelegramRichButtonRow` → `<tg-button-row align="center">…</tg-button-row>`. Пользовательский текст (`Title`) экранируется (`&`, `<`, `>`; `"` в атрибутах). Действующие ограничения сохраняются: название ≤ `MaxTitleLength` (120 графем, существующая `Truncate`); лимиты rich message (32768 символов, 500 блоков, 8 кнопок в строке) не достигаются при порции 10; `callback_data` ≤ 64 байт (существующая проверка).

**Rationale**: экранирование обязательно (иначе название с `<`/`&` ломает разметку и потенциально инъектит теги); лимиты rich message щедрее, чем `sendMessage` (4096), поэтому обрезка по названию сохраняется по продуктовым причинам, а не по техническим.

**Alternatives considered**: Markdown-режим rich message — допустим, но HTML-режим с явным экранированием проще проверить тестами; `skip_entity_detection` — оставить по умолчанию, но тестировать, что названия-URL/@упоминания не портят список (при необходимости включить `SkipEntityDetection`).

## R-09. Деградация (fallback) при недоступности rich-сообщений

**Decision**: Если `sendRichMessage`/`editMessageText(rich_message)` завершается `ApiRequestException` (клиент не поддерживает rich messages, прочие ожидаемые ошибки API), `TelegramMessageSender` деградирует к прежнему представлению: plain-текст (строки задач без проекта, приоритет-эмодзи, срок) + inline-клавиатура, где действия завершения — пронумерованные кнопки (`Выполнить N`) и «Показать ещё». `TryEditRichMessageAsync` возвращает `Result.Failure`, а вызывающий срез при неудаче редактирования повторяет попытку через plain-редактирование либо отправляет короткое RU-сообщение (как `CompleteTaskMessages.CompletedFallback` сейчас).

**Rationale**: spec FR-016/SC-007 (устойчивость, понятное поведение); клиенты без поддержки rich messages не должны ломать `/tasks`; plain-вид — проверенная MVP 3-база.

**Alternatives considered**: падать с ошибкой — отклонено (регрессия UX); всегда plain — отклонено (не выполняет требование «кнопка в тексте»); флаг-конфигурация на весь бот — избыточно (достаточно реакции на ошибку API).

## R-10. Редактирование rich-сообщения и MessageId

**Decision**: «Показать ещё» и завершение редактируют сообщение через `editMessageText` с `rich_message` (без `text`), беря `MessageId` из callback (`TelegramCallback.MessageId`) и снимок из `ITaskListViewStore`. Первичная отправка — `sendRichMessage`, возвращающий `Message` (берём `MessageId`). Существующая обработка ошибок редактирования (`telegram.edit_failed` + короткое подтверждение) сохраняется.

**Rationale**: MVP 3 (R-09/R-11) уже умеет `MessageId` и `Result`-редактирование; меняется только способ формирования содержимого. Callback из rich-кнопок приходит с `message` (режим по умолчанию), `MessageId` доступен.

**Alternatives considered**: редактировать текст (без rich) — отклонено (потеряется инлайн-действие); удалять+отправлять заново — отклонено (засоряет чат и меняет поведение снимка); использовать `inline_message_id` — не нужно (сообщения отправляет сам бот в приватном чате).

**Замечание (Bot API 10.5)**: метод `setMySettings` добавил `callback_query_mode`, при котором callback может прийти с `inline_message_id` вместо `message`. Фича опирается на **режим по умолчанию** (есть `message`); если поведение изменится, `CallbackDispatcher`/хендлеры должны трактовать отсутствие `MessageId` как `ViewExpired` (уже так делают). Это фиксируется в контракте.

## R-11. Что сохраняется и что переопределяется

**Decision**: Переопределяются для `/tasks` только:
- MVP 3 FR-010/FR-015 «каждая задача отображает проект и приоритет P1–P4» → проект убирается из строки, приоритет — эмодзи **перед** названием (spec FR-023);
- MVP 3 FR-012 и фича 005 FR-008 — **порядок**: вместо «срок ↑ → без срока; внутри — P1→P4, затем название» вводится «со сроком ↑ → без срока; внутри — новые выше (дата создания ↓), при равенстве — P1→P4, затем название» (R-13);
- MVP 3 FR-017 в части **раскладки** кнопок завершения (отдельный нумерованный ряд → эмодзи-действие в строке);
- фича 005 FR-007 в части «каждая задача отображает проект».

Сохраняются без изменений: только активные задачи; порция 10 + «Показать ещё»; завершение (принадлежность, идемпотентность, устаревшие нажатия); фильтрация по эффективному проекту (фича 005); заголовок; ошибки (`Result` + RU); per-user изоляция/сериализация; отсутствие секретов и постоянной копии задач.

**Rationale**: spec FR-016…FR-023; минимальный диф; обратная совместимость кроме явно зафиксированного изменения представления и порядка.

## R-12. Параллелизм, изоляция, безопасность

**Decision**: Ничего не меняется в `UpdateRouter`/`ITelegramUserLock`/`CallbackDispatcher`: команды и callback одного пользователя сериализованы, разные пользователи параллельны. Проверка владельца задачи по снимку (`TaskListView.OwnerTelegramUserId` + `TodoistAccountId`) сохраняется. Rich-message HTML использует только экранированный пользовательский текст и `callback_data` без секретов/содержимого. Названия/содержимое задач и токены не логируются (существующий `SensitiveDataDestructuringPolicy` сохраняется).

**Rationale**: принципы II/III/V; spec FR-013/FR-015/FR-020/FR-021.

## R-13. Сортировка: срок ↑, затем новые

**Decision**: Порядок списка (spec FR-006…FR-009a):

1. **Первичный ключ — наличие срока**: все задачи со сроком выше всех задач без срока.
2. **Внутри группы «со сроком»** — по возрастанию срока (`DueSortKey`, как MVP 3): ближайший срок выше.
3. **Внутри группы «без срока»** — по убыванию даты создания (`AddedAt`, R-14): самая новая выше; задачи без известной даты — в конце группы.
4. **При равенстве ключей** — по важности `P1`→`P4` (`PrioritySortKey`), затем по названию (`StringComparer.OrdinalIgnoreCase`), затем по `TaskId` (детерминизм).

Порядок применяется к отфильтрованному по проекту набору **до** пагинации; «Показать ещё» продолжает тот же порядок (spec FR-009a).

**Rationale**: ответ пользователя на уточнение («Срок ↑, затем новые»): задачи со сроком сохраняют привычный порядок по ближайшему сроку, а задачи без срока — обратно-хронологический. Это меняет MVP3-FR-012 (сортировка по приоритету как основной ключ больше не используется) — явно зафиксировано в FR-023. Приоритет остаётся вторичным ключом, поэтому важные задачи не «теряются» при равных датах.

**Alternatives considered**: «новые везде» (срок влияет только на группу) — отклонено пользователем (ближайший срок внутри группы был бы потерян); оставить MVP3-порядок — отклонено (противоречит запросу «первой — самая новая»); не сохранять приоритет как вторичный ключ — отклонено (теряется детерминизм и важность при равных датах).

## R-14. Дата создания задачи: `added_at` в read-model

**Decision**: Добавить в read-model `TodoistTask` поле `AddedAt` (`DateTimeOffset?`) и в `TaskDto` — `added_at` (`DateTimeOffset?`), маппить в `MapTask`. Использовать как ключ сортировки группы «без срока» (R-13). При отсутствии/некорректном значении — `null` (задача считается самой старой в группе; порядок остаётся детерминированным).

**Rationale**: Todoist API v1 (`GET /api/v1/tasks`, схема `ItemSyncView`) возвращает `added_at` — «Date and time when the task was created». Поле не является секретом и не расширяет доступ; это read-model, в БД не сохраняется. Без него требование «самая новая выше» невыполнимо. Расширение `TodoistTask`/`TaskDto` — минимальное и не меняет контракт остальных сценариев.

**Alternatives considered**: `updated_at` — отражает правку, не создание (не «новая задача» в смысле пользователя); `child_order`/`order_key` — порядок в проекте, не хронология; `completed_at` — не применимо к активным; вычислять «новизну» по `id` — ненадёжно (opaque, не сортируемый по времени).

## R-15. Тест-стратегия (принцип VII)

**Decision**:
- **Unit**: `MapAndSort` без проекта; эмодзи приоритета **перед** названием; порядок «со сроком ↑ → без срока; внутри без срока — новые выше; равенство → P1→P4 → название»; задача без `added_at` — в конце группы; `Render` → нейтральная модель: параграф без проекта, приоритет перед названием, ровно одно инлайн-действие на задачу с корректным `callback_data`, отсутствие нумерованных «Выполнить N», «Показать ещё» как кнопка-строка, глобальная нумерация, обрезка длинного названия; `RichMessageHtmlBuilder`: структура HTML, экранирование `&<>"`, стили, отсутствие секретов, лимиты; fallback-билдер (plain + клавиатура); `TasksCommandHandler`/`TasksPageCallbackHandler`/`CompleteTaskCallbackHandler` — rich-отправка/редактирование, идемпотентность, `ViewExpired`/`NotInView`, деградация при ошибке rich; маппинг `added_at`; изоляция `TelegramUserId`; `/help`,`/start`.
- **Integration**: `/tasks` end-to-end (заголовок, строки без проекта, приоритет перед названием, порядок, инлайн-действие), завершение по инлайн-действию обновляет сообщение, пагинация с сохранением порядка, недоступность Todoist, per-user изоляция, отсутствие секретов в логах.
- Nullable/TreatWarningsAsErrors; без `!`/`#pragma` без обоснования; без изменения бизнес-логики без тестов.

**Rationale**: принцип VII; покрыть новые ветки порядка/представления/деградации, не сломав существующие сценарии.

---

## Re-check (post-design)

Constitution Check пере-оценён после Phase 1 ([data-model.md](./data-model.md), [contracts/task-list-rendering.md](./contracts/task-list-rendering.md), [contracts/telegram-rich-message.md](./contracts/telegram-rich-message.md), [quickstart.md](./quickstart.md)):

- **I PASS** — нейтральная модель в Application, HTML/Telegram — в Bot; слои не нарушены.
- **II PASS** — всё под `TelegramUserId` + персональной привязкой; проверка принадлежности по снимку; чужие данные не показываются/не завершаются.
- **III PASS** — async + `CancellationToken`; per-user lock; идемпотентность; устаревшие нажатия безопасны.
- **IV PASS** — новых шагов FSM нет; неожиданное состояние → RU-сброс.
- **V PASS** — экранирование пользовательского текста; `callback_data` без секретов/содержимого; логи без PII; OAuth2/токены не трогаются.
- **VI PASS** — `Result`-редактирование + fallback; ожидаемые ошибки транспорта не выбрасываются.
- **VII PASS** — Nullable/TreatWarningsAsErrors; unit+integration планируются; миграции/новые данные не требуются.
- **Governance PASS** — поправок конституции не нужно; переопределение для `/tasks` (представление и порядок) зафиксировано (R-11, spec FR-023); прежние файлы фич не правятся этой командой; Complexity Tracking пуст.

**Result: PASS.**
