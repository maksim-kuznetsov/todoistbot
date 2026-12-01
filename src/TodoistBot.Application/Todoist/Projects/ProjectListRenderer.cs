namespace TodoistBot.Application.Todoist.Projects;

using TodoistBot.Application.Abstractions;

/// <summary>Сформированный экран выбора проекта.</summary>
public sealed record ProjectListView(string Text, IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows);

/// <summary>
/// Рендер списка проектов + пагинация + текущий выбор. «Входящие» первым. plain text ≤4096; кнопок ≤10/строку.
/// FR-002/003/004; contracts/project-selection.md. Не секреты.
/// </summary>
public static class ProjectListRenderer
{
    public static ProjectListView Render(
        IReadOnlyList<TodoistProject> projects,
        string? selectedProjectId,
        int page,
        bool currentValid)
    {
        var ordered = OrderWithInboxFirst(projects);
        var total = ordered.Count;
        var pageSize = ProjectMessages.PageSize;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        var safePage = Math.Clamp(page, 1, totalPages);

        var selectedNormalized = string.IsNullOrWhiteSpace(selectedProjectId) ? null : selectedProjectId.Trim();
        var inboxId = ordered.FirstOrDefault(p => p.IsInbox)?.Id;

        var isInboxSelected = selectedNormalized is null
            || (inboxId is not null && string.Equals(selectedNormalized, inboxId, StringComparison.Ordinal));
        var currentName = ResolveCurrentName(ordered, selectedNormalized, isInboxSelected);

        var rows = new List<IReadOnlyList<TelegramButton>>();

        var pageItems = ordered.Skip((safePage - 1) * pageSize).Take(pageSize);
        foreach (var project in pageItems)
        {
            var name = ProjectMessages.TruncateName(project.Name);
            if (string.IsNullOrWhiteSpace(name))
            {
                name = project.IsInbox ? ProjectMessages.InboxName : project.Id;
            }

            string marked;
            string callback;
            if (project.IsInbox)
            {
                marked = isInboxSelected ? $"{ProjectMessages.SelectedMark} {ProjectMessages.InboxName}" : ProjectMessages.InboxName;
                callback = ProjectCallbackData.Inbox;
            }
            else
            {
                var isSel = string.Equals(selectedNormalized, project.Id, StringComparison.Ordinal);
                marked = isSel ? $"{ProjectMessages.SelectedMark} {name}" : name;
                callback = ProjectCallbackData.BuildSelect(project.Id);
            }

            rows.Add(new List<TelegramButton> { new(marked, callback) });
        }

        if (totalPages > 1)
        {
            var noop = new TelegramButton(" ", ProjectCallbackData.Noop);
            var nav = new List<TelegramButton>();
            if (safePage > 1)
            {
                nav.Add(new TelegramButton(ProjectMessages.PrevButton, ProjectCallbackData.BuildPage(safePage - 1)));
            }

            nav.Add(noop);
            if (safePage < totalPages)
            {
                nav.Add(new TelegramButton(ProjectMessages.NextButton, ProjectCallbackData.BuildPage(safePage + 1)));
            }

            rows.Add(nav);
        }

        if (!isInboxSelected)
        {
            rows.Add(new List<TelegramButton> { new(ProjectMessages.ResetButton, ProjectCallbackData.Reset) });
        }

        var lines = new List<string>
        {
            ProjectMessages.Title,
            ProjectMessages.CurrentLine(currentName, !currentValid && !isInboxSelected),
            ProjectMessages.PageLine(safePage, totalPages, total),
        };
        if (totalPages > 1)
        {
            // пустая строка перед навигацией не нужна
        }

        var text = string.Join("\n", lines);
        if (text.Length > ProjectMessages.MaxMessageLength)
        {
            text = text[..ProjectMessages.MaxMessageLength];
        }

        return new ProjectListView(text, rows);
    }

    private static List<TodoistProject> OrderWithInboxFirst(IReadOnlyList<TodoistProject> projects)
    {
        var inbox = projects.Where(p => p.IsInbox).ToList();
        var rest = projects.Where(p => !p.IsInbox).ToList();
        var result = new List<TodoistProject>(inbox.Count + rest.Count);
        result.AddRange(inbox);
        result.AddRange(rest);
        if (result.Count == 0 || !result.Any(p => p.IsInbox))
        {
            result.Insert(0, new TodoistProject(string.Empty, ProjectMessages.InboxName, IsInbox: true));
        }

        return result;
    }

    private static string ResolveCurrentName(
        IReadOnlyList<TodoistProject> ordered,
        string? selectedNormalized,
        bool isInboxSelected)
    {
        if (isInboxSelected)
        {
            return ProjectMessages.InboxName;
        }

        var match = ordered.FirstOrDefault(p => string.Equals(p.Id, selectedNormalized, StringComparison.Ordinal));
        return match is null ? ProjectMessages.InboxName : ProjectMessages.TruncateName(match.Name);
    }
}
