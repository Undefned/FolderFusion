using System.Windows;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public partial class SettingsWindow : Window
{
    private readonly SessionState _state;

    public SettingsWindow(SessionState state)
    {
        InitializeComponent();
        _state = state;
        AppSettings s = state.Settings;

        ModeConsider.IsChecked = s.Mode == FilterMode.OnlyConsider;
        ModeIgnore.IsChecked = s.Mode == FilterMode.OnlyIgnore;
        ModeBoth.IsChecked = s.Mode == FilterMode.ConsiderAndIgnore;

        WritePathsBox.IsChecked = s.WritePaths;
        WriteContentBox.IsChecked = s.WriteContent;
        RelativeBox.IsChecked = s.RelativePaths;
        FullTreeBox.IsChecked = s.UseFullTree;
        RuleFoldersBox.IsChecked = s.IncludeRuleFolders;

        ThemeLight.IsChecked = ThemeManager.Current == AppTheme.Light;
        ThemeDark.IsChecked = ThemeManager.Current == AppTheme.Dark;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = new AppSettings
        {
            Mode = ModeBoth.IsChecked == true ? FilterMode.ConsiderAndIgnore : ModeIgnore.IsChecked == true ? FilterMode.OnlyIgnore : FilterMode.OnlyConsider,
            WritePaths = WritePathsBox.IsChecked == true,
            WriteContent = WriteContentBox.IsChecked == true,
            RelativePaths = RelativeBox.IsChecked == true,
            UseFullTree = FullTreeBox.IsChecked == true,
            IncludeRuleFolders = RuleFoldersBox.IsChecked == true,
            Theme = ThemeDark.IsChecked == true ? AppTheme.Dark : AppTheme.Light,
        };

        if (!s.WritePaths && !s.WriteContent)
        {
            MessageBoxResult answer = MessageBox.Show(this, "Не выбрано ни пути, ни содержимое: в Result.txt попадёт только число файлов. Сохранить?", "Настройки", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _state.SaveSettings(s);
        ThemeManager.Apply(s.Theme);
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OpenSettingsFile_Click(object sender, RoutedEventArgs e)
    {
        if (System.IO.File.Exists(_state.Paths.SettingsPath))
        {
            TextFiles.OpenInNotepad(_state.Paths.SettingsPath);
        }
    }
}
