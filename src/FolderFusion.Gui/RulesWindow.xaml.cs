using System.IO;
using System.Windows;
using System.Windows.Threading;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public partial class RulesWindow : Window
{
    private readonly SessionState _state;
    private readonly DispatcherTimer _timer;

    private DateTime _considerWrite;
    private DateTime _ignoreWrite;

    public RulesWindow(SessionState state)
    {
        InitializeComponent();
        _state = state;
        RefreshInfo();
        _considerWrite = LastWrite(_state.Paths.ConsiderPath);
        _ignoreWrite = LastWrite(_state.Paths.IgnorePath);

        // Пока окно открыто — следим за файлами правил (их правят в Блокноте)
        // и сразу применяем изменения в главном окне, без кнопки «Применить».
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _timer.Tick += (_, _) => CheckFilesChanged();
        Closed += (_, _) => _timer.Stop();
        Loaded += (_, _) => _timer.Start();
    }

    private static DateTime LastWrite(string path)
    {
        try
        {
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
        }
        catch (IOException)
        {
            return DateTime.MinValue;
        }
    }

    private void CheckFilesChanged()
    {
        DateTime consider = LastWrite(_state.Paths.ConsiderPath);
        DateTime ignore = LastWrite(_state.Paths.IgnorePath);
        if (consider == _considerWrite && ignore == _ignoreWrite)
        {
            return;
        }

        _considerWrite = consider;
        _ignoreWrite = ignore;
        RefreshInfo();
        _state.ReloadSettings();
    }

    private void RefreshInfo()
    {
        RuleSet rules = RuleSet.Load(_state.Paths.ConsiderPath, _state.Paths.IgnorePath);
        ConsiderInfo.Text = $"Правил: {rules.Consider.Count}\n{_state.Paths.ConsiderPath}";
        IgnoreInfo.Text = $"Правил: {rules.Ignore.Count}\n{_state.Paths.IgnorePath}";
        ModeInfo.Text = _state.Settings.Mode switch
        {
            FilterMode.OnlyConsider => "Сейчас активно: только Consider",
            FilterMode.OnlyIgnore => "Сейчас активно: только Ignore",
            FilterMode.ConsiderAndIgnore => "Сейчас активно: Consider + Ignore",
            _ => string.Empty,
        };
    }

    private void OpenConsider_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_state.Paths.ConsiderPath))
        {
            File.WriteAllText(_state.Paths.ConsiderPath, "");
        }

        TextFiles.OpenInNotepad(_state.Paths.ConsiderPath);
    }

    private void OpenIgnore_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_state.Paths.IgnorePath))
        {
            File.WriteAllText(_state.Paths.IgnorePath, "");
        }

        TextFiles.OpenInNotepad(_state.Paths.IgnorePath);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        _state.ReloadSettings();
        Close();
    }
}
