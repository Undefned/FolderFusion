using System.Windows;
using FolderFusion.Core;

namespace FolderFusion.Gui;

/// <summary>
/// Переключение тем: подменяет словарь цветов в ресурсах приложения
/// (Themes/Light.xaml и Themes/Dark.xaml, во всех окнах цвета — DynamicResource).
/// </summary>
public static class ThemeManager
{
    private const string LightUri = "Themes/Light.xaml";
    private const string DarkUri = "Themes/Dark.xaml";
    private static bool _initialized;
    private static AppTheme _current = AppTheme.Light;

    public static AppTheme Current => _current;

    public static void Initialize(AppTheme mode)
    {
        _initialized = true;
        Apply(mode);
    }

    public static void Apply(AppTheme mode)
    {
        _current = mode;
        if (!_initialized)
        {
            return;
        }

        Application? app = Application.Current;
        if (app is null)
        {
            return;
        }

        string uri = mode == AppTheme.Dark ? DarkUri : LightUri;
        var newTheme = new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) };

        ResourceDictionary? existing = app.Resources.MergedDictionaries.FirstOrDefault(IsThemeDictionary);
        if (existing is null)
        {
            app.Resources.MergedDictionaries.Insert(0, newTheme);
        }
        else
        {
            int index = app.Resources.MergedDictionaries.IndexOf(existing);
            app.Resources.MergedDictionaries[index] = newTheme;
        }
    }

    private static bool IsThemeDictionary(ResourceDictionary d)
    {
        string? s = d.Source?.OriginalString;
        return s is not null && (s.EndsWith(LightUri, StringComparison.OrdinalIgnoreCase) || s.EndsWith(DarkUri, StringComparison.OrdinalIgnoreCase));
    }
}
