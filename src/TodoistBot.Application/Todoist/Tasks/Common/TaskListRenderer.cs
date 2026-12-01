namespace TodoistBot.Application.Todoist.Tasks.Common;

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;

/// <summary>Готовое насыщенное сообщение страницы списка и его plain-представление на случай деградации.</summary>
public sealed record RenderedTaskList(
    TelegramRichMessage Message,
    TelegramRichFallback Fallback);

/// <summary>Маппинг задач Todoist в элементы списка, сортировка и рендеринг страницы.</summary>
public sealed class TaskListRenderer
{
    private const int ProjectNameDisplayLimit = 80;
    private readonly TaskManagementOptions _options;

    public TaskListRenderer(IOptions<TaskManagementOptions> options)
    {
        _options = options.Value;
    }

    public IReadOnlyList<TaskListItem> MapAndSort(IEnumerable<TodoistTask> tasks)
    {
        var candidates = new List<Candidate>();

        foreach (var task in tasks)
        {
            if (task.Checked || task.IsDeleted || string.IsNullOrWhiteSpace(task.Id))
            {
                continue;
            }

            var (dueText, dueSortKey) = FormatDue(task.Due);
            var prioritySortKey = 5 - Math.Clamp(task.Priority, 1, 4);

            candidates.Add(new Candidate(
                task.Id,
                task.Content ?? string.Empty,
                dueText,
                dueSortKey,
                PriorityEmoji(prioritySortKey),
                prioritySortKey,
                task.AddedAt));
        }

        candidates.Sort(CompareCandidates);

        var items = new List<TaskListItem>(candidates.Count);
        foreach (var candidate in candidates)
        {
            items.Add(new TaskListItem(
                candidate.TaskId,
                candidate.Title,
                candidate.DueText,
                candidate.DueSortKey,
                candidate.PriorityEmoji,
                candidate.PrioritySortKey,
                IsCompleted: false));
        }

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
            return new RenderedTaskList(
                new TelegramRichMessage(Array.Empty<TelegramRichParagraph>(), Array.Empty<TelegramRichButtonRow>()),
                new TelegramRichFallback(string.Empty, Array.Empty<IReadOnlyList<TelegramButton>>()));
        }

        var firstNumber = startIndex + 1;
        var lastNumber = startIndex + pageItems.Count;

        // Фича 005: заголовок показывает проект, чьи задачи перечислены; сохраняется на всех страницах.
        var header = $"Проект «{Truncate(Normalize(view.ProjectName), ProjectNameDisplayLimit)}».\n"
            + $"Задачи: {total}. Показаны {firstNumber}–{lastNumber}.";

        var paragraphs = new List<TelegramRichParagraph>
        {
            new([new TelegramRichText(header)]),
        };

        var fallbackText = new StringBuilder(header);
        var fallbackButtons = new List<IReadOnlyList<TelegramButton>>();
        var currentRow = new List<TelegramButton>();

        for (var index = 0; index < pageItems.Count; index++)
        {
            var item = pageItems[index];
            var number = startIndex + index + 1;
            var title = Truncate(Normalize(item.Title), _options.MaxTitleLength);
            var line = $"{number}. {item.PriorityEmoji} {title} · {Normalize(item.DueText)}";

            if (item.IsCompleted)
            {
                // Завершённая (в снимке) задача: без действия, с отдельной отметкой (не путать с действием ✅).
                var completedLine = $"✔ {line} (выполнено)";
                paragraphs.Add(new TelegramRichParagraph([new TelegramRichText(completedLine)]));
                fallbackText.Append('\n').Append(completedLine);
                continue;
            }

            paragraphs.Add(new TelegramRichParagraph(
            [
                new TelegramRichText(line + " "),
                new TelegramRichAction("✅", TaskCallbackData.BuildDone(item.TaskId), TelegramButtonStyle.Link),
            ]));
            fallbackText.Append('\n').Append(line);

            currentRow.Add(new TelegramButton($"Выполнить {number}", TaskCallbackData.BuildDone(item.TaskId)));
            if (currentRow.Count == 2)
            {
                fallbackButtons.Add(currentRow);
                currentRow = new List<TelegramButton>();
            }
        }

        if (currentRow.Count > 0)
        {
            fallbackButtons.Add(currentRow);
        }

        var buttonRows = new List<TelegramRichButtonRow>();
        if (lastNumber < total)
        {
            buttonRows.Add(new TelegramRichButtonRow([new TelegramRichButton("Показать ещё", TaskCallbackData.More)]));
            fallbackButtons.Add([new TelegramButton("Показать ещё", TaskCallbackData.More)]);
        }

        var message = new TelegramRichMessage(paragraphs, buttonRows);
        var fallback = new TelegramRichFallback(fallbackText.ToString(), fallbackButtons);
        return new RenderedTaskList(message, fallback);
    }

    private static string PriorityEmoji(int prioritySortKey) => prioritySortKey switch
    {
        1 => "🔴",
        2 => "🟠",
        3 => "🔵",
        _ => "⚪",
    };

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

    private static int CompareCandidates(Candidate left, Candidate right)
    {
        // 1. Задачи со сроком — выше задач без срока.
        if (left.DueSortKey.HasValue != right.DueSortKey.HasValue)
        {
            return left.DueSortKey.HasValue ? -1 : 1;
        }

        if (left.DueSortKey.HasValue && right.DueSortKey.HasValue)
        {
            // 2. Внутри группы «со сроком» — ближайший срок выше.
            var dueComparison = left.DueSortKey.Value.CompareTo(right.DueSortKey.Value);
            if (dueComparison != 0)
            {
                return dueComparison;
            }
        }
        else
        {
            // 3. Внутри группы «без срока» — самая новая выше; без даты создания — в конце группы.
            if (left.AddedAt.HasValue != right.AddedAt.HasValue)
            {
                return left.AddedAt.HasValue ? -1 : 1;
            }

            if (left.AddedAt.HasValue && right.AddedAt.HasValue)
            {
                var addedComparison = right.AddedAt.Value.CompareTo(left.AddedAt.Value);
                if (addedComparison != 0)
                {
                    return addedComparison;
                }
            }
        }

        // 4. Равенство ключей — важность P1→P4, затем название, затем идентификатор.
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

    private sealed record Candidate(
        string TaskId,
        string Title,
        string DueText,
        DateTime? DueSortKey,
        string PriorityEmoji,
        int PrioritySortKey,
        DateTimeOffset? AddedAt);
}
