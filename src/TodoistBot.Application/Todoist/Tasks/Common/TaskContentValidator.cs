namespace TodoistBot.Application.Todoist.Tasks.Common;

using System.Globalization;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Domain.Results;

/// <summary>Проверка текста задачи перед созданием.</summary>
public sealed class TaskContentValidator
{
    private readonly TaskManagementOptions _options;

    public TaskContentValidator(IOptions<TaskManagementOptions> options)
    {
        _options = options.Value;
    }

    public Result<string> Validate(string? rawText)
    {
        var text = rawText?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return Result.Failure<string>(TaskErrors.EmptyContent);
        }

        var length = new StringInfo(text).LengthInTextElements;
        if (length > _options.MaxContentLength)
        {
            return Result.Failure<string>(TaskErrors.ContentTooLong(length, _options.MaxContentLength));
        }

        return Result.Success(text);
    }
}
