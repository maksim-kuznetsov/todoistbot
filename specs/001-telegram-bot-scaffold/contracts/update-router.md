# Contract: Роутер входящих апдейтов (MVP 1)

Внутренний контракт между транспортным слоем (`TodoistBot.Bot`) и прикладным (`TodoistBot.Application`). Определяет, как входящие обновления Telegram маршрутизируются в вертикальные срезы с обязательной передачей `TelegramUserId` и `CancellationToken`. Соответствует FR-001, FR-002, FR-008.

## Назначение

Отвязать Application от типов `Telegram.Bot` (`Update`, `Message`, `CallbackQuery`): транспорт преобразует апдейт в примитивы и вызывает роутер.

## Абстракции (Application)

### `IBotUpdateRouter`

```text
Task<Result> RouteMessageAsync(
    TelegramUserId telegramUserId,
    string? text,
    CancellationToken cancellationToken)

Task<Result> RouteCallbackAsync(
    TelegramUserId telegramUserId,
    string callbackData,
    CancellationToken cancellationToken)
```

- `TelegramUserId` — value object (обёртка над `long`), обязателен (принцип II).
- `text` — `null`, если сообщение без текста (вложение, стикер и т. п.).
- `CancellationToken` — обязателен и пробрасывается во все нижележащие вызовы (принцип III).
- Возвращает `Result` — ожидаемые исходы (обработано, неизвестно) не приводят к исключениям (принцип VI).

### `ITelegramMessageSender`

Позволяет срезам отправлять ответ, не зная о `ITelegramBotClient`:

```text
Task SendTextAsync(
    TelegramUserId telegramUserId,
    string text,
    CancellationToken cancellationToken)
```

### `ITelegramUserLock`

```text
Task<IDisposable> AcquireAsync(
    TelegramUserId telegramUserId,
    CancellationToken cancellationToken)
```

- Гарантирует, что обработка одного `TelegramUserId` сериализуется; разные пользователи не блокируют друг друга (FR-008, принцип III).

## Порядок обработки апдейта (обязательный)

```text
1. Транспорт: получен Update (Long Polling)
2. Извлечь TelegramUserId; если отсутствует — залогировать и пропустить
3. Взять per-user lock: await _lock.AcquireAsync(TelegramUserId, ct)   [сериализация по пользователю]
4. Обеспечить регистрацию/обновление User (UserRegistrationService)
5. Определить вид апдейта:
      Message (text начинается с '/')  -> CommandDispatcher -> срез команды
      Message (текст)                  -> UnknownMessageHandler
      Message (без текста)             -> UnknownMessageHandler (понятный ответ)
      CallbackQuery                    -> CallbackDispatcher -> срез/подсказка
6. Выполнить срез; получить Result (успех/ожидаемая ошибка)
7. Ожидаемая ошибка -> ответ пользователю на русском; лог с TelegramUserId
8. Освободить lock; залогировать итог (команда + TelegramUserId, без чувствительных данных)
```

## Точки маршрутизации

| Вид апдейта | Условие | Обработчик (срез) |
|-------------|---------|-------------------|
| Message | текст — поддерживаемая команда | `StartCommandHandler` / `HelpCommandHandler` |
| Message | текст — неизвестная команда (`/...`) | `UnknownMessageHandler` |
| Message | произвольный текст | `UnknownMessageHandler` |
| Message | нет текста (вложение) | `UnknownMessageHandler` |
| CallbackQuery | любой `callback_data` | `CallbackDispatcher` (MVP: вежливая подсказка) |

## Логирование (Serilog)

- Логируются: вид апдейта, имя команды, `TelegramUserId` (структурное свойство), результат.
- MUST NOT логироваться: токен бота, строка подключения, будущие токены Todoist, содержимое персональных сообщений сверх необходимого (FR-009, принцип V).

## Гарантии

- Порядок обработки одного пользователя — строго последовательный (FR-008, SC-003).
- Разные пользователи обрабатываются параллельно; их задержки не влияют друг на друга (SC-004).
- Неизвестный ввод всегда даёт понятный ответ и не приводит к необработанному исключению (FR-007, SC-005).
