namespace TodoistBot.Bot.Logging;

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Serilog.Core;
using Serilog.Events;

/// <summary>
/// Политика деструктуризации Serilog: маскирует свойства с потенциально чувствительными именами
/// (токены, строки подключения, пароли), чтобы они не попадали в логи (FR-009, принцип V).
/// </summary>
public sealed class SensitiveDataDestructuringPolicy : IDestructuringPolicy
{
    private const string Mask = "***";

    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "token",
        "connectionstring",
        "password",
        "secret",
        "apikey",
        "accesstoken",
        "refreshtoken",
        "clientsecret",
        "oauthstate",
        "authorizationcode",
        "content",
        "taskcontent",
        "tasktitle",
        "projectname",
        "duedate",
    };

    public bool TryDestructure(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory,
        [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        var type = value.GetType();
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        if (properties.Length == 0 || !properties.Any(IsSensitive))
        {
            result = null;
            return false;
        }

        var eventProperties = properties
            .Select(property => new LogEventProperty(
                property.Name,
                propertyValueFactory.CreatePropertyValue(
                    IsSensitive(property) ? Mask : property.GetValue(value),
                    destructureObjects: true)))
            .ToList();

        result = new StructureValue(eventProperties, type.Name);
        return true;
    }

    private static bool IsSensitive(PropertyInfo property) => SensitiveNames.Contains(property.Name);
}
