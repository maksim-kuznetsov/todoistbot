namespace TodoistBot.Application.Users;

using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;

/// <summary>
/// Автоматическая регистрация и обновление профиля пользователя при обращении.
/// Гарантирует отсутствие дубликатов по <see cref="User.TelegramUserId"/> и однократную
/// установку <see cref="User.CreatedAtUtc"/> (FR-003, FR-004).
/// </summary>
public sealed class UserRegistrationService
{
    private readonly IUserRepository _repository;
    private readonly TimeProvider _timeProvider;

    public UserRegistrationService(IUserRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<User> GetOrCreateOrUpdateAsync(TelegramUserProfile profile, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .GetByTelegramUserIdAsync(profile.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            var created = new User
            {
                TelegramUserId = profile.TelegramUserId.Value,
                Username = profile.Username,
                FirstName = profile.FirstName,
                CreatedAtUtc = _timeProvider.GetUtcNow(),
                State = DialogState.None,
            };

            _repository.Add(created);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return created;
        }

        var changed = false;

        if (!string.Equals(existing.Username, profile.Username, StringComparison.Ordinal))
        {
            existing.Username = profile.Username;
            changed = true;
        }

        if (!string.Equals(existing.FirstName, profile.FirstName, StringComparison.Ordinal))
        {
            existing.FirstName = profile.FirstName;
            changed = true;
        }

        if (changed)
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return existing;
    }
}
