# Contract: Нейтральная модель ↔ Telegram Rich Message — дополнение (фича 009)

**Feature**: [spec.md](../spec.md) | **Plan**: [../plan.md](../plan.md) | **Data model**: [../data-model.md](../data-model.md) | **Research**: [../research.md](../research.md)

Дополнение к контрактам фич 006/007 (`specs/007-task-checkbox-format/contracts/telegram-rich-message.md`). Фича 009 добавляет **второстепенный инлайн-элемент** для срока задачи и уточняет формат строки списка. Пункты, не упомянутые здесь, действуют без изменений.

## 1. Дополнение модели

| Модель | HTML | Назначение |
|--------|------|-----------|
| `TelegramRichMuted(text)` (НОВОЕ) | `<i>` + экранированный текст + `</i>` | Второстепенный срок (дата/«Без срока») — менее настойчивое выделение, чем название |

Прочие элементы без изменений: `TelegramRichText` → экранированный текст; `TelegramRichBold` → `<b>…</b>`; `TelegramRichAction` → `<tg-button type="callback_data" data="…" style="…">label</tg-button>`; `TelegramRichParagraph` → `<p>…</p>`; `TelegramRichButtonRow` → `<tg-button-row align="center">…</tg-button-row>`.

**Экранирование**: в тексте — `&`→`&amp;`, `<`→`&lt;`, `>`→`&gt;`; в атрибутах дополнительно `"`→`&quot;`. Действует и внутри `<i>…</i>` (срок может содержать `<`, `&`, `"`).

**Обоснование `<i>`**: среди инлайн-типов rich message (`Bold`, `Italic`, `Underline`, `Strikethrough`, `Spoiler`, `Marked`, `Code`) нет управления цветом; курсив — общепринятое второстепенное выделение без потери читаемости (R-03). Именование `Muted` выражает намерение; при появлении приглушённого цвета в rich message маппинг меняется только в Bot-слое.

## 2. Формат строки и сообщения

```text
Проект «<Имя проекта | Входящие>».
Задачи: <N>. Показаны <X>–<Y>.

[<отступ>][⬜|☑️] <название> · <срок>
...

[‹ Назад]              [Показать ещё]
[🔄 Обновить]
```

Параграф строки задачи — последовательность инлайнов:

| # | Инлайн | Содержимое |
|---|--------|-----------|
| 1 | `TelegramRichText` | отступ `\u00A0` × (`min(Depth, MaxIndentDepth)` × `TreeIndentSize`); у корней отсутствует |
| 2 | `TelegramRichAction` | чекбокс `⬜`/`☑️` (`td:tasks:done:<id>` / `td:tasks:reopen:<id>`, style `link`) |
| 3 | `TelegramRichText` | `" "` (пробел) |
| 4 | `TelegramRichBold` \| `TelegramRichText` | название (жирное для `P1`/`P2`) |
| 5 | `TelegramRichText` | `" · "` (разделитель) |
| 6 | `TelegramRichMuted` | срок (дата[/время] или «Без срока») — второстепенный |

Строка навигации и строка обновления — `TelegramRichButtonRow` (см. [tasks-list-navigation.md](./tasks-list-navigation.md) §1).

## 3. Fallback (plain-текст)

- Механизм отправки fallback **не меняется** (plain-текст + inline-клавиатура, без `parse_mode`).
- Текст строки: `[отступ]⬜/☑️ <название> · <срок>` — срок не выделяется жирным, отделён разделителем (читаемо, R-04).
- Клавиатура: строки `⬜/☑️ <название>` по задачам + строка навигации («‹ Назад»/«Показать ещё» — что применимо) + строка «🔄 Обновить».

## 4. Вызовы Telegram Bot API (без изменений механизма)

- **Отправка**: `SendRichMessage(chatId, richMessage: new InputRichMessage { Html = … })`.
- **Редактирование**: `EditMessageText(chatId, messageId, richMessage: new InputRichMessage { Html = … })`.
- **Fallback при `ApiRequestException`**: plain-текст + inline-клавиатура.
- Навигация и обновление используют `EditMessageText` существующего `MessageId`; новых сообщений не создаётся.

## 5. Callback-контракт

- `TelegramCallback.MessageId` = `CallbackQuery.Message.MessageId` → снимок `ITaskListViewStore`.
- Данные: `td:tasks:done:<taskId>`, `td:tasks:reopen:<taskId>`, `td:tasks:page:<N>`, `td:tasks:refresh`, legacy `td:tasks:more` (`TaskCallbackData`).
- Если `MessageId` отсутствует — обработчик отвечает `ViewExpired`, действие не выполняется.

## 6. Лимиты и безопасность

- `callback_data` 1–64 байта; rich message ≤ 32768 символов, ≤ 500 блоков, ≤ 8 кнопок в строке.
- Никаких секретов/токенов/персональных данных в HTML и `callback_data`.
- HTML генерируется только из нейтральной модели; «сырой» HTML из пользовательских данных не вставляется.

## 7. Зависимости

- `Telegram.Bot` 22.10.5: HTML rich message; `<b>` и `<i>` — стандартные теги rich-text (`RichTextBold`, `RichTextItalic`). Новых пакетов не требуется.
