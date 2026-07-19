namespace WinToolKit.Models;

public sealed class TodoItem
{
    public string Id { get; set; } = string.Empty;

    public TodoFileReference Source { get; set; } = new(TodoFileKind.Todo, "todo.txt");

    public int LineNumber { get; set; }

    public string RawLine { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? RawPriority { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? DueDate { get; set; }

    public bool IsCompleted { get; set; }

    public string NoteText { get; set; } = string.Empty;

    public List<string> Projects { get; set; } = new();

    public List<string> Contexts { get; set; } = new();

    public string PriorityText => string.IsNullOrWhiteSpace(RawPriority) ? "无" : RawPriority!;

    public string CreatedAtText => CreatedAt?.ToString("yyyy-MM-dd") ?? "";

    public string CompletedAtText => CompletedAt?.ToString("yyyy-MM-dd") ?? "";

    public string DueDateText => DueDate?.ToString("yyyy-MM-dd") ?? "";

    public string ProjectText => Projects.Count == 0 ? "" : "+" + string.Join(" +", Projects);

    public string ContextText => Contexts.Count == 0 ? "" : "@" + string.Join(" @", Contexts);

    public string CompletionButtonText => IsCompleted ? "撤销完成" : "完成";

    public string PriorityDisplay => $"优先级 {PriorityText}";

    public string CreatedAtDisplay => string.IsNullOrWhiteSpace(CreatedAtText) ? "" : $"创建 {CreatedAtText}";

    public string CompletedAtDisplay => string.IsNullOrWhiteSpace(CompletedAtText) ? "" : $"完成 {CompletedAtText}";

    public string DueDateDisplay => string.IsNullOrWhiteSpace(DueDateText) ? "" : $"截止 {DueDateText}";
}
