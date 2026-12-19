namespace FolderFusion.Core;

/// <summary>
/// Где лежат общие файлы (settings.json, Consider.txt, Ignore.txt, Result.txt, сессии).
/// Файлы общие для GUI и консольной версии, поэтому папка определяется один раз
/// и больше нигде не угадывается по пути к bin.
/// </summary>
public sealed class SharedPaths
{
    public string Root { get; }

    public SharedPaths(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string SettingsPath => Path.Combine(Root, "settings.json");
    public string ConsiderPath => Path.Combine(Root, "Consider.txt");
    public string IgnorePath => Path.Combine(Root, "Ignore.txt");
    public string ResultPath => Path.Combine(Root, "Result.txt");
    public string SessionsPath => Path.Combine(Root, "sessions.json");

    /// <summary>Ищет папку shared, поднимаясь от папки с exe вверх.</summary>
    public static SharedPaths Discover()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            string candidate = Path.Combine(dir, "shared");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "settings.json")))
            {
                return new SharedPaths(candidate);
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        // Запасной вариант: рядом с exe.
        return new SharedPaths(Path.Combine(AppContext.BaseDirectory, "shared"));
    }
}
