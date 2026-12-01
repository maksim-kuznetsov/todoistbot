# Implementation Plan: Привязка аккаунта Todoist через OAuth2 (MVP 2)

**Branch**: `002-todoist-account-link` | **Date**: 2026-11-30 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/002-todoist-account-link/spec.md`

## Summary

Второй инкремент добавляет безопасную привязку аккаунта Todoist через OAuth2 authorization code flow. Бот выдаёт одноразовую ссылку на страницу согласия Todoist, принимает результат на публичном HTTPS-эндпоинте `/todoist/oauth/callback`, обменивает код на access/refresh токены, проверяет аккаунт через `GET /api/v1/user`, шифрует токены через ASP.NET Core Data Protection и сохраняет привязку 1:1 к пользователю. Реализуются команды `/link`, `/status`, `/unlink`, `/cancel`, inline-подтверждение отвязки, автоматическое продление доступа с учётом ротации refresh token и отзыв доступа при отвязке. Все операции изолированы по `TelegramUserId`, сериализуются по пользователю и не выводят секреты в чат, логи или страницы возврата.

Технический подход: вертикальные срезы в `TodoistBot.Application` (`Todoist/Link`, `Todoist/Status`, `Todoist/Unlink`, `Todoist/Authorization`), доменные сущности `TodoistBinding` и `TodoistAuthorizationRequest`, EF Core-конфигурации и репозитории с фильтром по владельцу, типизированные HTTP-клиенты Todoist OAuth API и Todoist API v1, Minimal API endpoint для callback, расширение транспортных абстракций Telegram для URL-кнопок, callback-кнопок и ответа на callback.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (`net10.0`)

**Primary Dependencies**: `Telegram.Bot` 22.10.5 (существующая), Entity Framework Core 10.0.15, `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `Microsoft.EntityFrameworkCore.Sqlite` 10.0.15, `Microsoft.Extensions.Http.Resilience` (актуальная стабильная версия под .NET 10), ASP.NET Core Data Protection (в составе framework), `Serilog.AspNetCore` 11.0.0, `Microsoft.Extensions.Options`

**Storage**: EF Core Code First. Локально — SQLite, в проде — PostgreSQL. Новые таблицы: `TodoistBindings` (1:1 к `Users`), `TodoistAuthorizationRequests` (0..1 активный запрос на пользователя). Токены хранятся только в зашифрованном виде (Data Protection). Ключи Data Protection — в конфигурируемом каталоге (в Docker — volume).

**Testing**: `xUnit` + `NSubstitute` + `FluentAssertions` (юнит-тесты срезов, FSM, token manager); новый проект `tests/TodoistBot.IntegrationTests` с `Testcontainers.PostgreSql`, `WireMock.Net` и `Microsoft.AspNetCore.Mvc.Testing` (OAuth-обмен, ротация refresh, revoke, 401, шифрование в БД, endpoint callback, отсутствие секретов в логах).

**Target Platform**: Кроссплатформенный серверный процесс .NET 10; Docker-образ; Long Polling Telegram + HTTP endpoint для OAuth callback.

**Project Type**: Long-running web-service (Minimal API) с фоновым потребителем Telegram и публичным OAuth callback.

**Performance Goals**: полный цикл привязки у 90% пользователей — менее 2 минут (SC-001); `/status` — 95% ответов менее 3 секунд (SC-005); обработка callback — менее 5 секунд при доступном Todoist; `/link` — ответ менее 2 секунд.

**Constraints**: Callback требует публичного HTTPS-адреса (localhost допускается для разработки); корректность ротации refresh token требует единственного активного экземпляра бота (Long Polling уже предполагает одного потребителя); токен-эндпоинты нельзя автоматически ретраить из-за одноразовости кода и риска replay-отзыва refresh token; все I/O асинхронны и принимают `CancellationToken`; секреты только через User Secrets/переменные окружения.

**Scale/Scope**: Многопользовательский бот; 4 новые команды (`/link`, `/status`, `/unlink`, `/cancel`), 2 новые сущности, 1 публичный endpoint, 2 типизированных HTTP-клиента. Задачи Todoist в инкремент не входят.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Принцип | Требование | Соответствие в плане | Статус |
|---------|-----------|----------------------|--------|
| I. Clean Architecture + Vertical Slices | Слои Domain/Application/Infrastructure/Bot, зависимости внутрь, сценарии как срезы | `TodoistBinding`/`TodoistAuthorizationRequest` и абстракции — в Domain без внешних зависимостей; срезы `Todoist/Link`, `Status`, `Unlink`, `Authorization` — в Application; EF Core, Data Protection и HTTP-клиенты — в Infrastructure; endpoint, Telegram-транспорт, Program — в Bot | PASS |
| II. Мультитенантность и изоляция | Каждый запрос несёт `TelegramUserId`; выборки фильтруются по владельцу; только данные авторизации конкретного пользователя | Все репозитории фильтруют через `User.TelegramUserId`; callback находит пользователя по хэшу state; токены расшифровываются только для владельца; отдельного глобального клиента Todoist нет | PASS |
| III. Асинхронность и защита от гонок | async/await, `CancellationToken`, сериализация по `TelegramUserId` | Callback и команды берут `ITelegramUserLock`; state потребляется атомарно одним `DELETE`; binding имеет optimistic concurrency token; refresh выполняется только под блокировкой; токен-эндпоинты без ретраев | PASS |
| IV. Персистентный FSM | Состояние диалога в БД, явные переходы, Result для неожиданных шагов | `User.State` расширяется значениями `AwaitingTodoistAuthorization` и `AwaitingUnlinkConfirmation`; переходы описаны в data-model; `DialogStateGuard` обрабатывает неожиданные состояния через Result | PASS |
| V. Безопасность и жизненный цикл авторизации | OAuth2, одноразовый state, шифрование access/refresh, ротация, продление, отзыв, запрет секретов в логах | Одноразовый CSPRNG-state (в БД только SHA-256), Data Protection с раздельными purpose, автоматический refresh с учётом ротации, revoke при `/unlink`, маскировка Serilog, страницы callback без секретов | PASS |
| VI. Result вместо исключений | Ожидаемые ошибки через `Result<T>` | HTTP-клиенты возвращают `Result` для 400/401/403/429/5xx/таймаутов; OAuth-ошибки и отказы маппятся в `TodoistErrors` с русскими сообщениями; исключения — только инфраструктурные сбои | PASS |
| VII. Качество и тесты | Nullable, WarningsAsErrors, юнит- и интеграционные тесты (Testcontainers + WireMock) | `Directory.Build.props` действует для новых файлов; новый integration-проект покрывает шифрование, OAuth-обмен, ротацию, revoke, 401 и callback; юнит-тесты покрывают срезы, FSM, guard и token manager | PASS |

**Вывод (до Phase 0)**: нарушений конституции нет. Complexity Tracking не заполняется.

**Ре-проверка после Phase 1 (design)**: PASS. Артефакты [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/) и [quickstart.md](./quickstart.md) подтверждают: слои и зависимости — принцип I; фильтрация по `TelegramUserId` и изоляция токенов — принцип II; блокировки, атомарное потребление state и запрет ретраев токен-эндпоинтов — принцип III; расширенный FSM и guard — принцип IV; OAuth2, шифрование, ротация и revoke — принцип V; Result-контракты — принцип VI; план тестов — принцип VII. Новых нарушений нет.

## Project Structure

### Documentation (this feature)

```text
specs/002-todoist-account-link/
├── plan.md              # Этот файл
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   ├── bot-commands.md
│   ├── oauth-callback.md
│   └── todoist-integration.md
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 output (/speckit.tasks — НЕ создаётся здесь)
```

### Source Code (repository root)

```text
src/
├── TodoistBot.Domain/
│   ├── Entities/
│   │   ├── User.cs                          # без изменений полей, расширяется семантика State
│   │   ├── TodoistBinding.cs                # НОВЫЙ: 1:1 привязка, шифрованные токены, статус
│   │   └── TodoistAuthorizationRequest.cs   # НОВЫЙ: одноразовый pending-запрос (хэш state)
│   ├── Enums/
│   │   ├── DialogState.cs                   # + AwaitingTodoistAuthorization, + AwaitingUnlinkConfirmation
│   │   └── TodoistBindingStatus.cs          # НОВЫЙ: Active / Invalid
│   ├── Abstractions/
│   │   ├── ITodoistBindingRepository.cs     # НОВЫЙ: доступ с фильтром по TelegramUserId
│   │   └── ITodoistAuthorizationRequestRepository.cs # НОВЫЙ
│   └── Results/                             # без изменений
├── TodoistBot.Application/
│   ├── Abstractions/
│   │   ├── ITelegramMessageSender.cs        # + URL-кнопка, callback-кнопки, ответ на callback
│   │   ├── TelegramCallback.cs              # НОВЫЙ: callback id + data + message id
│   │   ├── ITodoistOAuthClient.cs           # НОВЫЙ: exchange / refresh / revoke
│   │   ├── ITodoistApiClient.cs             # НОВЫЙ: GET current user
│   │   └── ITodoistTokenProtector.cs        # НОВЫЙ: Protect / Unprotect
│   ├── Configuration/
│   │   └── TodoistOptions.cs                # НОВЫЙ: client id/secret, redirect, scopes, TTL, URL
│   ├── Todoist/
│   │   ├── Link/                            # /link: LinkCommandHandler, LinkMessages, StartTodoistAuthorizationService
│   │   ├── Authorization/                   # CompleteAuthorizationService, TodoistTokenManager, TodoistErrors
│   │   ├── Status/                          # /status: StatusCommandHandler, StatusMessages
│   │   └── Unlink/                          # /unlink: UnlinkCommandHandler, UnlinkCallbackHandler, UnlinkMessages
│   ├── Routing/
│   │   ├── DialogStateGuard.cs              # НОВЫЙ: перехват ожидающих состояний
│   │   ├── CallbackDispatcher.cs            # + маршрутизация td:unlink:*
│   │   └── UpdateRouter.cs                  # + guard, передача TelegramCallback
│   ├── Commands/Start|Help/                 # обновление текстов и состояния привязки
│   └── DependencyInjection.cs               # регистрация новых срезов
├── TodoistBot.Infrastructure/
│   ├── Configuration/
│   │   └── DataProtectionOptions.cs         # НОВЫЙ: путь к ключам
│   ├── Security/
│   │   └── DataProtectionTodoistTokenProtector.cs # НОВЫЙ
│   ├── Todoist/
│   │   ├── TodoistOAuthClient.cs            # НОВЫЙ: form-urlencoded, без ретраев
│   │   ├── TodoistApiClient.cs              # НОВЫЙ: GET user, resilience retry
│   │   └── TodoistHttpClientNames.cs        # НОВЫЙ (имена клиентов)
│   ├── Persistence/
│   │   ├── Configurations/TodoistBindingConfiguration.cs
│   │   ├── Configurations/TodoistAuthorizationRequestConfiguration.cs
│   │   ├── Repositories/TodoistBindingRepository.cs
│   │   ├── Repositories/TodoistAuthorizationRequestRepository.cs
│   │   └── Migrations/*_AddTodoistOAuth.cs  # НОВАЯ миграция
│   └── DependencyInjection.cs               # HttpClient, репозитории, token protector
└── TodoistBot.Bot/
    ├── Endpoints/
    │   └── TodoistOAuthEndpoints.cs         # GET /todoist/oauth/callback, русские HTML-страницы
    ├── Messaging/TelegramMessageSender.cs   # + inline URL/callback кнопки, AnswerCallback
    ├── Program.cs                           # endpoint, options validation, Data Protection
    └── appsettings.json                     # пустые секции Todoist/DataProtection
tests/
├── TodoistBot.UnitTests/
│   ├── Todoist/LinkCommandHandlerTests.cs
│   ├── Todoist/StatusCommandHandlerTests.cs
│   ├── Todoist/UnlinkCommandHandlerTests.cs
│   ├── Todoist/CompleteAuthorizationServiceTests.cs
│   ├── Todoist/TodoistTokenManagerTests.cs
│   ├── Routing/DialogStateGuardTests.cs
│   └── Tenancy/TodoistIsolationTests.cs
└── TodoistBot.IntegrationTests/             # НОВЫЙ проект
    ├── OAuthCallbackTests.cs
    ├── TokenLifecycleTests.cs
    ├── EncryptionAtRestTests.cs
    ├── RevokeTests.cs
    └── LogsContainNoSecretsTests.cs
```

**Structure Decision**: Сохраняется Clean Architecture и вертикальные срезы MVP 1. Новая функциональность группируется в `Application/Todoist/<сценарий>/`; Domain получает только сущности, enum и абстракции; Infrastructure — EF Core, Data Protection и HTTP-адаптеры; Bot — HTTP endpoint, Telegram-транспорт и конфигурацию. Публичный callback-эндпоинт — единственная новая точка входа, кроме Long Polling.

## Complexity Tracking

> Нарушений конституции нет — таблица не заполняется.