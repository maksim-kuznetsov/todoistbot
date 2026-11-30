namespace TodoistBot.Application;

using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Routing;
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
        services.AddScoped<IBotUpdateRouter, UpdateRouter>();

        // Порядок важен: специфичные обработчики до ловушки UnknownMessageHandler.
        services.AddScoped<ICommandHandler, StartCommandHandler>();
        services.AddScoped<ICommandHandler, HelpCommandHandler>();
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
