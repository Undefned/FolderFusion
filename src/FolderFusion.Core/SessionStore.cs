using System.Text.Json;

namespace FolderFusion.Core;

/// <summary>Одна сохранённая сессия: папки, ручные файлы и настройки на момент запуска.</summary>
public sealed class SessionEntry
{
    public string Name { get; set; } = string.Empty;
    public DateTime SavedAt { get; set; } = DateTime.Now;
    public List<string> Folders { get; set; } = [];
    public List<string> ManualFiles { get; set; } = [];
    public AppSettings Settings { get; set; } = new();
}

public sealed class SessionStore
{
    public const int MaxSessions = 10;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly SharedPaths _paths;

    public SessionStore(SharedPaths paths)
    {
        _paths = paths;
    }

    public List<SessionEntry> LoadAll()
    {
        try
        {
            if (!File.Exists(_paths.SessionsPath))
            {
                return [];
            }

            string json = File.ReadAllText(_paths.SessionsPath);
            return JsonSerializer.Deserialize<List<SessionEntry>>(json, Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Сохранение списка сессий как есть (для удаления из окна сессий).</summary>
    public void SaveAll(IEnumerable<SessionEntry> sessions)
    {
        Directory.CreateDirectory(_paths.Root);
        File.WriteAllText(_paths.SessionsPath, ToJson(sessions), new System.Text.UTF8Encoding(false));
    }

    public static string ToJson(IEnumerable<SessionEntry> sessions)
    {
        return JsonSerializer.Serialize(sessions, Options);
    }

    /// <summary>
    /// Сохраняет сессию и оставляет только MaxSessions последних.
    /// </summary>
    public List<SessionEntry> Save(SessionEntry entry)
    {
        List<SessionEntry> all = LoadAll();
        all.RemoveAll(s => string.Equals(s.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
        all.Add(entry);
        all = all.OrderByDescending(s => s.SavedAt).Take(MaxSessions).ToList();

        Directory.CreateDirectory(_paths.Root);
        File.WriteAllText(_paths.SessionsPath, JsonSerializer.Serialize(all, Options));
        return all;
    }
}
