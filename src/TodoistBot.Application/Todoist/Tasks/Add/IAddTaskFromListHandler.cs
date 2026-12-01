namespace TodoistBot.Application.Todoist.Tasks.Add;

using TodoistBot.Application.Routing;

/// <summary>
/// Обработка текстового сообщения в режиме добавления задачи из списка
/// (<see cref="Domain.Enums.DialogState.AwaitingTaskText"/>). Фича 011.
/// </summary>
public interface IAddTaskFromListHandler
{
    Task HandleAsync(CommandContext context, CancellationToken cancellationToken);
}
