namespace WinToolKit.Models;

public sealed class AppState
{
    public string MoreNotes { get; set; } = "这里可以记录暂时还没归类的小工具想法、快捷操作和日常备忘。";

    public string? TodoFilePath { get; set; }

    public string? DoneFilePath { get; set; }

    public List<string> CustomFilePaths { get; set; } = new();
}
