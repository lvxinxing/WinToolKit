using System.IO;

namespace WinToolKit.Models;

public enum TodoFileKind
{
    Todo,
    Done,
    Custom
}

public sealed class TodoFileReference
{
    public TodoFileReference(TodoFileKind kind, string path)
    {
        Kind = kind;
        Path = System.IO.Path.GetFullPath(path);
    }

    public TodoFileKind Kind { get; }

    public string Path { get; }

    public bool IsEditable => true;

    public string DisplayName
    {
        get
        {
            return Kind switch
            {
                TodoFileKind.Todo => "todo",
                TodoFileKind.Done => "done",
                _ => System.IO.Path.GetFileNameWithoutExtension(Path)
            };
        }
    }

    public string HelpText => Path;

    public override string ToString()
    {
        return DisplayName;
    }
}
