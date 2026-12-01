# Contract: `/add` — удаление команды и обновление открытого списка (фича 010)

**Feature**: [spec.md](../spec.md) | **Plan**: [../plan.md](../plan.md) | **Data model**: [../data-model.md](../data-model.md) | **Research**: [../research.md](../research.md)

Дополнение к контракту `/add` (MVP 3 / фича 004). Создание задачи, выбор целевого проекта, подтверждение и обработка ошибок сохраняются; добавляются **удаление сообщения с командой** (best-effort) и **обновление/замена открытого списка**.

## 1. Поток `/add <текст>`

```text
1. Извлечь аргументы и провалидировать текст.
     Ошибка → удалить сообщение с командой (best-effort) → отправить RU-подсказку.
2. ResolveTargetForCreateAsync (текущий выбор проекта, фича 004).
     Ошибка → удалить команду → отправить RU-ошибку; задача не создаётся.
3. Создать задачу в выбранном проекте/«Входящих» (TodoistTaskAccess, свой токен, таймаут).
     Ошибка → удалить команду → отправить RU-ошибку.
4. Удалить сообщение с командой (best-effort; результат не показывается).
5. Отправить подтверждение создания (название проекта + ссылка) — как MVP 3/фича 004.
6. Обновить открытый список (best-effort; см. §3).
```

- Удаление команды выполняется и при успехе, и при отказе (FR-012).
- Ошибка удаления (устарело >48 ч, нет прав, транспорт) **проглатывается** и не влияет на создание задачи и обновление списка (FR-012, Assumptions).

## 2. Удаление сообщения с командой

| Шаг | Значение |
|-----|----------|
| Источник `MessageId` | `CommandContext.MessageId` (проброшен из `UpdateRouter`, §4) |
| Вызов | `ITelegramMessageSender.TryDeleteMessageAsync(TelegramUserId, int messageId, CancellationToken)` |
| Транспорт | `ITelegramBotClient.DeleteMessage(chatId, messageId)` (Bot-слой) |
| Результат | `Result` (best-effort; не показывается пользователю) |
| Нет `MessageId` | Удаление не выполняется |

## 3. Обновление/замена открытого списка (`AddTaskListRefresher.RefreshAsync`)

```text
1. latest = ITaskListViewStore.GetLatestAsync(userId)
     провал (нет списка/истёк) → выход.
2. TodoistTaskAccess.ExecuteAsync (per-user lock, свой токен, общий таймаут):
     view.TodoistAccountId ≠ access.TodoistUserId → выход.
     snapshot = TaskListLoader.LoadAsync(userId, access)   // ТЕКУЩИЙ эффективный проект
3. Ошибка/лимит/таймаут загрузки → выход (список не трогаем).
4. snapshot.Items пусто → RenderNotice(EmptyInProject(projectName, isInbox))
     → TryEditRichMessageAsync(view.MessageId) → при успехе RemoveAsync(view.MessageId).
5. Иначе → newView = view { Items, ProjectFilterId, ProjectName, IsInbox,
            PageIndex = clamp(view.PageIndex, 0, totalPages-1), CreatedAtUtc = now }
     → Render(newView) → TryEditRichMessageAsync(view.MessageId)
     → при успехе SaveAsync(newView).
6. TryEditRichMessageAsync вернул ошибку → TryDeleteMessageAsync(view.MessageId)
     + SendRichMessageAsync(rendered) → SaveAsync(newView with { MessageId = sent.MessageId })
     — «удалить устаревший и показать новый».
```

- В нормальном случае новое сообщение-список **не** отправляется: число сообщений списка не растёт (SC-004).
- Если открытого списка нет — `/add` ограничивается удалением команды и подтверждением (FR-016).
- Если новая задача не входит в текущий эффективный проект, список всё равно обновляется консистентно; задача видна в подтверждении (FR-019).

## 4. Проброс `MessageId`

| Слой | Изменение |
|------|-----------|
| `LongPollingService` | `RouteMessageAsync(profile, message.Text, message.MessageId, ct)` |
| `IBotUpdateRouter.RouteMessageAsync` | `(profile, text, long? messageId, ct)` |
| `UpdateRouter` | `new CommandContext(profile.TelegramUserId, text, user, messageId)` |
| `CommandContext` | Новое поле `long? MessageId = null` |

### 4.1. Хранилище «последний открытый список»

| Метод | Поведение |
|-------|-----------|
| `GetLatestAsync(TelegramUserId, ct)` | Последний по времени снимок пользователя из in-memory-индекса; проверка владельца и срока (`ViewLifetimeMinutes`), иначе `Result.Failure(ViewExpired)` |
| `SaveAsync(view, ct)` | Сохраняет снимок и обновляет индекс «последний `MessageId`» для владельца |
| `GetAsync`/`RemoveAsync` | При истечении/удалении последнего сообщения индекс очищается |

## 5. Граничные случаи и ошибки

| Ситуация | Поведение |
|----------|-----------|
| Открытого списка нет | Только удаление команды + подтверждение; список не навязывается |
| Снимок истёк/отсутствует | `GetLatestAsync` → провал; список не трогается; подтверждение показывается |
| Не удалось удалить команду | Ошибка проглатывается; задача и список не страдают |
| Ошибка/лимит/таймаут Todoist при обновлении | Текущий список не трогается; создание задачи имеет свой корректный результат |
| Ошибка редактирования списка | Устаревшее сообщение удаляется (best-effort) и отправляется свежий список |
| Сообщение списка удалено вручную | Попытка редактирования/удаления безопасна, ошибка не показывается |
| Чужой пользователь | `GetLatestAsync` возвращает только снимок владельца; чужое сообщение не редактируется/не удаляется |
| Пустой/слишком длинный текст | Команда отклоняется RU-подсказкой; команда удаляется (best-effort) |

## 6. Ограничения и безопасность

- `MessageId` не является секретом; содержимое задачи и токены в логи/сообщения/callback не попадают.
- Все операции — в контексте `TelegramUserId`; доступ к чужому снимку/сообщению невозможен (принцип II).
- Обновление и удаление асинхронны (`CancellationToken`), выполняются под per-user lock; неудачи безопасны (принцип III).
- Ожидаемые ошибки — через `Result`/best-effort, без исключений для управления потоком (принцип VI).

## 7. Переопределение относительно MVP 3 / фичи 004

- Добавляются удаление сообщения с командой и обновление/замена открытого списка.
- Создание задачи, целевой проект (no silent Inbox), подтверждение и RU-ошибки сохраняются (spec FR-028).
