namespace TodoistBot.Application;

using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Link;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Status;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Application.Users;

/// <summary>Регистрация сервисов прикладного слоя.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddTimeProvider();

        services.AddScoped<UserRegistrationService>();
        services.AddScoped<CommandDispatcher>();
        services.AddScoped<CallbackDispatcher>();
        services.AddScoped<DialogStateGuard>();
        services.AddScoped<IBotUpdateRouter, UpdateRouter>();

        services.AddScoped<StartTodoistAuthorizationService>();
        services.AddScoped<CompleteAuthorizationService>();
        services.AddScoped<TodoistTokenManager>();
        services.AddScoped<UnlinkCallbackHandler>();
        services.AddScoped<TaskContentValidator>();
        services.AddScoped<TaskListRenderer>();
        services.AddScoped<TaskListLoader>();
        services.AddScoped<TaskListRefresher>();
        services.AddScoped<TodoistTaskAccess>();
        services.AddScoped<TasksPageCallbackHandler>();
        services.AddScoped<TasksRefreshCallbackHandler>();
        services.AddScoped<TasksAddCallbackHandler>();
        services.AddScoped<IAddTaskFromListHandler, AddTaskFromListService>();
        services.AddScoped<CompleteTaskCallbackHandler>();
        services.AddScoped<ProjectSelectionService>();
        services.AddScoped<ProjectSelectionCallbackHandler>();

        // Порядок важен: специфичные обработчики до ловушки UnknownMessageHandler.
        services.AddScoped<ICommandHandler, StartCommandHandler>();
        services.AddScoped<ICommandHandler, HelpCommandHandler>();
        services.AddScoped<ICommandHandler, LinkCommandHandler>();
        services.AddScoped<ICommandHandler, StatusCommandHandler>();
        services.AddScoped<ICommandHandler, UnlinkCommandHandler>();
        services.AddScoped<ICommandHandler, AddCommandHandler>();
        services.AddScoped<ICommandHandler, ProjectCommandHandler>();
        services.AddScoped<ICommandHandler, TasksCommandHandler>();
        services.AddScoped<ICommandHandler, UnknownMessageHandler>();

        return services;
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(descriptor => descriptor.ServiceType != typeof(TimeProvider)))
        {
            services.AddSingleton(TimeProvider.System);
        }
    }
}