using System.Text;

namespace FolderFusion.Core;

/// <summary>Тема оформления интерфейса.</summary>
public enum AppTheme
{
    Light,
    Dark,
}

/// <summary>
/// Режим, по которому отбираются файлы при обходе папок.
/// </summary>
public enum FilterMode
{
    OnlyConsider,
    OnlyIgnore,
    ConsiderAndIgnore,
}

/// <summary>
/// Все настройки программы в одном месте (файл shared/settings.json).
/// </summary>
public sealed class AppSettings
{
    /// <summary>Какой режим фильтрации применять.</summary>
    public FilterMode Mode { get; set; } = FilterMode.OnlyConsider;

    /// <summary>Писать путь к файлу в Result.txt.</summary>
    public bool WritePaths { get; set; } = true;

    /// <summary>Писать содержимое файла в Result.txt.</summary>
    public bool WriteContent { get; set; } = true;

    /// <summary>Путь к файлу писать относительно корня сессии, а не абсолютным.</summary>
    public bool RelativePaths { get; set; } = false;

    /// <summary>Окно «что включаем» показывает всё дерево, а не только совпадения правил.</summary>
    public bool UseFullTree { get; set; } = true;

    /// <summary>
    /// Строки без масок из Consider/Ignore.txt, совпавшие с именем папки внутри выбранных папок,
    /// брать целиком (всё содержимое, без проверки файлов по правилам).
    /// </summary>
    public bool IncludeRuleFolders { get; set; } = true;

    /// <summary>Тема интерфейса: светлая или тёмная.</summary>
    public AppTheme Theme { get; set; } = AppTheme.Light;
}
