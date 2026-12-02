namespace TodoistBot.Application.Todoist.Tasks.Add;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка кнопки «➕ Добавить» в списке: проверяет привязку, показывает попап-подсказку и
/// переводит пользователя в режим добавления (<see cref="DialogState.AwaitingTaskText"/>),
/// запоминая целевое сообщение списка. Фича 011; spec FR-001…FR-004, FR-014.
/// </summary>
public sealed class TasksAddCallbackHandler
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITaskAddTargetStore _addTargetStore;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<TasksAddCallbackHandler> _logger;

    public TasksAddCallbackHandler(
        ITodoistBindingRepository bindingRepository,
        IUserRepository userRepository,
        ITaskAddTargetStore addTargetStore,
        ITelegramMessageSender messageSender,
        ILogger<TasksAddCallbackHandler> logger)
    {
        _bindingRepository = bindingRepository;
        _userRepository = userRepository;
        _addTargetStore = addTargetStore;
        _messageSender = messageSender;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.IsAdd(callbackData);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        if (callback.MessageId is not { } messageId)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TaskErrors.ViewExpired.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        // Проверка привязки: без активной привязки режим добавления не активируется (spec edge case).
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(profile.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TodoistErrors.NotLinked.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TodoistErrors.RelinkRequired.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var user = await _userRepository
            .GetByTelegramUserIdAsync(profile.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TodoistErrors.NotLinked.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        // Callback не проходит через DialogStateGuard, поэтому не подменяем состояние активного
        // чужого сценария (подтверждение отвязки / ожидание авторизации) — просим завершить его.
        if (user.State is not (DialogState.None or DialogState.AwaitingTaskText))
        {
            await _messageSender
                .AnswerCallbackAsync(
                    callback.Id,
                    "Сначала завершите текущее действие или отправьте /cancel.",
                    cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        user.State = DialogState.AwaitingTaskText;
        await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _addTargetStore
            .SetAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        // Попап-подсказка: попап только для показа, текст задачи собирается следующим сообщением.
        await _messageSender
            .AnswerCallbackAsync(callback.Id, AddMessages.AddPrompt, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Режим добавления задачи активирован TelegramUserId={TelegramUserId}",
            profile.TelegramUserId);
        return Result.Success();
    }
}
