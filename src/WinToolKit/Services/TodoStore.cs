using System.IO;
using System.Text.Json;
using WinToolKit.Models;

namespace WinToolKit.Services;

public sealed class TodoStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string appDirectory;
    private readonly string stateFilePath;
    private readonly bool preferExistingSleekFile;
    private AppState state;

    public TodoStore(string? appDirectoryOverride = null)
    {
        preferExistingSleekFile = appDirectoryOverride is null;
        appDirectory = appDirectoryOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinToolKit");
        stateFilePath = Path.Combine(appDirectory, "state.json");
        Directory.CreateDirectory(appDirectory);

        state = LoadStateFromDisk();
        InitializeDefaultFiles();
        EnsureConfiguredFilesExist();
        SaveState(state);
    }

    public string TodoFilePath => state.TodoFilePath!;

    public string DoneFilePath => state.DoneFilePath!;

    public IReadOnlyList<string> CustomFilePaths => state.CustomFilePaths;

    public AppState LoadState()
    {
        return state;
    }

    public void SaveMoreNotes(string notes)
    {
        state.MoreNotes = notes;
        SaveState(state);
    }

    public IReadOnlyList<TodoFileReference> Files()
    {
        var files = new List<TodoFileReference>
        {
            new(TodoFileKind.Todo, TodoFilePath),
            new(TodoFileKind.Done, DoneFilePath)
        };

        files.AddRange(state.CustomFilePaths.Select(path => new TodoFileReference(TodoFileKind.Custom, path)));
        return files;
    }

    public IReadOnlyList<TodoItem> LoadTasks(TodoFileReference file)
    {
        EnsureTextFileExists(file.Path);
        return ParseLines(ReadLines(file.Path), file);
    }

    public void OpenTodoFile(string path)
    {
        state.TodoFilePath = NormalizePath(path);
        var siblingDone = Path.Combine(Path.GetDirectoryName(state.TodoFilePath)!, "done.txt");
        if (File.Exists(siblingDone))
        {
            state.DoneFilePath = siblingDone;
        }

        EnsureConfiguredFilesExist();
        SaveState(state);
    }

    public void SetDoneFile(string path)
    {
        state.DoneFilePath = NormalizePath(path);
        EnsureConfiguredFilesExist();
        SaveState(state);
    }

    public TodoFileReference AddCustomFile(string path)
    {
        var normalized = NormalizePath(path);
        if (!state.CustomFilePaths.Any(existing => SamePath(existing, normalized)))
        {
            state.CustomFilePaths.Add(normalized);
        }

        EnsureTextFileExists(normalized);
        SaveState(state);
        return new TodoFileReference(TodoFileKind.Custom, normalized);
    }

    public void RemoveCustomFile(TodoFileReference file)
    {
        if (file.Kind != TodoFileKind.Custom)
        {
            return;
        }

        state.CustomFilePaths.RemoveAll(path => SamePath(path, file.Path));
        SaveState(state);
    }

    public void ResetTodoToDefault()
    {
        var directory = DefaultTodoDirectory(preferSleek: false);
        state.TodoFilePath = Path.Combine(directory, "todo.txt");
        state.DoneFilePath = Path.Combine(directory, "done.txt");
        EnsureConfiguredFilesExist();
        SaveState(state);
    }

    public void ResetDoneToTodoSibling()
    {
        state.DoneFilePath = Path.Combine(Path.GetDirectoryName(TodoFilePath)!, "done.txt");
        EnsureConfiguredFilesExist();
        SaveState(state);
    }

    public void CreateRawTask(string rawLine, string note, TodoFileReference file)
    {
        if (!file.IsEditable)
        {
            return;
        }

        var taskLines = LinesByApplyingNote(rawLine, note, file);
        if (taskLines.Count == 0)
        {
            return;
        }

        var existing = ReadLines(file.Path);
        existing.AddRange(taskLines);
        WriteLines(file.Path, existing);
    }

    public void CreateRawTask(
        string rawLine,
        string note,
        TodoFileReference file,
        string? priority,
        DateTime? dueDate,
        DateTime? completedAt)
    {
        if (!file.IsEditable)
        {
            return;
        }

        var taskLines = LinesByApplyingNote(rawLine, note, file, attributes: new TodoTaskAttributes(priority, dueDate, completedAt));
        if (taskLines.Count == 0)
        {
            return;
        }

        var existing = ReadLines(file.Path);
        existing.AddRange(taskLines);
        WriteLines(file.Path, existing);
    }

    public void SetCompleted(TodoItem item, bool isCompleted)
    {
        if (!item.Source.IsEditable)
        {
            return;
        }

        if (item.Source.Kind == TodoFileKind.Done && !isCompleted)
        {
            RestoreArchivedTask(item);
            return;
        }

        UpdateTask(item, task =>
        {
            task.IsCompleted = isCompleted;
            task.CompletedAt = isCompleted ? DateTime.Today : null;
            task.CreatedAt ??= DateTime.Today;
        });
    }

    public void UpdateRawTask(TodoItem item, string rawLine, string note)
    {
        if (!item.Source.IsEditable)
        {
            return;
        }

        var rendered = LinesByApplyingNote(rawLine, note, item.Source, item);
        if (rendered.Count == 0)
        {
            return;
        }

        ReplaceTaskLines(item, rendered);
    }

    public void UpdateRawTask(
        TodoItem item,
        string rawLine,
        string note,
        string? priority,
        DateTime? dueDate,
        DateTime? completedAt)
    {
        if (!item.Source.IsEditable)
        {
            return;
        }

        var rendered = LinesByApplyingNote(
            rawLine,
            note,
            item.Source,
            item,
            new TodoTaskAttributes(priority, dueDate, completedAt));
        if (rendered.Count == 0)
        {
            return;
        }

        ReplaceTaskLines(item, rendered);
    }

    public void DeleteTask(TodoItem item)
    {
        if (!item.Source.IsEditable)
        {
            return;
        }

        var lines = ReadLines(item.Source.Path);
        var range = TaskLineRange(lines, item.LineNumber);
        lines.RemoveRange(range.Start, range.Count);
        WriteLines(item.Source.Path, lines);
    }

    public void ArchiveCompleted()
    {
        var todoFile = new TodoFileReference(TodoFileKind.Todo, TodoFilePath);
        var todoLines = ReadLines(TodoFilePath);
        var openLines = new List<string>();
        var completedLines = new List<string>();
        var index = 0;

        while (index < todoLines.Count)
        {
            var line = todoLines[index];
            if (TodoTextCodec.NoteTextFromCommentLine(line) is not null)
            {
                openLines.Add(line);
                index++;
                continue;
            }

            var range = TaskLineRange(todoLines, index);
            var block = todoLines.GetRange(range.Start, range.Count);
            var task = TodoTextCodec.Parse(line, todoFile, index);
            if (task.IsCompleted)
            {
                completedLines.AddRange(block);
            }
            else
            {
                openLines.AddRange(block);
            }

            index = range.Start + range.Count;
        }

        if (completedLines.Count == 0)
        {
            return;
        }

        var doneLines = ReadLines(DoneFilePath);
        doneLines.AddRange(completedLines);
        WriteLines(TodoFilePath, openLines);
        WriteLines(DoneFilePath, doneLines);
    }

    public string RawLineWithoutNote(TodoItem item)
    {
        return TodoTextCodec.LineWithoutNote(item.RawLine);
    }

    private void RestoreArchivedTask(TodoItem item)
    {
        var lines = ReadLines(item.Source.Path);
        var range = TaskLineRange(lines, item.LineNumber);
        if (range.Count == 0)
        {
            return;
        }

        var task = TodoTextCodec.Parse(lines[item.LineNumber], item.Source, item.LineNumber);
        var notes = NoteLines(lines, item.LineNumber, range.Count);
        if (notes.Count > 0)
        {
            task.NoteText = string.Join(Environment.NewLine, notes).Trim();
        }

        task.IsCompleted = false;
        task.CompletedAt = null;
        task.CreatedAt ??= DateTime.Today;

        lines.RemoveRange(range.Start, range.Count);
        WriteLines(item.Source.Path, lines);

        var todoLines = ReadLines(TodoFilePath);
        todoLines.AddRange(TodoTextCodec.RenderLines(task));
        WriteLines(TodoFilePath, todoLines);
    }

    private void UpdateTask(TodoItem item, Action<TodoItem> mutate)
    {
        var lines = ReadLines(item.Source.Path);
        var range = TaskLineRange(lines, item.LineNumber);
        if (range.Count == 0)
        {
            return;
        }

        var task = TodoTextCodec.Parse(lines[item.LineNumber], item.Source, item.LineNumber);
        var notes = NoteLines(lines, item.LineNumber, range.Count);

        if (notes.Count > 0)
        {
            task.NoteText = string.Join(Environment.NewLine, notes).Trim();
        }

        mutate(task);
        var rendered = TodoTextCodec.RenderLines(task);
        ReplaceTaskLines(item, rendered);
    }

    private void ReplaceTaskLines(TodoItem item, IReadOnlyList<string> rendered)
    {
        var lines = ReadLines(item.Source.Path);
        var range = TaskLineRange(lines, item.LineNumber);
        if (range.Count == 0)
        {
            return;
        }

        lines.RemoveRange(range.Start, range.Count);
        lines.InsertRange(range.Start, rendered);
        WriteLines(item.Source.Path, lines);
    }

    private AppState LoadStateFromDisk()
    {
        if (!File.Exists(stateFilePath))
        {
            return new AppState();
        }

        try
        {
            var json = File.ReadAllText(stateFilePath);
            return JsonSerializer.Deserialize<AppState>(json) ?? new AppState();
        }
        catch
        {
            return new AppState();
        }
    }

    private void SaveState(AppState value)
    {
        Directory.CreateDirectory(appDirectory);
        var json = JsonSerializer.Serialize(value, JsonOptions);
        File.WriteAllText(stateFilePath, json);
    }

    private void InitializeDefaultFiles()
    {
        var directory = DefaultTodoDirectory(preferSleek: preferExistingSleekFile);
        state.TodoFilePath ??= Path.Combine(directory, "todo.txt");
        state.DoneFilePath ??= Path.Combine(Path.GetDirectoryName(state.TodoFilePath)!, "done.txt");
        state.CustomFilePaths = state.CustomFilePaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(NormalizePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void EnsureConfiguredFilesExist()
    {
        EnsureTextFileExists(TodoFilePath);
        EnsureTextFileExists(DoneFilePath);
        foreach (var path in state.CustomFilePaths)
        {
            EnsureTextFileExists(path);
        }
    }

    private void EnsureTextFileExists(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(path))
        {
            File.WriteAllText(path, string.Empty);
        }
    }

    private static List<TodoItem> ParseLines(IReadOnlyList<string> lines, TodoFileReference source)
    {
        var tasks = new List<TodoItem>();
        var index = 0;

        while (index < lines.Count)
        {
            var line = lines[index];
            if (TodoTextCodec.NoteTextFromCommentLine(line) is not null)
            {
                index++;
                continue;
            }

            var task = TodoTextCodec.Parse(line, source, index);
            var notes = new List<string>();
            var nextIndex = index + 1;
            while (nextIndex < lines.Count)
            {
                var note = TodoTextCodec.NoteTextFromCommentLine(lines[nextIndex]);
                if (note is null)
                {
                    break;
                }

                notes.Add(note);
                nextIndex++;
            }

            if (notes.Count > 0)
            {
                task.NoteText = string.Join(Environment.NewLine, notes).Trim();
            }

            tasks.Add(task);
            index = nextIndex;
        }

        return tasks;
    }

    private static List<string> LinesByApplyingNote(
        string rawLine,
        string note,
        TodoFileReference source,
        TodoItem? previous = null,
        TodoTaskAttributes? attributes = null)
    {
        var line = rawLine.Trim();
        if (string.IsNullOrWhiteSpace(line))
        {
            return new List<string>();
        }

        var task = TodoTextCodec.Parse(line, source, previous?.LineNumber ?? 0);
        if (!task.IsCompleted && task.CreatedAt is null)
        {
            task.CreatedAt = previous?.CreatedAt ?? DateTime.Today;
        }
        else if (task.IsCompleted)
        {
            task.CreatedAt ??= previous?.CreatedAt ?? DateTime.Today;
            task.CompletedAt ??= previous?.CompletedAt ?? DateTime.Today;
        }

        if (attributes is { } selected)
        {
            task.RawPriority = selected.Priority;
            task.DueDate = selected.DueDate;
            task.CompletedAt = task.IsCompleted ? selected.CompletedAt ?? DateTime.Today : null;
        }

        task.NoteText = TodoTextCodec.NormalizeNoteText(note);
        return TodoTextCodec.RenderLines(task);
    }

    private static List<string> NoteLines(IReadOnlyList<string> lines, int lineNumber, int count)
    {
        return lines
            .Skip(lineNumber + 1)
            .Take(count - 1)
            .Select(TodoTextCodec.NoteTextFromCommentLine)
            .Where(note => note is not null)
            .Select(note => note!)
            .ToList();
    }

    private static List<string> ReadLines(string path)
    {
        if (!File.Exists(path))
        {
            return new List<string>();
        }

        return File.ReadAllLines(path)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
    }

    private static void WriteLines(string path, IReadOnlyList<string> lines)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var content = lines.Count == 0 ? string.Empty : string.Join(Environment.NewLine, lines) + Environment.NewLine;
        File.WriteAllText(path, content);
    }

    private static (int Start, int Count) TaskLineRange(IReadOnlyList<string> lines, int lineNumber)
    {
        if (lineNumber < 0 || lineNumber >= lines.Count)
        {
            return (0, 0);
        }

        var end = lineNumber + 1;
        while (end < lines.Count && TodoTextCodec.NoteTextFromCommentLine(lines[end]) is not null)
        {
            end++;
        }

        return (lineNumber, end - lineNumber);
    }

    private string DefaultTodoDirectory(bool preferSleek)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var sleek = Path.Combine(documents, "sleek");
        if (preferSleek && File.Exists(Path.Combine(sleek, "todo.txt")))
        {
            return sleek;
        }

        return Path.Combine(appDirectory, "todos");
    }

    private static string NormalizePath(string path)
    {
        return Path.GetFullPath(path);
    }

    private static bool SamePath(string left, string right)
    {
        return string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);
    }
}

internal static class TodoTextCodec
{
    private const string DateFormat = "yyyy-MM-dd";

    public static TodoItem Parse(string line, TodoFileReference source, int lineNumber)
    {
        var remaining = line.Trim();
        var isCompleted = false;
        DateTime? completedAt = null;
        DateTime? createdAt = null;
        string? rawPriority = null;

        if (remaining.StartsWith("x ", StringComparison.Ordinal))
        {
            isCompleted = true;
            remaining = remaining[2..].TrimStart();
            if (PopFirstToken(ref remaining) is { } completedToken && TryParseDate(completedToken, out var completedDate))
            {
                completedAt = completedDate;
            }
        }

        if (!isCompleted && remaining.Length >= 4 && remaining[0] == '(' && char.IsUpper(remaining[1]) && remaining[2] == ')' && remaining[3] == ' ')
        {
            rawPriority = remaining[1].ToString();
            remaining = remaining[4..].TrimStart();
        }

        if (PeekFirstToken(remaining) is { } createdToken && TryParseDate(createdToken, out var createdDate))
        {
            _ = PopFirstToken(ref remaining);
            createdAt = createdDate;
        }

        var titleTokens = new List<string>();
        var projects = new List<string>();
        var contexts = new List<string>();
        DateTime? dueDate = null;

        foreach (var token in remaining.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("+", StringComparison.Ordinal) && token.Length > 1)
            {
                projects.Add(token[1..]);
            }
            else if (token.StartsWith("@", StringComparison.Ordinal) && token.Length > 1)
            {
                contexts.Add(token[1..]);
            }
            else if (token.StartsWith("due:", StringComparison.OrdinalIgnoreCase) && TryParseDate(token[4..], out var due))
            {
                dueDate = due;
            }
            else if (token.StartsWith("pri:", StringComparison.OrdinalIgnoreCase) && rawPriority is null)
            {
                rawPriority = token[4..].ToUpperInvariant();
            }
            else
            {
                var titleToken = ExtractInlineTags(token, projects, contexts);
                if (!string.IsNullOrWhiteSpace(titleToken))
                {
                    titleTokens.Add(titleToken);
                }
            }
        }

        return new TodoItem
        {
            Id = $"{source.Path}:{lineNumber}",
            Source = source,
            LineNumber = lineNumber,
            RawLine = line,
            Title = string.Join(" ", titleTokens),
            RawPriority = string.IsNullOrWhiteSpace(rawPriority) ? null : rawPriority,
            CreatedAt = createdAt,
            CompletedAt = completedAt,
            DueDate = dueDate,
            IsCompleted = isCompleted,
            Projects = NormalizeTags(projects),
            Contexts = NormalizeTags(contexts)
        };
    }

    public static string Render(TodoItem task)
    {
        var tokens = new List<string>();
        var createdAt = task.CreatedAt ?? DateTime.Today;

        if (task.IsCompleted)
        {
            tokens.Add("x");
            tokens.Add((task.CompletedAt ?? DateTime.Today).ToString(DateFormat));
            tokens.Add(createdAt.ToString(DateFormat));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(task.RawPriority))
            {
                tokens.Add($"({task.RawPriority!.ToUpperInvariant()[0]})");
            }

            if (task.CreatedAt is not null)
            {
                tokens.Add(task.CreatedAt.Value.ToString(DateFormat));
            }
        }

        if (!string.IsNullOrWhiteSpace(task.Title))
        {
            tokens.AddRange(task.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        tokens.AddRange(task.Projects.Select(project => $"+{project}"));
        tokens.AddRange(task.Contexts.Select(context => $"@{context}"));

        if (task.DueDate is not null)
        {
            tokens.Add($"due:{task.DueDate.Value.ToString(DateFormat)}");
        }

        if (task.IsCompleted && !string.IsNullOrWhiteSpace(task.RawPriority))
        {
            tokens.Add($"pri:{task.RawPriority}");
        }

        return string.Join(" ", tokens);
    }

    public static List<string> RenderLines(TodoItem task)
    {
        var lines = new List<string> { Render(task) };
        var note = NormalizeNoteText(task.NoteText);
        if (string.IsNullOrWhiteSpace(note))
        {
            return lines;
        }

        lines.AddRange(note
            .Split(Environment.NewLine, StringSplitOptions.None)
            .Select(line => string.IsNullOrEmpty(line) ? "#" : $"# {line}"));
        return lines;
    }

    public static string NormalizeNoteText(string text)
    {
        return text.Trim();
    }

    public static string LineWithoutNote(string line)
    {
        return string.Join(
            " ",
            line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !token.StartsWith("note:", StringComparison.OrdinalIgnoreCase)));
    }

    public static string? NoteTextFromCommentLine(string line)
    {
        var trimmed = line.Trim();
        if (trimmed == "#")
        {
            return "";
        }

        return trimmed.StartsWith("# ", StringComparison.Ordinal) ? trimmed[2..] : null;
    }

    private static string? PopFirstToken(ref string value)
    {
        var trimmed = value.TrimStart();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            value = "";
            return null;
        }

        var index = trimmed.IndexOf(' ');
        if (index < 0)
        {
            value = "";
            return trimmed;
        }

        var token = trimmed[..index];
        value = trimmed[(index + 1)..];
        return token;
    }

    private static string? PeekFirstToken(string value)
    {
        return PopFirstToken(ref value);
    }

    private static bool TryParseDate(string text, out DateTime date)
    {
        return DateTime.TryParseExact(
            text,
            DateFormat,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out date);
    }

    private static string ExtractInlineTags(string token, List<string> projects, List<string> contexts)
    {
        var title = token;
        title = ExtractInlineTag(title, '+', projects);
        title = ExtractInlineTag(title, '@', contexts);
        return title;
    }

    private static string ExtractInlineTag(string token, char marker, List<string> values)
    {
        var markerIndex = token.IndexOf(marker);
        if (markerIndex <= 0 || markerIndex >= token.Length - 1)
        {
            return token;
        }

        var value = token[(markerIndex + 1)..].Trim();
        if (!string.IsNullOrWhiteSpace(value))
        {
            values.Add(value);
        }

        return token[..markerIndex];
    }

    private static List<string> NormalizeTags(IEnumerable<string> tags)
    {
        var normalized = new List<string>();
        foreach (var tag in tags.Select(tag => tag.Trim().Replace(" ", "")).Where(tag => !string.IsNullOrWhiteSpace(tag)))
        {
            if (!normalized.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                normalized.Add(tag);
            }
        }

        return normalized;
    }
}

internal sealed record TodoTaskAttributes(string? Priority, DateTime? DueDate, DateTime? CompletedAt);
