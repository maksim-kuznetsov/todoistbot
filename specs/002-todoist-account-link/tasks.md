# Tasks: Привязка аккаунта Todoist через OAuth2 (MVP 2)

**Input**: Design documents from `/specs/002-todoist-account-link/`

**Prerequisites**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/](./contracts/), [quickstart.md](./quickstart.md)

**Tests**: Включены, потому что конституция проекта (принцип VII) требует юнит- и интеграционные тесты для сценариев привязки, FSM, изоляции данных и шифрования.

**Organization**: Задачи сгруппированы по пользовательским историям, чтобы каждую можно было реализовать и проверить независимо.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Можно выполнять параллельно (разные файлы, нет зависимости от незавершённых задач).
- **[Story]**: К какой истории относится задача (`US1`–`US4`).
- В описании указан точный путь к файлу.

## Path Conventions

- Решение: `src/`, `tests/` в корне репозитория.
- Все пути — относительно `C:\Projects\todobot`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Подготовить зависимости, тестовый проект и конфигурационные файлы.

- [X] T001 Добавить пакеты: `Microsoft.Extensions.Options` в `src/TodoistBot.Application/TodoistBot.Application.csproj`; `Microsoft.Extensions.Http.Resilience` и `Microsoft.AspNetCore.DataProtection.Abstractions` в `src/TodoistBot.Infrastructure/TodoistBot.Infrastructure.csproj`; выполнить `dotnet restore`.
- [X] T002 [P] Создать проект `tests/TodoistBot.IntegrationTests/TodoistBot.IntegrationTests.csproj` (xUnit, `Testcontainers.PostgreSql`, `WireMock.Net`, `Microsoft.AspNetCore.Mvc.Testing`, `NSubstitute`, `FluentAssertions`), добавить ссылки на Domain/Application/Infrastructure/Bot и зарегистрировать в `TodoistBot.slnx`.
- [X] T003 [P] Добавить в `.gitignore` каталог `data-protection-keys/` и локальные файлы ключей.
- [X] T004 [P] Добавить в `src/TodoistBot.Bot/appsettings.json` секции `Todoist` (пустые `ClientId`/`ClientSecret`, `RedirectUri=http://localhost:5264/todoist/oauth/callback`, `Scopes=data:read_write`, TTL 10/10/300) и `DataProtection` (`KeysPath=data-protection-keys`); секретов в файле быть не должно.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Общая инфраструктура, без которой не работает ни одна история.

**⚠️ CRITICAL**: Пользовательские истории начинаются только после завершения этой фазы.

- [X] T005 [P] Расширить `src/TodoistBot.Domain/Enums/DialogState.cs`: `None=0`, `AwaitingTodoistAuthorization=1` (заменить `AwaitingTodoistToken`), `AwaitingTaskText=2`, `AwaitingUnlinkConfirmation=3`; создать `src/TodoistBot.Domain/Enums/TodoistBindingStatus.cs` со значениями `Active`, `Invalid` (data-model.md: `DialogState.None`, `DialogState.AwaitingTodoistAuthorization`, `DialogState.AwaitingTaskText`, `DialogState.AwaitingUnlinkConfirmation`, `TodoistBindingStatus.Active`, `TodoistBindingStatus.Invalid`).
- [X] T006 Создать `src/TodoistBot.Domain/Entities/TodoistBinding.cs` с полями `Id`, `UserId`, `TodoistUserId`, `DisplayName`, `AccessTokenProtected`, `RefreshTokenProtected`, `AccessTokenExpiresAtUtc`, `GrantedScopes`, `LinkedAtUtc`, `LastValidatedAtUtc`, `Status`, `UnlinkRequestTokenHash`, `UnlinkRequestExpiresAtUtc`, `Version` и навигацией `User` (data-model.md: `TodoistBinding.Id`, `TodoistBinding.UserId`, `TodoistBinding.TodoistUserId`, `TodoistBinding.DisplayName`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `TodoistBinding.AccessTokenExpiresAtUtc`, `TodoistBinding.GrantedScopes`, `TodoistBinding.LinkedAtUtc`, `TodoistBinding.LastValidatedAtUtc`, `TodoistBinding.Status`, `TodoistBinding.UnlinkRequestTokenHash`, `TodoistBinding.UnlinkRequestExpiresAtUtc`, `TodoistBinding.Version`).
- [X] T007 Создать `src/TodoistBot.Domain/Entities/TodoistAuthorizationRequest.cs` с полями `Id`, `UserId`, `StateHash`, `CreatedAtUtc`, `ExpiresAtUtc` и навигацией `User` (data-model.md: `TodoistAuthorizationRequest.Id`, `TodoistAuthorizationRequest.UserId`, `TodoistAuthorizationRequest.StateHash`, `TodoistAuthorizationRequest.CreatedAtUtc`, `TodoistAuthorizationRequest.ExpiresAtUtc`).
- [X] T008 [P] Создать интерфейсы `src/TodoistBot.Domain/Abstractions/ITodoistBindingRepository.cs` (получение по `TelegramUserId` и по внутреннему `UserId` для callback, добавление, удаление, сохранение) и `src/TodoistBot.Domain/Abstractions/ITodoistAuthorizationRequestRepository.cs` (получение по `StateHash`, замена pending для пользователя, атомарное потребление, удаление по пользователю, очистка просроченных).
- [X] T009 [P] Создать `src/TodoistBot.Application/Configuration/TodoistOptions.cs` (ClientId, ClientSecret, RedirectUri, Scopes, URL-адреса, TTL, RefreshSkewSeconds с валидацией) и `src/TodoistBot.Application/Todoist/Authorization/TodoistErrors.cs` с кодами и русскими сообщениями из [contracts/todoist-integration.md](./contracts/todoist-integration.md#8-маппинг-ошибок).
- [X] T010 [P] Создать абстракции и DTO в `src/TodoistBot.Application/Abstractions/`: `ITodoistOAuthClient.cs` (exchange/refresh/revoke), `ITodoistApiClient.cs` (`GetCurrentUserAsync`), `TodoistTokenSet.cs`, `TodoistAccount.cs`.
- [X] T011 Создать `src/TodoistBot.Application/Abstractions/ITodoistTokenProtector.cs` (раздельные методы для access/refresh), `TelegramCallback.cs` (id, data, messageId); расширить `src/TodoistBot.Application/Abstractions/ITelegramMessageSender.cs` методами URL-кнопки, callback-кнопок и `AnswerCallbackAsync`.
- [X] T012 Создать `src/TodoistBot.Infrastructure/Configuration/DataProtectionOptions.cs` и `src/TodoistBot.Infrastructure/Security/DataProtectionTodoistTokenProtector.cs` с purpose `TodoistBot.TodoistTokens.v1.access` и `TodoistBot.TodoistTokens.v1.refresh`.
- [X] T013 Создать `src/TodoistBot.Infrastructure/Persistence/Configurations/TodoistBindingConfiguration.cs` и `src/TodoistBot.Infrastructure/Persistence/Configurations/TodoistAuthorizationRequestConfiguration.cs`, добавить `DbSet` в `src/TodoistBot.Infrastructure/Persistence/AppDbContext.cs`; настроить длины, nullable, enum-to-string, уникальные индексы, каскадное удаление и concurrency token (data-model.md: `TodoistBinding.TodoistUserId`, `TodoistBinding.DisplayName`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `TodoistBinding.AccessTokenExpiresAtUtc`, `TodoistBinding.GrantedScopes`, `TodoistBinding.LinkedAtUtc`, `TodoistBinding.LastValidatedAtUtc`, `TodoistBinding.Status`, `TodoistBinding.UnlinkRequestTokenHash`, `TodoistBinding.UnlinkRequestExpiresAtUtc`, `TodoistBinding.Version`, `TodoistAuthorizationRequest.UserId`, `TodoistAuthorizationRequest.StateHash`, `TodoistAuthorizationRequest.CreatedAtUtc`, `TodoistAuthorizationRequest.ExpiresAtUtc`, `User.Id`, `User.TelegramUserId`, `User.Username`, `User.FirstName`, `User.CreatedAtUtc`, `User.State`).
- [X] T014 Создать `src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistBindingRepository.cs` и `src/TodoistBot.Infrastructure/Persistence/Repositories/TodoistAuthorizationRequestRepository.cs`; все пользовательские выборки фильтровать через `User.TelegramUserId` (data-model.md: `User.TelegramUserId`), потребление pending — атомарным `ExecuteDeleteAsync` с условием по `StateHash` и `ExpiresAtUtc`.
- [X] T015 Создать `src/TodoistBot.Infrastructure/Todoist/TodoistOAuthClient.cs`: form-urlencoded exchange/refresh/revoke, Basic-auth для revoke, таймаут 10 с, **без ретраев**, маппинг статусов в `Result`/`TodoistErrors`; не логировать code/token/secret.
- [X] T016 Создать `src/TodoistBot.Infrastructure/Todoist/TodoistApiClient.cs`: `GET /api/v1/user` с Bearer, retry-политика через `Microsoft.Extensions.Http.Resilience`, таймауты 5/10 с, маппинг `401/429/5xx/таймаут`.
- [X] T017 Обновить `src/TodoistBot.Infrastructure/DependencyInjection.cs`: зарегистрировать `TodoistOptions`, именованные/типизированные HTTP-клиенты, `ITodoistTokenProtector`, репозитории.
- [X] T018 Обновить `src/TodoistBot.Bot/Messaging/TelegramMessageSender.cs`: inline URL-кнопка, inline callback-кнопки, `AnswerCallbackAsync`; соблюдать лимит `callback_data` 64 байта.
- [X] T019 Обновить `src/TodoistBot.Bot/Program.cs`: `Configure<TodoistOptions>` с валидацией и `ValidateOnStart`, `AddDataProtection().SetApplicationName("TodoistBot").PersistKeysToFileSystem(...)`, регистрация `TodoistOptions`/`DataProtectionOptions`.
- [X] T020 Создать миграцию `src/TodoistBot.Infrastructure/Persistence/Migrations/*_AddTodoistOAuth.cs`: таблицы, индексы, FK и `UPDATE Users SET State='AwaitingTodoistAuthorization' WHERE State='AwaitingTodoistToken'` (data-model.md: `TodoistAuthorizationRequest.StateHash`, `TodoistBinding.UserId`, `TodoistBinding.Version`).
- [X] T021 Реализовать `src/TodoistBot.Application/Routing/DialogStateGuard.cs` и подключить его в `src/TodoistBot.Application/Routing/UpdateRouter.cs`; обновить `src/TodoistBot.Application/Abstractions/IBotUpdateRouter.cs`, `src/TodoistBot.Bot/Polling/LongPollingService.cs` и `src/TodoistBot.Application/Routing/CallbackDispatcher.cs` на `TelegramCallback`. Guard реализует переходы `AwaitingTodoistAuthorization`/`AwaitingUnlinkConfirmation` и сброс неожиданных состояний (data-model.md: `DialogState.AwaitingTodoistAuthorization`, `DialogState.AwaitingUnlinkConfirmation`, `DialogState.None`).
- [X] T022 [P] Дополнить `src/TodoistBot.Bot/Logging/SensitiveDataDestructuringPolicy.cs` маскировкой `RefreshToken`, `ClientSecret`, `OAuthState`, `AuthorizationCode`; добавить тест `tests/TodoistBot.UnitTests/Logging/SensitiveDataDestructuringPolicyTests.cs`.
- [X] T023 Создать интеграционный фундамент `tests/TodoistBot.IntegrationTests/Infrastructure/IntegrationTestFixture.cs`: Testcontainers PostgreSQL, WireMock-сервер, `WebApplicationFactory<Program>`, временный `DataProtection:KeysPath`, очистка БД между тестами.

**Checkpoint**: Фундамент готов — истории можно реализовывать параллельно или по приоритету.

---

## Phase 3: User Story 1 - Привязка через страницу авторизации (Priority: P1) 🎯 MVP

**Goal**: `/link` выдаёт одноразовую ссылку, callback принимает результат, бот сохраняет зашифрованную привязку и подтверждает её.

**Independent Test**: `/link` → согласие в Todoist → callback → сообщение об успехе; `/status` показывает активную привязку; в БД нет открытых токенов; повторная/просроченная ссылка отклоняется.

### Tests for User Story 1

- [X] T024 [P] [US1] Юнит-тесты `LinkCommandHandler`/`StartTodoistAuthorizationService` в `tests/TodoistBot.UnitTests/Todoist/LinkCommandHandlerTests.cs`: отказ при `Active`, замена pending, переход FSM, отправка URL-кнопки.
- [X] T025 [P] [US1] Юнит-тесты `CompleteAuthorizationService` в `tests/TodoistBot.UnitTests/Todoist/CompleteAuthorizationServiceTests.cs`: успех, `access_denied`, неизвестный state, ошибка обмена, ошибка сохранения.
- [X] T026 [US1] Интеграционный тест callback-успеха в `tests/TodoistBot.IntegrationTests/OAuthCallbackTests.cs`: WireMock отдаёт токены и профиль, endpoint возвращает HTML, привязка `Active`, state потреблён, повторный callback отклонён.

### Implementation for User Story 1

- [X] T027 [P] [US1] Создать `src/TodoistBot.Application/Todoist/Link/LinkMessages.cs`, `StartTodoistAuthorizationService.cs`, `LinkCommandHandler.cs`: CSPRNG-state, SHA-256, замена pending, `State=AwaitingTodoistAuthorization`, URL из `TodoistOptions`, отправка кнопки (data-model.md: `TodoistAuthorizationRequest.StateHash`, `TodoistAuthorizationRequest.ExpiresAtUtc`, `DialogState.AwaitingTodoistAuthorization`).
- [X] T028 [P] [US1] Создать `src/TodoistBot.Application/Todoist/Authorization/CompleteAuthorizationService.cs` и `AuthorizationMessages.cs`: атомарное потребление state, lock, обмен кода, `GET user`, шифрование и upsert `TodoistBinding`, `State=None`, уведомление (data-model.md: `TodoistBinding.TodoistUserId`, `TodoistBinding.DisplayName`, `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `TodoistBinding.AccessTokenExpiresAtUtc`, `TodoistBinding.GrantedScopes`, `TodoistBinding.LinkedAtUtc`, `TodoistBinding.LastValidatedAtUtc`, `TodoistBinding.Status`, `TodoistBindingStatus.Active`, `User.State`).
- [X] T029 [US1] Создать `src/TodoistBot.Bot/Endpoints/TodoistOAuthEndpoints.cs`: `GET /todoist/oauth/callback`, обработка `code`/`error`/`state`, HTML-страницы из [contracts/oauth-callback.md](./contracts/oauth-callback.md), заголовки `Cache-Control: no-store` и `X-Content-Type-Options: nosniff`.
- [X] T030 [P] [US1] Обновить `src/TodoistBot.Application/Commands/Help/HelpMessages.cs`, `Commands/Start/StartMessages.cs`, `Commands/Start/StartCommandHandler.cs` и `Routing/BotCommands.cs`: новые команды, состояние привязки в `/start` без обращения к Todoist.
- [X] T031 [US1] Обновить `src/TodoistBot.Application/DependencyInjection.cs` (регистрация Link-среза и guard) и `src/TodoistBot.Bot/Program.cs` (`app.MapGet("/todoist/oauth/callback", ...)` через endpoint-класс).
- [X] T032 [P] [US1] Юнит-тесты `/start` и `/help` в `tests/TodoistBot.UnitTests/Commands/StartCommandHandlerTests.cs` и `HelpCommandHandlerTests.cs`: тексты для `Active`/`Invalid`/нет привязки.

**Checkpoint**: US1 полностью функциональна и проверяема отдельно — это MVP.

---

## Phase 4: User Story 2 - Просмотр состояния и продление доступа (Priority: P2)

**Goal**: `/status` показывает привязку и проверяет актуальность доступа, автоматически продлевая токен.

**Independent Test**: Засеять привязку в БД, выполнить `/status` при доступном Todoist (успех), при `401` (refresh + повтор), при недоступном Todoist (последнее известное состояние); в `Invalid` — предложение `/link`.

### Tests for User Story 2

- [X] T033 [P] [US2] Юнит-тесты `StatusCommandHandler` в `tests/TodoistBot.UnitTests/Todoist/StatusCommandHandlerTests.cs`: нет привязки, `Active`, `Invalid`, недоступность Todoist.
- [X] T034 [P] [US2] Юнит-тесты `TodoistTokenManager` в `tests/TodoistBot.UnitTests/Todoist/TodoistTokenManagerTests.cs`: валидный токен, refresh с ротацией, `invalid_grant`, таймаут без ретрая, `401` → refresh → retry.

### Implementation for User Story 2

- [X] T035 [US2] Создать `src/TodoistBot.Application/Todoist/Authorization/TodoistTokenManager.cs`: проверка `AccessTokenExpiresAtUtc`, refresh за 5 минут, сохранение ротированного refresh и access одной операцией, `Invalid` при `invalid_grant`/таймауте/5xx, инкремент `Version` (data-model.md: `TodoistBinding.AccessTokenProtected`, `TodoistBinding.RefreshTokenProtected`, `TodoistBinding.AccessTokenExpiresAtUtc`, `TodoistBinding.Version`, `TodoistBindingStatus.Invalid`).
- [X] T036 [US2] Создать `src/TodoistBot.Application/Todoist/Status/StatusMessages.cs` и `src/TodoistBot.Application/Todoist/Status/StatusCommandHandler.cs`: три состояния, проверка через `ITodoistApiClient`, обновление `DisplayName`/`LastValidatedAtUtc`, обработка недоступности (data-model.md: `TodoistBinding.DisplayName`, `TodoistBinding.LastValidatedAtUtc`, `TodoistBinding.GrantedScopes`, `TodoistBinding.LinkedAtUtc`, `TodoistBinding.Status`).
- [X] T037 [US2] Зарегистрировать Status-срез и `TodoistTokenManager` в `src/TodoistBot.Application/DependencyInjection.cs`.
- [X] T038 [US2] Интеграционный тест `tests/TodoistBot.IntegrationTests/TokenLifecycleTests.cs`: `/status` через сервис при активной привязке, `401` → refresh → повтор, проверка сохранения ротированного refresh в PostgreSQL.

**Checkpoint**: US1 и US2 работают независимо; US2 можно проверять на засеянной привязке.

---

## Phase 5: User Story 3 - Отвязка аккаунта (Priority: P2)

**Goal**: `/unlink` с подтверждением отзывает доступ в Todoist, удаляет локальные данные и корректно обрабатывает отмену/устаревшие кнопки.

**Independent Test**: Привязка → `/unlink` → «Отмена» (привязка цела) → `/unlink` → «Да» (привязка удалена, revoke вызван); повторное нажатие старой кнопки не меняет данные.

### Tests for User Story 3

- [X] T039 [P] [US3] Юнит-тесты `UnlinkCommandHandler` в `tests/TodoistBot.UnitTests/Todoist/UnlinkCommandHandlerTests.cs`: нет привязки, `Active`, `Invalid`, генерация токена, переход FSM, кнопки.
- [X] T040 [P] [US3] Юнит-тесты `UnlinkCallbackHandler` в `tests/TodoistBot.UnitTests/Todoist/UnlinkCallbackHandlerTests.cs`: подтверждение, отмена, неверный/просроченный токен, revoke-ошибка, повторная кнопка.

### Implementation for User Story 3

- [X] T041 [US3] Создать `src/TodoistBot.Application/Todoist/Unlink/UnlinkMessages.cs` и `src/TodoistBot.Application/Todoist/Unlink/UnlinkCommandHandler.cs`: токен подтверждения 16 байт, SHA-256, TTL 10 минут, `State=AwaitingUnlinkConfirmation`, callback-кнопки `td:unlink:ok|no:<token>` (data-model.md: `TodoistBinding.UnlinkRequestTokenHash`, `TodoistBinding.UnlinkRequestExpiresAtUtc`, `TodoistBinding.Status`, `DialogState.AwaitingUnlinkConfirmation`).
- [X] T042 [US3] Создать `src/TodoistBot.Application/Todoist/Unlink/UnlinkCallbackHandler.cs` и маршрутизацию `td:unlink:*` в `src/TodoistBot.Application/Routing/CallbackDispatcher.cs`: проверка пользователя/состояния/хэша/срока, best-effort revoke refresh→access, удаление привязки, `State=None`, ответ на callback, обработка устаревшей кнопки (data-model.md: `TodoistBinding.UnlinkRequestTokenHash`, `TodoistBinding.UnlinkRequestExpiresAtUtc`, `TodoistBindingStatus.Active`, `TodoistBindingStatus.Invalid`).
- [X] T043 [US3] Зарегистрировать Unlink-срез и callback-обработчик в `src/TodoistBot.Application/DependencyInjection.cs`.
- [X] T044 [US3] Интеграционный тест `tests/TodoistBot.IntegrationTests/RevokeTests.cs`: revoke success/ failure через WireMock, удаление привязки, сообщение о ручном отзыве, повторная кнопка идемпотентна.

**Checkpoint**: US1–US3 работают независимо; отвязка не ломает привязку при отмене.

---

## Phase 6: User Story 4 - Устойчивость к сбоям и параллельным действиям (Priority: P3)

**Goal**: Подтвердить и закрыть крайние случаи: истечение/повтор ссылок, гонки, недоступность Todoist, перезапуск, утечки в логи.

**Independent Test**: Прогнать матрицу сбоев и параллельных действий; итоговое состояние всегда согласовано, секретов в логах нет, пользователь всегда получает русское сообщение.

### Tests and hardening for User Story 4

- [X] T045 [P] [US4] Интеграционные тесты `tests/TodoistBot.IntegrationTests/EdgeCasesTests.cs`: просроченный state, повторный state, state другого пользователя, `access_denied`, страницы и отсутствие изменений в БД.
- [X] T046 [P] [US4] Интеграционные тесты `tests/TodoistBot.IntegrationTests/ConcurrencyTests.cs`: два параллельных callback с одним state, повторные нажатия отвязки, 10 одновременных действий пользователя, изоляция двух пользователей.
- [X] T047 [P] [US4] Интеграционные тесты `tests/TodoistBot.IntegrationTests/FailureMatrixTests.cs`: refresh-таймаут/5xx → `Invalid`, `429` → `rate_limited`, restart между `/link` и callback, недоступность Todoist в `/status`.
- [X] T048 [US4] Добавить очистку просроченных pending-запросов при `/link` и callback в `StartTodoistAuthorizationService`/`CompleteAuthorizationService` с использованием `ITodoistAuthorizationRequestRepository`.
- [X] T049 [US4] Обеспечить optimistic concurrency: инкремент `TodoistBinding.Version` при любом обновлении привязки и обработку конфликта в `TodoistTokenManager`/`CompleteAuthorizationService` (data-model.md: `TodoistBinding.Version`).
- [X] T050 [P] [US4] Интеграционный тест `tests/TodoistBot.IntegrationTests/LogsContainNoSecretsTests.cs`: перехват логов при успехе, отказе, ошибке обмена, refresh и revoke; проверка отсутствия access/refresh token, code, state и client secret.
- [X] T051 [US4] Проверить и при необходимости исправить ветки сообщений для `429`, таймаутов, `5xx` и revoke-ошибки в `src/TodoistBot.Application/Todoist/**/*Messages.cs` и `TodoistErrors.cs`; добавить недостающие юнит-тесты.

**Checkpoint**: Все истории функциональны и устойчивы; крайние случаи покрыты.

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Документация, поставка и финальная проверка.

- [X] T052 [P] Обновить `README.md`: MVP 2, OAuth2-привязка, регистрация приложения Todoist, redirect URI, новые команды, Data Protection keys, интеграционные тесты.
- [X] T053 [P] Добавить `Dockerfile` (multi-stage .NET 10) и `.dockerignore`; предусмотреть volume для `DataProtection:KeysPath` и публикацию порта callback.
- [X] T054 Выполнить `dotnet build -warnaserror` и `dotnet test`; пройти [quickstart.md](./quickstart.md) по сценариям 4.1–4.8; исправить найденные дефекты.
- [X] T055 Проверить безопасность: отсутствие секретов в `src/TodoistBot.Bot/appsettings.json`, `.gitignore`, логах и HTML; корректность `Cache-Control`/`nosniff` в `src/TodoistBot.Bot/Endpoints/TodoistOAuthEndpoints.cs`; совпадение redirect URI в `src/TodoistBot.Bot/Program.cs`; миграция в `src/TodoistBot.Infrastructure/Persistence/Migrations/` не оставляет `AwaitingTodoistToken`.
- [X] T056 Финальное ревью соответствия конституции v1.2.0 (принципы I–VII), обновить `specs/002-todoist-account-link/checklists/requirements.md` при необходимости.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: без зависимостей.
- **Foundational (Phase 2)**: зависит от Setup; блокирует все истории.
- **US1 (Phase 3)**: после Foundational; создаёт базовую привязку.
- **US2 (Phase 4)**: после Foundational; для проверки можно засеять привязку в БД, но в продукте опирается на US1.
- **US3 (Phase 5)**: после Foundational; для проверки можно засеять привязку, но в продукте опирается на US1.
- **US4 (Phase 6)**: после US1–US3 (проверяет их крайние случаи).
- **Polish (Phase 7)**: после всех выбранных историй.

### User Story Dependencies

- **US1 (P1)**: независима после Foundational; MVP.
- **US2 (P2)**: может стартовать параллельно с US3 после Foundational при засеянной привязке; логически использует модель US1.
- **US3 (P2)**: может стартовать параллельно с US2; логически использует модель US1.
- **US4 (P3)**: зависит от US1–US3; не блокирует их.

### Within Each User Story

- Тесты пишутся первыми и должны падать до реализации (TDD-режим по конституции VII).
- Модели → сервисы → endpoint/UI → интеграция.
- История завершается до перехода к следующей при последовательной работе.

### Parallel Opportunities

- Setup: T002–T004 параллельно после T001 (или T001 параллельно с T002, если пакеты не конфликтуют).
- Foundational: T005, T008–T011, T022 можно запускать параллельно; T006/T007 — после T005; T013 — после T006/T007; T014 — после T008/T013.
- US1: T024, T025, T032 параллельно; T027, T028, T030 параллельно после Foundational.
- US2: T033/T034 параллельно; T035 → T036 → T037.
- US3: T039/T040 параллельно; T041 → T042 → T043.
- US4: T045–T047, T050 параллельно после US1–US3.
- Polish: T052/T053 параллельно.

---

## Parallel Example: User Story 1

```text
Task: "Юнит-тесты LinkCommandHandler в tests/TodoistBot.UnitTests/Todoist/LinkCommandHandlerTests.cs"
Task: "Юнит-тесты CompleteAuthorizationService в tests/TodoistBot.UnitTests/Todoist/CompleteAuthorizationServiceTests.cs"
Task: "Юнит-тесты /start и /help в tests/TodoistBot.UnitTests/Commands/"
```

```text
Task: "LinkMessages/StartTodoistAuthorizationService/LinkCommandHandler"
Task: "CompleteAuthorizationService/AuthorizationMessages"
Task: "StartCommandHandler и HelpMessages"
```

## Parallel Example: User Story 2

```text
Task: "Юнит-тесты StatusCommandHandler"
Task: "Юнит-тесты TodoistTokenManager"
```

## Parallel Example: User Story 3

```text
Task: "Юнит-тесты UnlinkCommandHandler"
Task: "Юнит-тесты UnlinkCallbackHandler"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1: Setup.
2. Phase 2: Foundational (критично).
3. Phase 3: US1.
4. **STOP and VALIDATE**: пройти сценарии 4.1–4.5 из quickstart.
5. Демонстрация MVP: привязка работает, токены защищены.

### Incremental Delivery

1. Setup + Foundational → фундамент.
2. US1 → привязка (MVP).
3. US2 → статус и продление доступа.
4. US3 → отвязка.
5. US4 → устойчивость и крайние случаи.
6. Polish → документация, Docker, финальная проверка.

### Parallel Team Strategy

1. Команда завершает Setup + Foundational.
2. Далее:
   - Разработчик A: US1.
   - Разработчик B: US2 (на засеянной привязке).
   - Разработчик C: US3 (на засеянной привязке).
3. После US1–US3: US4 и Polish.

---

## Notes

- `[P]` — разные файлы, нет зависимости от незавершённых задач.
- Каждая история завершается независимой проверкой.
- Не коммитить секреты; ключи Data Protection — в `.gitignore`/volume.
- Не логировать `code`, `state`, токены и `client_secret`.
- Один экземпляр бота обязателен для корректной ротации refresh token.
- Останавливаться на checkpoint'ах и проверять историю изолированно.
