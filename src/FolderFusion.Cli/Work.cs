using FolderFusion.Core;

namespace FolderFusion;

/// <summary>Консольный запуск обхода: одна папка, настройки из settings.json, результат в Result.txt.</summary>
public static class Work
{
    public static void Start(SharedPaths paths)
    {
        AppSettings settings = SettingsStore.Load(paths);
        RuleSet rules = RuleSet.Load(paths.ConsiderPath, paths.IgnorePath);

        Console.WriteLine("Путь к папке, которую нужно обойти:");
        string? dir = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            Console.WriteLine("Папка не найдена.");
            return;
        }

        var scan = Scanner.Scan(
            new ScanOptions
            {
                Mode = settings.Mode,
                Folders = [new ScanFolder(dir)],
            },
            rules,
            fullTree: false);

        var formatter = new PathFormatter(dir, settings.RelativePaths);
        ResultWriter.Write(paths.ResultPath, scan.Files, settings, formatter);

        Console.WriteLine($"Файлов в результате: {scan.Files.Count}");
        foreach (IncludedFile file in scan.Files)
        {
            Console.WriteLine(file.FullPath);
        }

        Console.WriteLine($"Результат: {paths.ResultPath}");
    }
}
