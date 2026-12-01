# Contract: Нейтральная модель ↔ Telegram Rich Message — дополнение (фича 007)

**Feature**: [spec.md](../spec.md) | **Plan**: [../plan.md](../plan.md) | **Data model**: [../data-model.md](../data-model.md) | **Research**: [../research.md](../research.md)

Дополнение к контракту фичи 006 (`specs/006-task-list-format/contracts/telegram-rich-message.md`). Фича 006 ввела транспортно-нейтральную модель и механизм `rich_message` (HTML) в `sendRichMessage`/`editMessageText`. Фича 007 добавляет **полужирный** инлайн-элемент и уточняет семантику инлайн-действия (чекбокс). Пункты, не упомянутые здесь, действуют без изменений.

## 1. Дополнение модели

| Модель | HTML | Назначение |
|--------|------|-----------|
| `TelegramRichBold(text)` (НОВОЕ) | `<b>` + экранированный текст + `</b>` | Полужирное название для задач `P1`/`P2` |

Прочие элементы без изменений: `TelegramRichText` → экранированный текст; `TelegramRichAction` → `<tg-button type="callback_data" data="…" style="…">label</tg-button>`; `TelegramRichParagraph` → `<p>…</p>`; `TelegramRichButtonRow` → `<tg-button-row align="center">…</tg-button-row>`.

**Экранирование**: в тексте — `&`→`&amp;`, `<`→`&lt;`, `>`→`&gt;`; в атрибутах дополнительно `"`→`&quot;`. Действует и внутри `<b>…</b>` (название может содержать `<`, `&`, `"`).

## 2. Инлайн-действие-чекбокс

- `TelegramRichAction.Label` = `⬜` (завершение) или `☑️` (возврат).
- `TelegramRichAction.CallbackData` = `td:tasks:done:<taskId>` или `td:tasks:reopen:<taskId>` (1–64 байта).
- Стиль = `TelegramButtonStyle.Link` → атрибут `style="link"`.

## 3. Вызовы Telegram Bot API (без изменений механизма)

- **Отправка**: `SendRichMessage(chatId, richMessage: new InputRichMessage { Html = … })` → `Message` → `TelegramSentMessage(Message.MessageId)`.
- **Редактирование**: `EditMessageText(chatId, messageId, richMessage: new InputRichMessage { Html = … })` (без `text`).
- **Fallback при `ApiRequestException`**: отправить/отредактировать plain-текст + inline-клавиатуру (`SendTextWithKeyboardAsync` / `TryEditTextWithKeyboardAsync`); кнопки-чекбоксы — `⬜/☑️ <название>` + «Показать ещё».

## 4. Callback-контракт

- `TelegramCallback.MessageId` = `CallbackQuery.Message.MessageId` → снимок `ITaskListViewStore`.
- Данные: `td:tasks:done:<taskId>`, `td:tasks:reopen:<taskId>`, `td:tasks:more` (`TaskCallbackData`).
- Если `MessageId` отсутствует — обработчик отвечает `ViewExpired`, действие не выполняется.

## 5. Лимиты и безопасность

- `callback_data` 1–64 байта; rich message ≤ 32768 символов, ≤ 500 блоков, ≤ 8 кнопок в строке.
- Никаких секретов/токенов/персональных данных в HTML и `callback_data`.
- HTML генерируется только из нейтральной модели; «сырой» HTML из пользовательских данных не вставляется.

## 6. Зависимости

- `Telegram.Bot` 22.10.5 (Bot API 10.5): HTML rich message, `<b>` — стандартный тег. Новых пакетов не требуется.
