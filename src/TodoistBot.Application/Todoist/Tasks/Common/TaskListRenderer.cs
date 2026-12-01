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
    private const int FallbackButtonTitleLimit = 40;
    private const string DueSeparator = "·";
    private const string BackButtonLabel = "‹ Назад";
    private const string MoreButtonLabel = "Показать ещё";
    public const string RefreshButtonLabel = "🔄 Обновить";
    public const string AddButtonLabel = "➕ Добавить";
    private readonly TaskManagementOptions _options;

    public TaskListRenderer(IOptions<TaskManagementOptions> options)
    {
        _options = options.Value;
    }

    public IReadOnlyList<TaskListItem> MapAndSort(IEnumerable<TodoistTask> tasks)
    {
        var candidates = new List<Candidate>();
        var byId = new Dictionary<string, Candidate>(StringComparer.Ordinal);

        foreach (var task in tasks)
        {
            if (task.Checked || task.IsDeleted || string.IsNullOrWhiteSpace(task.Id) || byId.ContainsKey(task.Id))
            {
                continue;
            }

            var (dueText, dueSortKey) = FormatDue(task.Due);
            var prioritySortKey = 5 - Math.Clamp(task.Priority, 1, 4);
            var parentId = string.IsNullOrWhiteSpace(task.ParentId) ? null : task.ParentId.Trim();

            var candidate = new Candidate(
                task.Id,
                task.Content ?? string.Empty,
                dueText,
                dueSortKey,
                IsHighPriority(prioritySortKey),
                prioritySortKey,
                task.AddedAt,
                parentId);

            candidates.Add(candidate);
            byId[task.Id] = candidate;
        }

        // Карта parentId → дети; корни — задачи без присутствующего родителя (включая самородителя).
        var children = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
        var roots = new List<Candidate>();

        foreach (var candidate in candidates)
        {
            var parentId = candidate.ParentId;
            var hasPresentParent = parentId is not null
                && !string.Equals(parentId, candidate.TaskId, StringComparison.Ordinal)
                && byId.ContainsKey(parentId);

            if (hasPresentParent)
            {
                if (!children.TryGetValue(parentId!, out var siblings))
                {
                    siblings = new List<Candidate>();
                    children[parentId!] = siblings;
                }

                siblings.Add(candidate);
            }
            else
            {
                roots.Add(candidate);
            }
        }

        foreach (var siblings in children.Values)
        {
            siblings.Sort(CompareCandidates);
        }

        roots.Sort(CompareCandidates);

        var items = new List<TaskListItem>(candidates.Count);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        foreach (var root in roots)
        {
            AppendSubtree(root, depth: 0, children, visited, items);
        }

        // Защита от циклов/самородителя: недостигнутые из корней узлы детерминированно
        // добавляются как корни — задачи не теряются, обход не зацикливается.
        if (visited.Count < candidates.Count)
        {
            var remaining = candidates
                .Where(candidate => !visited.Contains(candidate.TaskId))
                .ToList();
            remaining.Sort(CompareCandidates);

            foreach (var node in remaining)
            {
                AppendSubtree(node, depth: 0, children, visited, items);
            }
        }

        return items;
    }

    private static void AppendSubtree(
        Candidate node,
        int depth,
        IReadOnlyDictionary<string, List<Candidate>> children,
        HashSet<string> visited,
        List<TaskListItem> items)
    {
        if (!visited.Add(node.TaskId))
        {
            return;
        }

        items.Add(new TaskListItem(
            node.TaskId,
            node.Title,
            node.DueText,
            node.DueSortKey,
            node.IsBold,
            node.PrioritySortKey,
            IsCompleted: false,
            Depth: depth));

        if (children.TryGetValue(node.TaskId, out var childList))
        {
            foreach (var child in childList)
            {
                AppendSubtree(child, depth + 1, children, visited, items);
            }
        }
    }

    public RenderedTaskList Render(TaskListView view)
    {
        var total = view.Items.Count;
        var pageSize = Math.Max(1, _options.PageSize);
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        var safePage = Math.Clamp(view.PageIndex, 0, totalPages - 1);
        var startIndex = safePage * pageSize;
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
            var title = Truncate(Normalize(item.Title), _options.MaxTitleLength);
            var due = Normalize(item.DueText);
            var (checkbox, callbackData) = item.IsCompleted
                ? ("☑️", TaskCallbackData.BuildReopen(item.TaskId))
                : ("⬜", TaskCallbackData.BuildDone(item.TaskId));
            var indent = IndentText(item.Depth);

            // Чекбокс — инлайн-действие в строке: ⬜ завершает задачу, ☑️ возвращает её.
            // Отступ (неразрывные пробелы) передаёт уровень вложенности подзадачи; у корней его нет.
            // Фича 009: название — основной акцент (жирный для P1/P2), срок — второстепенный (TelegramRichMuted).
            var inlines = new List<ITelegramRichInline>(5);
            if (indent.Length > 0)
            {
                inlines.Add(new TelegramRichText(indent));
            }

            inlines.Add(new TelegramRichAction(checkbox, callbackData, TelegramButtonStyle.Link));
            inlines.Add(new TelegramRichText(" "));
            inlines.Add(item.IsBold ? new TelegramRichBold(title) : (ITelegramRichInline)new TelegramRichText(title));
            inlines.Add(new TelegramRichText($" {DueSeparator} "));
            inlines.Add(new TelegramRichMuted(due));
            paragraphs.Add(new TelegramRichParagraph(inlines));
            fallbackText
                .Append('\n')
                .Append(indent)
                .Append(checkbox)
                .Append(' ')
                .Append(title)
                .Append(' ')
                .Append(DueSeparator)
                .Append(' ')
                .Append(due);

            var fallbackLabel = $"{checkbox} {Truncate(title, FallbackButtonTitleLimit)}";
            currentRow.Add(new TelegramButton(fallbackLabel, callbackData));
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

        // Фича 010: элементы управления («‹ Назад»/«Показать ещё» — по необходимости, «Обновить» — всегда)
        // располагаются в ОДНОМ ряду (на одном уровне), а не отдельными строками.
        var controlButtons = new List<TelegramRichButton>();
        if (safePage > 0)
        {
            controlButtons.Add(new TelegramRichButton(BackButtonLabel, TaskCallbackData.BuildPage(safePage - 1)));
        }

        if (safePage < totalPages - 1)
        {
            controlButtons.Add(new TelegramRichButton(MoreButtonLabel, TaskCallbackData.BuildPage(safePage + 1)));
        }

        controlButtons.Add(new TelegramRichButton(RefreshButtonLabel, TaskCallbackData.Refresh));
        controlButtons.Add(new TelegramRichButton(AddButtonLabel, TaskCallbackData.Add));

        var buttonRows = new List<TelegramRichButtonRow>
        {
            new(controlButtons),
        };
        fallbackButtons.Add(controlButtons
            .Select(button => new TelegramButton(button.Label, button.CallbackData))
            .ToList());

        var message = new TelegramRichMessage(paragraphs, buttonRows);
        var fallback = new TelegramRichFallback(fallbackText.ToString(), fallbackButtons);
        return new RenderedTaskList(message, fallback);
    }

    /// <summary>
    /// Сообщение-уведомление (фича 009): используется, когда после обновления список стал пустым
    /// (в том же сообщении показывается текст об отсутствии задач). Фича 011: с кнопками
    /// «➕ Добавить» и «🔄 Обновить», чтобы добавлять задачи без команды.
    /// </summary>
    public RenderedTaskList RenderNotice(string text)
    {
        var controlButtons = new List<TelegramRichButton>
        {
            new(RefreshButtonLabel, TaskCallbackData.Refresh),
            new(AddButtonLabel, TaskCallbackData.Add),
        };
        var message = new TelegramRichMessage(
            [new TelegramRichParagraph([new TelegramRichText(text)])],
            [new TelegramRichButtonRow(controlButtons)]);
        var fallback = new TelegramRichFallback(
            text,
            [controlButtons.Select(button => new TelegramButton(button.Label, button.CallbackData)).ToList()]);
        return new RenderedTaskList(message, fallback);
    }

    private static bool IsHighPriority(int prioritySortKey) => prioritySortKey <= 2;

    /// <summary>Отступ строки: неразрывные пробелы по уровню вложенности (с ограничением MaxIndentDepth).</summary>
    private string IndentText(int depth)
    {
        if (depth <= 0)
        {
            return string.Empty;
        }

        var clampedDepth = Math.Min(depth, Math.Max(0, _options.MaxIndentDepth));
        var count = clampedDepth * Math.Max(0, _options.TreeIndentSize);
        return count <= 0 ? string.Empty : new string('\u00A0', count);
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
        bool IsBold,
        int PrioritySortKey,
        DateTimeOffset? AddedAt,
        string? ParentId);
}
