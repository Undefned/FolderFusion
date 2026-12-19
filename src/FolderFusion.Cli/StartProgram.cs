using System.Diagnostics;
using FolderFusion.Core;

namespace FolderFusion;

/// <summary>
/// Консольный интерфейс. Вся логика (настройки, правила, обход, запись результата)
/// находится в FolderFusion.Core и общая с WPF-версией.
/// </summary>
public static class StartProgram
{
    public static void Start()
    {
        SharedPaths paths = SharedPaths.Discover();
        bool isProcessing = true;

        while (isProcessing)
        {
            AppSettings settings = SettingsStore.Load(paths);
            Console.WriteLine();
            Console.WriteLine($"Режим: {settings.Mode} | путь: {YesNo(settings.WritePaths)} | содержимое: {YesNo(settings.WriteContent)} | относительно: {YesNo(settings.RelativePaths)}");
            Console.WriteLine("1. Start work");
            Console.WriteLine("2. Open Settings file");
            Console.WriteLine("3. Open Consider list file");
            Console.WriteLine("4. Open Ignore list file");
            Console.WriteLine("5. Open Result file");
            Console.WriteLine("6. Change Settings");
            Console.WriteLine("7. Exit");

            string? input = Console.ReadLine();
            switch (input)
            {
                case "1":
                    Work.Start(paths);
                    break;
                case "2":
                    OpenFile(paths.SettingsPath);
                    break;
                case "3":
                    OpenFile(paths.ConsiderPath);
                    break;
                case "4":
                    OpenFile(paths.IgnorePath);
                    break;
                case "5":
                    OpenFile(paths.ResultPath);
                    break;
                case "6":
                    ChangeSettings(paths, settings);
                    break;
                case "7":
                    isProcessing = false;
                    break;
                default:
                    Console.WriteLine("Нет такого пункта.");
                    break;
            }
        }
    }

    private static string YesNo(bool v) => v ? "да" : "нет";

    private static void ChangeSettings(SharedPaths paths, AppSettings current)
    {
        bool editing = true;
        while (editing)
        {
            Console.WriteLine();
            Console.WriteLine("=== Настройки ===");
            Console.WriteLine($"1. Режим фильтрации: {current.Mode}");
            Console.WriteLine($"2. Писать пути: {YesNo(current.WritePaths)}");
            Console.WriteLine($"3. Писать содержимое: {YesNo(current.WriteContent)}");
            Console.WriteLine($"4. Пути относительно корня: {YesNo(current.RelativePaths)}");
            Console.WriteLine("5. Сохранить и выйти");
            Console.WriteLine("6. Выйти без сохранения");
            Console.WriteLine("Окно ввода: 1..6");

            string? input = Console.ReadLine();
            switch (input)
            {
                case "1":
                    Console.WriteLine("1. OnlyConsider — только подходящие под Consider");
                    Console.WriteLine("2. OnlyIgnore — все, кроме подходящих под Ignore");
                    Console.WriteLine("3. ConsiderAndIgnore — подходят под Consider и не подходят под Ignore");
                    current.Mode = Console.ReadLine() switch
                    {
                        "1" => FilterMode.OnlyConsider,
                        "2" => FilterMode.OnlyIgnore,
                        "3" => FilterMode.ConsiderAndIgnore,
                        _ => current.Mode,
                    };
                    break;
                case "2":
                    current.WritePaths = !current.WritePaths;
                    break;
                case "3":
                    current.WriteContent = !current.WriteContent;
                    break;
                case "4":
                    current.RelativePaths = !current.RelativePaths;
                    break;
                case "5":
                    SettingsStore.Save(paths, current);
                    Console.WriteLine("Настройки сохранены.");
                    editing = false;
                    break;
                case "6":
                    editing = false;
                    break;
                default:
                    Console.WriteLine("Нет такого пункта.");
                    break;
            }
        }
    }

    public static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Не удалось открыть файл: {ex.Message}");
        }
    }
}
