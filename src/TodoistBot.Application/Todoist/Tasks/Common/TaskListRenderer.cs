namespace TodoistBot.Application.Todoist.Tasks.Common;

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;

/// <summary>Готовый текст и клавиатура страницы списка.</summary>
public sealed record RenderedTaskList(
    string Text,
    IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows);

/// <summary>Маппинг задач Todoist в элементы списка и рендеринг страницы.</summary>
public sealed class TaskListRenderer
{
    private const int ProjectNameDisplayLimit = 80;
    private readonly TaskManagementOptions _options;

    public TaskListRenderer(IOptions<TaskManagementOptions> options)
    {
        _options = options.Value;
    }

    public IReadOnlyList<TaskListItem> MapAndSort(
        IEnumerable<TodoistTask> tasks,
        IReadOnlyDictionary<string, string> projectNames)
    {
        var items = new List<TaskListItem>();

        foreach (var task in tasks)
        {
            if (task.Checked || task.IsDeleted || string.IsNullOrWhiteSpace(task.Id))
            {
                continue;
            }

            var projectName = ResolveProjectName(task.ProjectId, projectNames);
            var (dueText, dueSortKey) = FormatDue(task.Due);
            var prioritySortKey = 5 - Math.Clamp(task.Priority, 1, 4);

            items.Add(new TaskListItem(
                task.Id,
                task.Content ?? string.Empty,
                projectName,
                dueText,
                dueSortKey,
                $"P{prioritySortKey}",
                prioritySortKey,
                IsCompleted: false));
        }

        items.Sort(CompareItems);
        return items;
    }

    public RenderedTaskList Render(TaskListView view)
    {
        var total = view.Items.Count;
        var pageSize = Math.Max(1, _options.PageSize);
        var startIndex = view.PageIndex * pageSize;
        var pageItems = view.Items
            .Skip(startIndex)
            .Take(pageSize)
            .ToList();

        if (total == 0 || pageItems.Count == 0)
        {
            return new RenderedTaskList(string.Empty, Array.Empty<IReadOnlyList<TelegramButton>>());
        }

        var firstNumber = startIndex + 1;
        var lastNumber = startIndex + pageItems.Count;
        var text = new StringBuilder();
        // Фича 005: заголовок показывает проект, чьи задачи перечислены; сохраняется на всех страницах.
        text.Append("Проект «")
            .Append(Truncate(Normalize(view.ProjectName), ProjectNameDisplayLimit))
            .Append("».\n")
            .Append("Задачи: ")
            .Append(total)
            .Append(". Показаны ")
            .Append(firstNumber)
            .Append('–')
            .Append(lastNumber)
            .Append('.');

        for (var index = 0; index < pageItems.Count; index++)
        {
            var item = pageItems[index];
            var number = startIndex + index + 1;
            text.Append("\n\n");
            if (item.IsCompleted)
            {
                text.Append("✅ ");
            }

            text.Append(number)
                .Append(". ")
                .Append(Truncate(Normalize(item.Title), _options.MaxTitleLength))
                .Append('\n')
                .Append("   ")
                .Append(Truncate(Normalize(item.ProjectName), ProjectNameDisplayLimit))
                .Append(" · ")
                .Append(Normalize(item.DueText))
                .Append(" · ")
                .Append(item.PriorityLabel);
        }

        var buttons = new List<IReadOnlyList<TelegramButton>>();
        var currentRow = new List<TelegramButton>();

        for (var index = 0; index < pageItems.Count; index++)
        {
            var item = pageItems[index];
            if (item.IsCompleted)
            {
                continue;
            }

            var number = startIndex + index + 1;
            currentRow.Add(new TelegramButton(
                $"Выполнить {number}",
                TaskCallbackData.BuildDone(item.TaskId)));

            if (currentRow.Count == 2)
            {
                buttons.Add(currentRow);
                currentRow = new List<TelegramButton>();
            }
        }

        if (currentRow.Count > 0)
        {
            buttons.Add(currentRow);
        }

        if (lastNumber < total)
        {
            buttons.Add([new TelegramButton("Показать ещё", TaskCallbackData.More)]);
        }

        return new RenderedTaskList(text.ToString(), buttons);
    }

    private static string ResolveProjectName(
        string? projectId,
        IReadOnlyDictionary<string, string> projectNames)
    {
        if (!string.IsNullOrWhiteSpace(projectId)
            && projectNames.TryGetValue(projectId, out var projectName)
            && !string.IsNullOrWhiteSpace(projectName))
        {
            return projectName;
        }

        return "Входящие";
    }

    private static (string Text, DateTime? SortKey) FormatDue(TodoistDue? due)
    {
        if (due is null || string.IsNullOrWhiteSpace(due.Date))
        {
            return ("Без срока", null);
        }

        var raw = due.Date.Trim();

        if (raw.Length == 10
            && DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            return (dateOnly.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), dateOnly.ToDateTime(TimeOnly.MinValue));
        }

        if (raw.Length > 10 && raw.Contains('T'))
        {
            var timePart = raw[10..];
            var hasFixedZone = timePart.Contains('Z')
                || timePart.Contains('+')
                || timePart.Contains('-');

            if (hasFixedZone
                && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var fixedDue))
            {
                if (!string.IsNullOrWhiteSpace(due.Timezone))
                {
                    try
                    {
                        var zone = TimeZoneInfo.FindSystemTimeZoneById(due.Timezone);
                        fixedDue = TimeZoneInfo.ConvertTime(fixedDue, zone);
                    }
                    catch (TimeZoneNotFoundException)
                    {
                        // Неизвестный пояс — показываем время как пришло от Todoist.
                    }
                    catch (InvalidTimeZoneException)
                    {
                        // Некорректный пояс — показываем время как пришло от Todoist.
                    }
                }

                return (fixedDue.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture), fixedDue.DateTime);
            }

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var floatingDue))
            {
                return (floatingDue.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture), floatingDue);
            }
        }

        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fallbackDue))
        {
            return (fallbackDue.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), fallbackDue);
        }

        return (Normalize(raw), DateTime.MinValue);
    }

    private static int CompareItems(TaskListItem left, TaskListItem right)
    {
        if (left.DueSortKey.HasValue != right.DueSortKey.HasValue)
        {
            return left.DueSortKey.HasValue ? -1 : 1;
        }

        if (left.DueSortKey.HasValue && right.DueSortKey.HasValue)
        {
            var dueComparison = left.DueSortKey.Value.CompareTo(right.DueSortKey.Value);
            if (dueComparison != 0)
            {
                return dueComparison;
            }
        }

        var priorityComparison = left.PrioritySortKey.CompareTo(right.PrioritySortKey);
        if (priorityComparison != 0)
        {
            return priorityComparison;
        }

        var titleComparison = StringComparer.OrdinalIgnoreCase.Compare(left.Title, right.Title);
        return titleComparison != 0
            ? titleComparison
            : StringComparer.Ordinal.Compare(left.TaskId, right.TaskId);
    }

    private static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "(без названия)";
        }

        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts).Trim();
    }

    private static string Truncate(string text, int maximum)
    {
        var info = new StringInfo(text);
        if (info.LengthInTextElements <= maximum)
        {
            return text;
        }

        return info.SubstringByTextElements(0, maximum).TrimEnd() + "…";
    }
}
