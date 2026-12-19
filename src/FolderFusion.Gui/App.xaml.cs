using System.Windows;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public partial class App : Application
{
    public static SharedPaths Paths { get; private set; } = SharedPaths.Discover();

    protected override void OnStartup(StartupEventArgs e)
    {
        Paths = SharedPaths.Discover();
        ThemeManager.Initialize(LoadInitialTheme());
        base.OnStartup(e);
    }

    /// <summary>Тему читаем из settings.json ещё до создания окон.</summary>
    private static AppTheme LoadInitialTheme()
    {
        try
        {
            return SettingsStore.Load(Paths).Theme;
        }
        catch
        {
            return AppTheme.Light;
        }
    }
}
