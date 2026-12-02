namespace TodoistBot.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;

/// <summary>Реализация доступа к одноразовым запросам авторизации на EF Core.</summary>
public sealed class TodoistAuthorizationRequestRepository : ITodoistAuthorizationRequestRepository
{
    private readonly AppDbContext _dbContext;

    public TodoistAuthorizationRequestRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<TodoistAuthorizationRequest?> GetByStateHashAsync(string stateHash, CancellationToken cancellationToken)
        => _dbContext.TodoistAuthorizationRequests
            .Include(request => request.User)
            .FirstOrDefaultAsync(request => request.StateHash == stateHash, cancellationToken);

    public async Task ReplaceForUserAsync(
        int userId,
        string stateHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc,
        CancellationToken cancellationToken)
    {
        // Удаление выполняем через трекер изменений (а не ExecuteDeleteAsync), чтобы удаление
        // старого и вставка нового запроса попадали в один SaveChanges вызывающего кода — атомарно.
        // ExecuteDeleteAsync срабатывал немедленно, и при сбое сохранения нового запроса у
        // пользователя не оставалось ни старого, ни нового state.
        var existing = await _dbContext.TodoistAuthorizationRequests
            .Where(request => request.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        _dbContext.TodoistAuthorizationRequests.RemoveRange(existing);

        _dbContext.TodoistAuthorizationRequests.Add(new TodoistAuthorizationRequest
        {
            UserId = userId,
            StateHash = stateHash,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = expiresAtUtc,
        });
    }

    public async Task<bool> TryConsumeAsync(
        string stateHash,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        // SQLite не транслирует сравнение DateTimeOffset в WHERE. Срок проверяется
        // вызывающим кодом до вызова; удаление по StateHash остаётся атомарным.
        var deleted = await _dbContext.TodoistAuthorizationRequests
            .Where(request => request.StateHash == stateHash)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return deleted == 1;
    }

    public Task DeleteForUserAsync(int userId, CancellationToken cancellationToken)
        => _dbContext.TodoistAuthorizationRequests
            .Where(request => request.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Сравнение DateTimeOffset выполняется в памяти: SQLite хранит его как TEXT
        // и не умеет транслировать такое условие в SQL.
        var candidates = await _dbContext.TodoistAuthorizationRequests
            .Select(request => new { request.Id, request.ExpiresAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var expiredIds = candidates
            .Where(candidate => candidate.ExpiresAtUtc <= nowUtc)
            .Select(candidate => candidate.Id)
            .ToList();

        if (expiredIds.Count == 0)
        {
            return 0;
        }

        return await _dbContext.TodoistAuthorizationRequests
            .Where(request => expiredIds.Contains(request.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}