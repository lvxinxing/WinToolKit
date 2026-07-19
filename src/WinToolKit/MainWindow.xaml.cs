using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using WinToolKit.Models;
using WinToolKit.Services;

namespace WinToolKit;

public partial class MainWindow : Window
{
    private readonly TodoStore store = new();
    private readonly List<TodoItem> currentTasks = new();
    private TodoFileReference? selectedFile;
    private bool isReady;
    private bool isFiltering;

    public MainWindow()
    {
        InitializeComponent();

        MoreNotesTextBox.Text = store.LoadState().MoreNotes;
        selectedFile = store.Files().FirstOrDefault();

        isReady = true;
        SelectSection(ToolkitSection.Todos);
        RefreshFileTabs();
        ReloadTasks();
        SearchTodoTextBox.Focus();
    }

    private void TodoNavButton_Click(object sender, RoutedEventArgs e)
    {
        SelectSection(ToolkitSection.Todos);
    }

    private void MoreNavButton_Click(object sender, RoutedEventArgs e)
    {
        SelectSection(ToolkitSection.More);
    }

    private void SearchTodoTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (isReady)
        {
            RunUiAction("刷新待办筛选失败", ApplyTaskFilter);
        }
    }

    private void SearchTodoTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SearchTodoTextBox.Clear();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            AddTodoFromInput();
            e.Handled = true;
        }
    }

    private void AddTodoButton_Click(object sender, RoutedEventArgs e)
    {
        OpenNewTodoDialog(SearchTodoTextBox.Text.Trim());
    }

    private void ToggleTodoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TodoItem item })
        {
            return;
        }

        var targetState = sender is CheckBox checkbox ? checkbox.IsChecked == true : !item.IsCompleted;
        RunStoreAction(() => store.SetCompleted(item, targetState));
    }

    private void DeleteTodoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TodoItem item })
        {
            return;
        }

        if (MessageBox.Show(this, $"确定删除这条待办吗？\n\n{item.RawLine}", "删除待办", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            RunStoreAction(() => store.DeleteTask(item));
        }
    }

    private void EditTodoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TodoItem item })
        {
            return;
        }

        OpenEditTodoDialog(item);
    }

    private void TodoRow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is FrameworkElement { Tag: TodoItem item })
        {
            OpenEditTodoDialog(item);
            e.Handled = true;
        }
    }

    private void TodoListItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not ListBoxItem { DataContext: TodoItem item })
        {
            return;
        }

        OpenEditTodoDialog(item);
        e.Handled = true;
    }

    private void ProjectTagButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string project })
        {
            ApplySearchToken($"+{project}");
        }
    }

    private void ContextTagButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string context })
        {
            ApplySearchToken($"@{context}");
        }
    }

    private void QuickFilterButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string token })
        {
            ApplySearchToken(token);
        }
    }

    private void ClearFilterButton_Click(object sender, RoutedEventArgs e)
    {
        ApplySearchToken("");
    }

    private void AddCustomFileButton_Click(object sender, RoutedEventArgs e)
    {
        var path = PickTextFile("打开新的 txt tab");
        if (path is null)
        {
            return;
        }

        RunStoreAction(() => selectedFile = store.AddCustomFile(path));
    }

    private void RemoveCustomFileButton_Click(object sender, RoutedEventArgs e)
    {
        if (selectedFile is not { Kind: TodoFileKind.Custom })
        {
            return;
        }

        RunStoreAction(() =>
        {
            store.RemoveCustomFile(selectedFile);
            selectedFile = store.Files().First();
        });
    }

    private void ArchiveCompletedButton_Click(object sender, RoutedEventArgs e)
    {
        RunStoreAction(store.ArchiveCompleted);
    }

    private void OpenTodoFileButton_Click(object sender, RoutedEventArgs e)
    {
        var path = PickTextFile("打开 todo.txt");
        if (path is null)
        {
            return;
        }

        RunStoreAction(() =>
        {
            store.OpenTodoFile(path);
            selectedFile = store.Files().First(file => file.Kind == TodoFileKind.Todo);
        });
    }

    private void CreateTodoFileButton_Click(object sender, RoutedEventArgs e)
    {
        var path = CreateTextFile("新建 todo.txt", "todo.txt");
        if (path is null)
        {
            return;
        }

        RunStoreAction(() =>
        {
            store.OpenTodoFile(path);
            selectedFile = store.Files().First(file => file.Kind == TodoFileKind.Todo);
        });
    }

    private void OpenDoneFileButton_Click(object sender, RoutedEventArgs e)
    {
        var path = PickTextFile("选择 done.txt 归档文件");
        if (path is null)
        {
            return;
        }

        RunStoreAction(() =>
        {
            store.SetDoneFile(path);
            selectedFile = store.Files().First(file => file.Kind == TodoFileKind.Done);
        });
    }

    private void CreateDoneFileButton_Click(object sender, RoutedEventArgs e)
    {
        var path = CreateTextFile("新建 done.txt", "done.txt");
        if (path is null)
        {
            return;
        }

        RunStoreAction(() =>
        {
            store.SetDoneFile(path);
            selectedFile = store.Files().First(file => file.Kind == TodoFileKind.Done);
        });
    }

    private void RevealCurrentFileButton_Click(object sender, RoutedEventArgs e)
    {
        if (selectedFile is null)
        {
            return;
        }

        try
        {
            var arguments = $"/select,\"{selectedFile.Path}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", arguments)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError("无法打开文件位置", ex);
        }
    }

    private void MoreNotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!isReady)
        {
            return;
        }

        RunStoreAction(() => store.SaveMoreNotes(MoreNotesTextBox.Text), reloadTasks: false);
    }

    private void AddTodoFromInput()
    {
        if (selectedFile is null || !selectedFile.IsEditable)
        {
            MessageBox.Show(this, "当前文件不可编辑，请切换到 todo、done 或自定义 txt tab。", "WinToolKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var text = SearchTodoTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        SearchTodoTextBox.Clear();
        RunStoreAction(() => store.CreateRawTask(text, "", selectedFile));
        SearchTodoTextBox.Focus();
    }

    private void OpenNewTodoDialog(string initialText)
    {
        if (selectedFile is null || !selectedFile.IsEditable)
        {
            MessageBox.Show(this, "当前文件不可编辑，请切换到 todo、done 或自定义 txt tab。", "WinToolKit", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new EditTodoWindow(selectedFile, initialText)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            SearchTodoTextBox.Clear();
            RunStoreAction(() => store.CreateRawTask(
                dialog.TodoLine,
                dialog.NoteText,
                selectedFile,
                dialog.SelectedPriority,
                dialog.DueDate,
                dialog.CompletedDate));
            SearchTodoTextBox.Focus();
        }
    }

    private void OpenEditTodoDialog(TodoItem item)
    {
        var dialog = new EditTodoWindow(item, store.RawLineWithoutNote(item))
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            RunStoreAction(() => store.UpdateRawTask(
                item,
                dialog.TodoLine,
                dialog.NoteText,
                dialog.SelectedPriority,
                dialog.DueDate,
                dialog.CompletedDate));
        }
    }

    private void RefreshFileTabs()
    {
        FileTabsPanel.Children.Clear();
        var files = store.Files();
        if (selectedFile is null || files.All(file => file.Path != selectedFile.Path))
        {
            selectedFile = files.FirstOrDefault();
        }

        foreach (var file in files)
        {
            var button = new Button
            {
                Content = file.DisplayName,
                Tag = file,
                ToolTip = file.HelpText,
                MinWidth = 76,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (Style)FindResource("SecondaryButtonStyle")
            };

            if (selectedFile is not null && file.Path == selectedFile.Path)
            {
                button.Background = (Brush)FindResource("SelectedNavigationBrush");
                button.FontWeight = FontWeights.SemiBold;
            }

            button.Click += FileTabButton_Click;
            FileTabsPanel.Children.Add(button);
        }
    }

    private void FileTabButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TodoFileReference file })
        {
            return;
        }

        selectedFile = file;
        SearchTodoTextBox.Clear();
        RefreshFileTabs();
        ReloadTasks();
    }

    private void ReloadTasks()
    {
        if (selectedFile is null)
        {
            currentTasks.Clear();
            TodoListBox.ItemsSource = null;
            UpdateTodoSummary(0, 0);
            return;
        }

        try
        {
            currentTasks.Clear();
            currentTasks.AddRange(store.LoadTasks(selectedFile));
            ApplyTaskFilter();
            UpdateFileStatus();
        }
        catch (Exception ex)
        {
            ShowError("读取待办文件失败", ex);
        }
    }

    private void ApplyTaskFilter()
    {
        if (isFiltering)
        {
            return;
        }

        isFiltering = true;
        try
        {
            ApplyTaskFilterCore();
        }
        finally
        {
            isFiltering = false;
        }
    }

    private void ApplyTaskFilterCore()
    {
        var query = SearchTodoTextBox.Text.Trim().ToLowerInvariant();
        var visible = currentTasks.AsEnumerable();

        RebuildQuickFilters();

        if (!string.IsNullOrWhiteSpace(query))
        {
            visible = visible.Where(task =>
                string.Join(
                        " ",
                        new[]
                        {
                            task.RawLine,
                            task.Title,
                            task.NoteText,
                            task.PriorityText,
                            task.ProjectText,
                            task.ContextText,
                            task.DueDateText
                        })
                    .ToLowerInvariant()
                    .Contains(query));
        }
        else if (selectedFile is { Kind: not TodoFileKind.Done })
        {
            visible = visible.Where(task => !task.IsCompleted);
        }

        var visibleList = visible
            .OrderBy(task => task.IsCompleted)
            .ThenBy(task => task.RawPriority ?? "Z")
            .ThenBy(task => task.DueDate ?? DateTime.MaxValue)
            .ThenBy(task => task.LineNumber)
            .ToList();

        TodoListBox.ItemsSource = visibleList;
        EmptyTodoState.Visibility = visibleList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TodoListBox.Visibility = visibleList.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        var completed = currentTasks.Count(task => task.IsCompleted);
        UpdateTodoSummary(currentTasks.Count - completed, completed);
    }

    private void UpdateTodoSummary(int active, int completed)
    {
        TodoSummaryTextBlock.Text = $"{active} 个未完成 / {completed} 个已完成";
        ArchiveCompletedButton.IsEnabled = HasCompletedTodoTasks();
        RemoveCustomFileButton.IsEnabled = selectedFile is { Kind: TodoFileKind.Custom };
        AddTodoButton.IsEnabled = selectedFile is { IsEditable: true };
        SearchTodoTextBox.IsEnabled = selectedFile is not null;
        UpdateFileStatus();
    }

    private void UpdateFileStatus()
    {
        if (selectedFile is null)
        {
            CurrentFileTextBlock.Text = "";
            return;
        }

        var mode = selectedFile.Kind == TodoFileKind.Done ? "归档可编辑" : "可编辑";
        CurrentFileTextBlock.Text = $"{mode}: {selectedFile.Path}";
    }

    private void RebuildQuickFilters()
    {
        QuickFiltersPanel.Children.Clear();

        var projects = currentTasks
            .SelectMany(task => task.Projects)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(project => project, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var contexts = currentTasks
            .SelectMany(task => task.Contexts)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(context => context, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.IsNullOrWhiteSpace(SearchTodoTextBox.Text))
        {
            QuickFiltersPanel.Children.Add(CreateQuickFilterButton("清除筛选", "", ClearFilterButton_Click));
        }

        foreach (var project in projects)
        {
            QuickFiltersPanel.Children.Add(CreateQuickFilterButton($"+{project}", $"+{project}", QuickFilterButton_Click));
        }

        foreach (var context in contexts)
        {
            QuickFiltersPanel.Children.Add(CreateQuickFilterButton($"@{context}", $"@{context}", QuickFilterButton_Click));
        }

        QuickFiltersPanel.Visibility = QuickFiltersPanel.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private Button CreateQuickFilterButton(string content, string token, RoutedEventHandler handler)
    {
        var button = new Button
        {
            Content = content,
            Tag = token,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(9, 5, 9, 5),
            Style = (Style)FindResource("SecondaryButtonStyle")
        };
        button.Click += handler;
        return button;
    }

    private void ApplySearchToken(string token)
    {
        SearchTodoTextBox.Text = token;
        SearchTodoTextBox.Focus();
        SearchTodoTextBox.CaretIndex = SearchTodoTextBox.Text.Length;
        RunUiAction("刷新待办筛选失败", ApplyTaskFilter);
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    private void SelectSection(ToolkitSection section)
    {
        var isTodo = section == ToolkitSection.Todos;

        TodoView.Visibility = isTodo ? Visibility.Visible : Visibility.Collapsed;
        MoreView.Visibility = isTodo ? Visibility.Collapsed : Visibility.Visible;
        PageTitleTextBlock.Text = isTodo ? "待办事项" : "更多";
        PageSubtitleTextBlock.Text = isTodo
            ? "使用本地 todo.txt / done.txt 管理任务，可直接添加本地 txt 文件。"
            : "先放备注和未来工具入口，方便逐步扩充。";

        SetNavButtonSelected(TodoNavButton, isTodo);
        SetNavButtonSelected(MoreNavButton, !isTodo);
    }

    private void SetNavButtonSelected(Button button, bool isSelected)
    {
        button.Background = (Brush)FindResource(isSelected ? "SelectedNavigationBrush" : "SidebarBackgroundBrush");
        button.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void RunStoreAction(Action action, bool reloadTasks = true)
    {
        try
        {
            action();
            RefreshFileTabs();
            if (reloadTasks)
            {
                ReloadTasks();
            }
        }
        catch (Exception ex)
        {
            ShowError("操作失败", ex);
        }
    }

    private void RunUiAction(string title, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ShowError(title, ex);
        }
    }

    private bool HasCompletedTodoTasks()
    {
        try
        {
            return store.LoadTasks(new TodoFileReference(TodoFileKind.Todo, store.TodoFilePath)).Any(task => task.IsCompleted);
        }
        catch
        {
            return false;
        }
    }

    private string? PickTextFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? CreateTextFile(string title, string defaultName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultName,
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            AddExtension = true,
            DefaultExt = ".txt"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return null;
        }

        if (!File.Exists(dialog.FileName))
        {
            File.WriteAllText(dialog.FileName, string.Empty);
        }

        return dialog.FileName;
    }

    private void ShowError(string title, Exception ex)
    {
        MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private enum ToolkitSection
    {
        Todos,
        More
    }
}
