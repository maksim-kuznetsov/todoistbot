# Contract: Нейтральная модель ↔ Telegram Rich Message (фича 006)

**Feature**: [spec.md](../spec.md) | **Plan**: [../plan.md](../plan.md) | **Data model**: [../data-model.md](../data-model.md) | **Research**: [../research.md](../research.md)

Контракт между слоями Application и Bot: как транспортно-нейтральная модель насыщенного сообщения преобразуется в Telegram Rich Message и во fallback-представление. Механизм: `rich_message` (HTML) в `sendRichMessage` / `editMessageText`; Bot API 10.1+; библиотека `Telegram.Bot` 22.10.5 (Bot API 10.5).

## 1. Абстракция `ITelegramMessageSender` (дополнение)

| Метод | Назначение |
|-------|-----------|
| `SendRichMessageAsync(userId, TelegramRichMessage message, TelegramRichFallback fallback, ct) : Task<TelegramSentMessage>` | Отправить насыщенное сообщение; возвращает `MessageId`; при неподдержке — `fallback`. |
| `TryEditRichMessageAsync(userId, messageId, TelegramRichMessage message, TelegramRichFallback fallback, ct) : Task<Result>` | Отредактировать насыщенное сообщение; ожидаемая ошибка транспорта → `Result.Failure`; при неподдержке — `fallback`. |

Существующие методы (`SendTextAsync`, `SendTextWithKeyboardAsync`, `TryEditTextWithKeyboardAsync`, `SendTextWithUrlButtonAsync`, `SendTextWithCallbackButtonsAsync`, `AnswerCallbackAsync`) сохраняются и используются другими сценариями (`/project`, `/link`, `/status`, `/unlink`, ошибки).

## 2. Нейтральная модель → HTML

| Модель | HTML |
|--------|------|
| `TelegramRichText(text)` | экранированный текст |
| `TelegramRichAction(label, callbackData, style)` | `<tg-button type="callback_data" data="<callbackData>" style="<style>"><label></tg-button>` |
| `TelegramRichParagraph(inlines)` | `<p>…</p>` (инлайны подряд) |
| `TelegramRichButtonRow(buttons)` | `<tg-button-row align="center">…</tg-button-row>` |
| `TelegramRichFallback(text, buttonRows)` | plain-текст + inline-клавиатура (не HTML) |
| `TelegramButtonStyle.Link` | `style="link"` (без рамки; только для callback-кнопок) |
| `TelegramButtonStyle.Default` | атрибут `style` не выводится |

**Экранирование**: в тексте — `&`→`&amp;`, `<`→`&lt;`, `>`→`&gt;`; в значениях атрибутов дополнительно `"`→`&quot;`. Экранирование обязательно и покрывается тестами (название задачи может содержать `<`, `&`, `"`).

**Переводы строк**: в HTML rich message не создают перенос; каждая строка задачи — отдельный `<p>`.

## 3. Вызовы Telegram Bot API

- **Отправка**: `SendRichMessage(chatId, richMessage: new InputRichMessage { Html = … })` → `Message` → `TelegramSentMessage(Message.MessageId)`.
- **Редактирование**: `EditMessageText(chatId, messageId, richMessage: new InputRichMessage { Html = … })` (без `text`).
- **Fallback при `ApiRequestException`**: отправить/отредактировать plain-текст + inline-клавиатуру (`SendTextWithKeyboardAsync` / `TryEditTextWithKeyboardAsync`); кнопки завершения — нумерованные `Выполнить N` + `Показать ещё`.

Примечание: в rich message не выставляем `reply_markup`, если все действия — инлайн-кнопки/кнопка-строки внутри сообщения.

## 4. Callback-контракт (без изменений)

- Инлайн-кнопка `type="callback_data"` шлёт боту `CallbackQuery` с тем же `data` и `message` (режим по умолчанию Bot API).
- `TelegramCallback.MessageId` = `CallbackQuery.Message.MessageId` → снимок `ITaskListViewStore`.
- Данные: `td:tasks:done:<taskId>` и `td:tasks:more` — как в MVP 3 (`TaskCallbackData`).
- Если `MessageId` отсутствует (`callback_query_mode` = `inline_message_id` или нет сообщения) — обработчик отвечает `ViewExpired`, действие не выполняется.

## 5. Лимиты и безопасность

- `callback_data` 1–64 байта; rich message ≤ 32768 символов, ≤ 500 блоков, ≤ 8 кнопок в строке.
- Никаких секретов/токенов/персональных данных в HTML и `callback_data`.
- HTML генерируется только из нейтральной модели; «сырой» HTML из пользовательских данных не вставляется.

## 6. Зависимости

- `Telegram.Bot` 22.10.5 (Bot API 10.5): типы `InputRichMessage`, `RichMessageButton`, `RichTextButton`, `RichBlockButtons`, `RichMessageButtonStyle`; extension-методы `SendRichMessage`, `EditMessageText(... InputRichMessage ...)`.
- Новых пакетов не требуется.
