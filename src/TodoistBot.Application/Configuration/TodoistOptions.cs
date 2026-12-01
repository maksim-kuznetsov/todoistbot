namespace TodoistBot.Application.Configuration;

using System.ComponentModel.DataAnnotations;

/// <summary>Настройки интеграции с Todoist (OAuth2 и API).</summary>
public sealed class TodoistOptions
{
    public const string SectionName = "Todoist";

    [Required(ErrorMessage = "Не задан Todoist:ClientId.")]
    public string ClientId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Не задан Todoist:ClientSecret.")]
    public string ClientSecret { get; set; } = string.Empty;

    [Required(ErrorMessage = "Не задан Todoist:RedirectUri.")]
    [Url(ErrorMessage = "Todoist:RedirectUri должен быть абсолютным URL.")]
    public string RedirectUri { get; set; } = string.Empty;

    [Required(ErrorMessage = "Не задан Todoist:Scopes.")]
    public string Scopes { get; set; } = "data:read_write";

    [Required]
    public string AuthorizationUrl { get; set; } = "https://app.todoist.com/oauth/authorize";

    [Required]
    public string TokenUrl { get; set; } = "https://api.todoist.com/oauth/access_token";

    [Required]
    public string ApiBaseUrl { get; set; } = "https://api.todoist.com";

    [Required]
    public string RevokeUrl { get; set; } = "https://api.todoist.com/api/v1/revoke";

    [Range(1, 1440, ErrorMessage = "Todoist:PendingLinkLifetimeMinutes должен быть от 1 до 1440.")]
    public int PendingLinkLifetimeMinutes { get; set; } = 10;

    [Range(1, 1440, ErrorMessage = "Todoist:UnlinkConfirmationLifetimeMinutes должен быть от 1 до 1440.")]
    public int UnlinkConfirmationLifetimeMinutes { get; set; } = 10;

    [Range(0, 3600, ErrorMessage = "Todoist:RefreshSkewSeconds должен быть от 0 до 3600.")]
    public int RefreshSkewSeconds { get; set; } = 300;
}