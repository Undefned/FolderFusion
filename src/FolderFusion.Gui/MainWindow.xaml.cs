using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FolderFusion.Core;
using Microsoft.Win32;

namespace FolderFusion.Gui;

public partial class MainWindow : Window
{
    private readonly SessionState _state;

    /// <summary>Строка результата: готовое отформатированное имя, чтобы не делать работу со строками на каждый кадр прокрутки.</summary>
    private sealed class ResultRow
    {
        public string Display { get; }
        public string SourceLabel { get; }
        public Color KindColor { get; }

        public ResultRow(string display, string sourceLabel, Color kindColor)
        {
            Display = display;
            SourceLabel = sourceLabel;
            KindColor = kindColor;
        }
    }

    public MainWindow()
    {
        InitializeComponent();
        _state = new SessionState(App.Paths);
        _state.StateChanged += OnStateChanged;
        UpdateThemeButton();
        RefreshView();
    }

    protected override void OnClosed(EventArgs e)
    {
        _state.StateChanged -= OnStateChanged;
        base.OnClosed(e);
    }

    /// <summary>StateChanged может прийти из фонового потока (обход, сохранение) — переключаем в UI-поток.</summary>
    private void OnStateChanged()
    {
        if (Dispatcher.CheckAccess())
        {
            RefreshView();
        }
        else
        {
            Dispatcher.BeginInvoke(new Action(RefreshView));
        }
    }

    private void RefreshView()
    {
        FoldersList.ItemsSource = _state.Folders;
        ManualList.ItemsSource = _state.ManualFiles;
        RenderResultList();

        AppSettings s = _state.Settings;
        ModeText.Text = $"{ModeName(s.Mode)} · пути: {(s.WritePaths ? "да" : "нет")} · содержимое: {(s.WriteContent ? "да" : "нет")} · относительно: {(s.RelativePaths ? "да" : "нет")}" +
                        (_state.LastSessionName is null ? "" : $" · сессия: {_state.LastSessionName}");
    }

    /// <summary>Перестраивает список результата. Если список большой — показывает только первые строки и счётчик «и ещё N».</summary>
    private void RenderResultList()
    {
        List<IncludedFile> included = _state.BuildIncludedFiles();
        string root = _state.RootPathForRelative();
        Color ruleColor = ColorOf("Brush.Rule", Colors.SeaGreen);
        Color manualColor = ColorOf("Brush.Manual", Colors.Peru);

        int ruleCount = included.Count(f => f.Source == InclusionSource.Rule);
        int manualCount = included.Count - ruleCount;

        const int MaxRows = 2000;
        var rows = new List<ResultRow>(Math.Min(included.Count, MaxRows) + 1);
        int shown = 0;
        foreach (IncludedFile file in included)
        {
            if (shown++ >= MaxRows)
            {
                break;
            }

            rows.Add(new ResultRow(
                DisplayPath(file.FullPath, root),
                file.Source == InclusionSource.Manual ? "руками" : "правила",
                file.Source == InclusionSource.Manual ? manualColor : ruleColor));
        }

        ResultList.ItemsSource = rows;
        SummaryText.Text = $"{included.Count} ф.: {ruleCount} по правилам, {manualCount} руками" +
                           (included.Count > MaxRows ? $" · показаны первые {MaxRows}" : "");
    }

    private Color ColorOf(string key, Color fallback)
    {
        return TryFindResource(key) is SolidColorBrush brush ? brush.Color : fallback;
    }

    private static string DisplayPath(string fullPath, string root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return fullPath;
        }

        string rel = Path.GetRelativePath(root, fullPath);
        return rel.StartsWith("..", StringComparison.Ordinal) ? fullPath : rel;
    }

    private static string ModeName(FilterMode mode) => mode switch
    {
        FilterMode.OnlyConsider => "только Consider",
        FilterMode.OnlyIgnore => "только Ignore",
        FilterMode.ConsiderAndIgnore => "Consider + Ignore",
        _ => mode.ToString(),
    };

    // ---------- Тема ----------

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        AppTheme next = ThemeManager.Current == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        ThemeManager.Apply(next);

        AppSettings s = _state.Settings;
        var updated = new AppSettings
        {
            Mode = s.Mode,
            WritePaths = s.WritePaths,
            WriteContent = s.WriteContent,
            RelativePaths = s.RelativePaths,
            UseFullTree = s.UseFullTree,
            IncludeRuleFolders = s.IncludeRuleFolders,
            Theme = next,
        };
        _state.SaveSettingsOnly(updated);
        UpdateThemeButton();
        RenderResultList();
    }

    private void UpdateThemeButton()
    {
        ThemeButton.Content = ThemeManager.Current == AppTheme.Dark ? "Светлая тема" : "Тёмная тема";
    }

    // ---------- Добавление путей ----------

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выберите папку для обхода",
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) == true)
        {
            foreach (string folder in dialog.FolderNames)
            {
                _state.AddFolder(folder);
            }
        }
    }

    private void AddWholeProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Папка проекта" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        string folder = dialog.FolderName;
        string? error = null;
        List<string> files = [];
        Task.Run(() =>
        {
            try
            {
                files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
            }
        }).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (error is not null)
            {
                MessageBox.Show(this, error, "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            foreach (string file in files)
            {
                _state.AddManualFile(file);
            }

            RefreshView();
        })));
    }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите файлы, которые нужно включить в Result.txt",
            Multiselect = true,
            Filter = "Все файлы (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            foreach (string file in dialog.FileNames)
            {
                _state.AddManualFile(file);
            }
        }
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        foreach (string folder in FoldersList.SelectedItems.Cast<string>().ToList())
        {
            _state.RemoveFolder(folder);
        }
    }

    private void ClearFolders_Click(object sender, RoutedEventArgs e)
    {
        foreach (string folder in _state.Folders.ToList())
        {
            _state.RemoveFolder(folder);
        }
    }

    private void RemoveManual_Click(object sender, RoutedEventArgs e)
    {
        foreach (string file in ManualList.SelectedItems.Cast<string>().ToList())
        {
            _state.RemoveManualFile(file);
        }
    }

    private void ClearManual_Click(object sender, RoutedEventArgs e)
    {
        foreach (string file in _state.ManualFiles.ToList())
        {
            _state.RemoveManualFile(file);
        }
    }

    // ---------- Действия ----------

    private void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_state.Folders.Count == 0 && _state.ManualFiles.Count == 0)
        {
            MessageBox.Show(this, "Сначала добавьте папку или файлы.", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var window = new TreeWindow(_state, TreeWindowMode.Rules, "Что включаем")
        {
            Owner = this,
        };
        window.Show(); // не блокирует главное окно
    }

    private void OpenTree_Click(object sender, RoutedEventArgs e)
    {
        if (_state.Folders.Count == 0)
        {
            MessageBox.Show(this, "Сначала добавьте папку.", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var window = new TreeWindow(_state, TreeWindowMode.AllFiles, "Дерево всех файлов")
        {
            Owner = this,
        };
        window.Show(); // обход идёт в фоне, окно не блокирует остальные
    }

    private async void Generate_Click(object sender, RoutedEventArgs e)
    {
        List<IncludedFile> files = _state.BuildIncludedFiles();
        if (files.Count == 0)
        {
            MessageBox.Show(this, "Нечего записывать: в списке 0 файлов.", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        AppSettings settings = _state.Settings;
        var formatter = new PathFormatter(_state.RootPathForRelative(), settings.RelativePaths);
        string resultPath = _state.Paths.ResultPath;

        try
        {
            await Task.Run(() => ResultWriter.Write(resultPath, files, settings, formatter));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Не удалось записать Result.txt:\n{ex.Message}", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        MessageBox.Show(this, $"Готово: {files.Count} файлов записано в\n{resultPath}", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_state) { Owner = this };
        window.Show();
    }

    private void OpenRules_Click(object sender, RoutedEventArgs e)
    {
        var window = new RulesWindow(_state) { Owner = this };
        window.Show();
    }

    private void OpenSessions_Click(object sender, RoutedEventArgs e)
    {
        var window = new SessionsWindow(_state) { Owner = this };
        window.Show();
    }

    private void SaveSession_Click(object sender, RoutedEventArgs e)
    {
        if (_state.Folders.Count == 0 && _state.ManualFiles.Count == 0)
        {
            MessageBox.Show(this, "Сначала добавьте папки или файлы.", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string? name = Prompts.AskText(this, "Сохранить сессию", "Название сессии:", string.IsNullOrWhiteSpace(_state.LastSessionName) ? $"Сессия {DateTime.Now:dd.MM HH:mm}" : _state.LastSessionName!);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        _state.SaveCurrentSession(name.Trim());
        RefreshView();
    }

    private void OpenResult_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_state.Paths.ResultPath))
        {
            MessageBox.Show(this, "Result.txt ещё не создан.", "FolderFusion", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        TextFiles.OpenInNotepad(_state.Paths.ResultPath);
    }
}
