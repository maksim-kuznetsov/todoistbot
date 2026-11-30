# Quickstart: Каркас многопользовательского Telegram-бота (MVP 1)

Руководство для локального запуска и проверки каркаса. Не содержит полного кода — только команды и ожидаемые результаты. Детали модели — в [data-model.md](./data-model.md), контракты — в [contracts/](./contracts/).

## Предварительные требования

- .NET SDK 10.
- Telegram-аккаунт и бот-токен, полученный у `@BotFather`.
- (Опционально) PostgreSQL — только если проверяете переключение провайдера; по умолчанию используется SQLite.

## 1. Восстановление и сборка

```powershell
dotnet restore
dotnet build -warnaserror
```

Ожидаемо: сборка без предупреждений (включены `Nullable` и `TreatWarningsAsErrors` — принцип VII).

## 2. Настройка секретов

Токен бота и строку подключения НЕ коммитим. Для локального запуска используем User Secrets в проекте точки входа:

```powershell
cd src/TodoistBot.Bot
dotnet user-secrets init
dotnet user-secrets set "TelegramBot:Token" "<ваш-токен-от-BotFather>"
dotnet user-secrets set "Database:Provider" "Sqlite"
dotnet user-secrets set "Database:ConnectionString" "Data Source=todobot.db"
```

Альтернатива — переменные окружения (`TelegramBot__Token`, `Database__ConnectionString`, `Database__Provider`).

## 3. Миграции БД

```powershell
# Создание миграции (уже в репозитории — только для справки)
dotnet ef migrations add InitialCreate --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot

# Применение (обычно автоматически при старте в Development; вручную — командой)
dotnet ef database update --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot
```

Ожидаемо: создан файл БД SQLite и таблица `Users` с уникальным индексом по `TelegramUserId`.

## 4. Запуск бота (Long Polling)

```powershell
dotnet run --project src/TodoistBot.Bot
```

Ожидаемо: приложение стартует Minimal API, `LongPollingService` начинает приём обновлений; в логах Serilog — запись о запуске polling.

## 5. Проверка сценариев (ручная)

Найдите своего бота в Telegram и выполните:

| Шаг | Действие | Ожидаемый результат |
|-----|----------|---------------------|
| 1 | `/start` | Приветствие по имени; сообщение, что аккаунт Todoist не привязан; в БД появилась запись `Users` |
| 2 | `/start` повторно | Приветствие по имени; новой записи НЕ создано (SC-002) |
| 3 | `/help` | Список команд `/start`, `/help` с описаниями на русском |
| 4 | `привет` (произвольный текст) | Понятный ответ + подсказка доступных команд |
| 5 | `/foo` | «Команда не распознана» + подсказка доступных команд |
| 6 | отправить фото/стикер | Понятный ответ о поддерживаемых действиях (без ошибки) |
| 7 | изменить имя в Telegram и снова `/start` | Приветствие обновлённым именем; `CreatedAtUtc` не изменился |

## 6. Автоматические тесты

```powershell
dotnet test
```

Ожидаемо: проходят юнит-тесты
- команды `/start`, `/help`, неизвестный ввод;
- роутинг message vs callback;
- переходы/обработка FSM при некорректном шаге;
- изоляция данных между разными `TelegramUserId`.

## 7. Проверка защиты от гонок (нагрузочно)

- Отправить от одного пользователя подряд 10 быстрых сообщений → обработка сериализуется, состояние диалога консистентно (SC-003).
- Одновременно писать с двух разных Telegram-аккаунтов → запросы обрабатываются параллельно, без взаимной блокировки (SC-004).
- В логах для каждого действия есть связка «команда + TelegramUserId», и отсутствуют токены/персональные данные (SC-006).

## 8. (Опционально) Переключение на PostgreSQL

```powershell
dotnet user-secrets set "Database:Provider" "Postgres"
dotnet user-secrets set "Database:ConnectionString" "Host=localhost;Database=todobot;Username=postgres;Password=postgres"
dotnet ef database update --project src/TodoistBot.Infrastructure --startup-project src/TodoistBot.Bot
dotnet run --project src/TodoistBot.Bot
```

Ожидаемо: те же сценарии работают без изменения кода Application (FR-012).

## Критерии готовности MVP-1

- [ ] Бот принимает обновления в режиме Long Polling.
- [ ] Первое обращение автоматически регистрирует пользователя; повторное — обновляет без дубликатов.
- [ ] `/start` и `/help` работают; неизвестный ввод даёт понятный ответ.
- [ ] Обработка одного пользователя сериализована; разные пользователи — параллельны.
- [ ] Логи структурированы, `TelegramUserId` присутствует, чувствительные данные отсутствуют.
- [ ] SQLite по умолчанию, PostgreSQL — переключением строки подключения.
