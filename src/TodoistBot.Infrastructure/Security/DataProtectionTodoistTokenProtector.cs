namespace TodoistBot.Infrastructure.Security;

using Microsoft.AspNetCore.DataProtection;
using TodoistBot.Application.Abstractions;

/// <summary>
/// Шифрование access/refresh токенов Todoist через Data Protection.
/// Разные purpose не позволяют подставить один шифротекст вместо другого.
/// </summary>
public sealed class DataProtectionTodoistTokenProtector : ITodoistTokenProtector
{
    private readonly IDataProtector _accessProtector;
    private readonly IDataProtector _refreshProtector;

    public DataProtectionTodoistTokenProtector(IDataProtectionProvider provider)
    {
        _accessProtector = provider.CreateProtector("TodoistBot.TodoistTokens.v1.access");
        _refreshProtector = provider.CreateProtector("TodoistBot.TodoistTokens.v1.refresh");
    }

    public string ProtectAccess(string accessToken) => _accessProtector.Protect(accessToken);

    public string UnprotectAccess(string protectedToken) => _accessProtector.Unprotect(protectedToken);

    public string ProtectRefresh(string refreshToken) => _refreshProtector.Protect(refreshToken);

    public string UnprotectRefresh(string protectedToken) => _refreshProtector.Unprotect(protectedToken);
}