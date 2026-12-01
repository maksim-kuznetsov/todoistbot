namespace TodoistBot.Application.Todoist.Authorization;

using System.Security.Cryptography;
using System.Text;

/// <summary>Криптографические помощники для одноразовых токенов и их хэшей.</summary>
public static class SecureToken
{
    private const int StateBytes = 32;
    private const int ConfirmationBytes = 16;

    /// <summary>Создать одноразовый state для привязки (32 байта, base64url).</summary>
    public static string CreateState() => CreateBase64Url(StateBytes);

    /// <summary>Создать токен подтверждения отвязки (16 байт, base64url).</summary>
    public static string CreateConfirmationToken() => CreateBase64Url(ConfirmationBytes);

    /// <summary>SHA-256 в hex (верхний регистр).</summary>
    public static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string CreateBase64Url(int byteCount)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteCount);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}