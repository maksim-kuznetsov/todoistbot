namespace TodoistBot.Bot.Logging;

using System.Collections.Concurrent;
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

    // Сопоставление по подстроке, а не по точному имени: реальные свойства проекта называются
    // AccessTokenProtected / RefreshTokenProtected / UnlinkRequestTokenHash, поэтому точное
    // совпадение не срабатывало и объекты логировались целиком (FR-009).
    private static readonly string[] SensitiveNameFragments =
    [
        "token",
        "connectionstring",
        "password",
        "secret",
        "apikey",
        "oauthstate",
        "authorizationcode",
        "content",
        "tasktitle",
        "projectname",
        "duedate",
    ];

    private static readonly ConcurrentDictionary<Type, (PropertyInfo[] Properties, bool HasSensitive)> TypeCache = new();

    public bool TryDestructure(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory,
        [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        var type = value.GetType();
        var (properties, hasSensitive) = TypeCache.GetOrAdd(type, static t =>
        {
            var props = t.GetProperties(BindingFlags.Public | BindingFlags.Instance);
            return (props, props.Any(IsSensitive));
        });

        if (properties.Length == 0 || !hasSensitive)
        {
            result = null;
            return false;
        }

        var eventProperties = new List<LogEventProperty>(properties.Length);
        foreach (var property in properties)
        {
            var propertyValue = IsSensitive(property) ? Mask : SafeGetValue(value, property);
            eventProperties.Add(new LogEventProperty(
                property.Name,
                propertyValueFactory.CreatePropertyValue(propertyValue, destructureObjects: true)));
        }

        result = new StructureValue(eventProperties, type.Name);
        return true;
    }

    private static bool IsSensitive(PropertyInfo property)
        => SensitiveNameFragments.Any(
            fragment => property.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Безопасное чтение свойства: геттер может бросить (индексатор, ленивая навигация EF Core
    /// на освобождённом <c>DbContext</c>), а политика логирования не должна ломать запись лога.
    /// </summary>
    private static object? SafeGetValue(object instance, PropertyInfo property)
    {
        try
        {
            return property.GetValue(instance);
        }
        catch (Exception)
        {
            return Mask;
        }
    }
}
