using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinToolKit.Models;
using WinToolKit.Services;

namespace WinToolKit;

public partial class EditTodoWindow : Window
{
    private const string EmptyPriority = "无";
    private bool isInitializing;

    public EditTodoWindow(TodoItem item, string rawLine)
        : this(item.Source, rawLine, item.NoteText, "编辑待办", item)
    {
    }

    public EditTodoWindow(TodoFileReference source, string rawLine = "", string noteText = "")
        : this(source, rawLine, noteText, "新建待办", PreviewItem(source, rawLine))
    {
    }

    private EditTodoWindow(TodoFileReference source, string rawLine, string noteText, string title, TodoItem? item)
    {
        InitializeComponent();
        isInitializing = true;

        Title = title;
        TitleTextBlock.Text = title;
        SourceTextBlock.Text = $"{source.DisplayName}: {source.Path}";
        InitializePriorityPicker(item?.RawPriority);
        TodoLineTextBox.Text = rawLine;
        NoteTextBox.Text = noteText;
        DueDatePicker.SelectedDate = item?.DueDate;
        CompletedDatePicker.SelectedDate = item?.CompletedAt;
        isInitializing = false;
        SyncCompletedDateAvailability();
        TodoLineTextBox.Focus();
        TodoLineTextBox.CaretIndex = TodoLineTextBox.Text.Length;
    }

    public string TodoLine => TodoLineTextBox.Text;

    public string NoteText => NoteTextBox.Text;

    public string? SelectedPriority => PriorityComboBox.SelectedItem as string == EmptyPriority
        ? null
        : PriorityComboBox.SelectedItem as string;

    public DateTime? DueDate => DueDatePicker.SelectedDate;

    public DateTime? CompletedDate => IsCompletedLine ? CompletedDatePicker.SelectedDate : null;

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        Save();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Save();
            e.Handled = true;
        }
    }

    private void TodoLineTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!isInitializing)
        {
            SyncCompletedDateAvailability();
        }
    }

    private void ClearDueDateButton_Click(object sender, RoutedEventArgs e)
    {
        DueDatePicker.SelectedDate = null;
    }

    private void ClearCompletedDateButton_Click(object sender, RoutedEventArgs e)
    {
        CompletedDatePicker.SelectedDate = null;
    }

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(TodoLineTextBox.Text))
        {
            MessageBox.Show(this, "待办内容不能为空。", "WinToolKit", MessageBoxButton.OK, MessageBoxImage.Information);
            TodoLineTextBox.Focus();
            return;
        }

        DialogResult = true;
    }

    private bool IsCompletedLine => TodoLineTextBox.Text.TrimStart().StartsWith("x ", StringComparison.Ordinal);

    private void InitializePriorityPicker(string? priority)
    {
        PriorityComboBox.Items.Add(EmptyPriority);
        foreach (var value in Enumerable.Range('A', 26).Select(value => ((char)value).ToString()))
        {
            PriorityComboBox.Items.Add(value);
        }

        PriorityComboBox.SelectedItem = string.IsNullOrWhiteSpace(priority)
            ? EmptyPriority
            : priority.Trim().ToUpperInvariant()[0].ToString();
    }

    private void SyncCompletedDateAvailability()
    {
        var isCompleted = IsCompletedLine;
        CompletedDatePicker.IsEnabled = isCompleted;
        ClearCompletedDateButton.IsEnabled = isCompleted;
        if (isCompleted && CompletedDatePicker.SelectedDate is null)
        {
            CompletedDatePicker.SelectedDate = DateTime.Today;
        }
        else if (!isCompleted)
        {
            CompletedDatePicker.SelectedDate = null;
        }
    }

    private static TodoItem? PreviewItem(TodoFileReference source, string rawLine)
    {
        return string.IsNullOrWhiteSpace(rawLine)
            ? null
            : TodoTextCodec.Parse(rawLine, source, 0);
    }
}
