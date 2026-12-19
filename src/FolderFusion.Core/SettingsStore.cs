using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FolderFusion.Core;

/// <summary>
/// Чтение и запись settings.json. Сериализация настроек живёт только здесь.
/// </summary>
public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load(SharedPaths paths)
    {
        try
        {
            if (!File.Exists(paths.SettingsPath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(paths.SettingsPath);
            return FromJson(json) ?? new AppSettings();
        }
        catch (JsonException)
        {
            // Битый файл — не роняем программу, работаем на значениях по умолчанию.
            return new AppSettings();
        }
    }

    public static void Save(SharedPaths paths, AppSettings settings)
    {
        Directory.CreateDirectory(paths.Root);
        File.WriteAllText(paths.SettingsPath, ToJson(settings), new UTF8Encoding(false));
    }

    /// <summary>
    /// Разбор JSON настроек. Для старых файлов консольной версии
    /// ({"GetAllDirsAndFiles":"Consider","IsWriteDirecoryName":"true"}) понимает и старый формат.
    /// </summary>
    public static AppSettings? FromJson(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        AppSettings settings = JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();

        // Старый формат: GetAllDirsAndFiles = "Consider" | "Ignore" | "Both".
        if (TryGetProperty(doc.RootElement, "GetAllDirsAndFiles", out JsonElement modeElement) && modeElement.ValueKind == JsonValueKind.String)
        {
            string? oldMode = modeElement.GetString();
            settings.Mode = (oldMode ?? string.Empty).ToLowerInvariant() switch
            {
                "ignore" => FilterMode.OnlyIgnore,
                "both" => FilterMode.ConsiderAndIgnore,
                _ => FilterMode.OnlyConsider,
            };
        }

        // Старый формат: IsWriteDirecoryName = "true" | "false".
        if (TryGetProperty(doc.RootElement, "IsWriteDirecoryName", out JsonElement writeNameElement) && writeNameElement.ValueKind == JsonValueKind.String)
        {
            settings.WritePaths = !string.Equals(writeNameElement.GetString(), "false", StringComparison.OrdinalIgnoreCase);
        }

        return settings;
    }

    public static string ToJson(AppSettings settings)
    {
        return JsonSerializer.Serialize(settings, Options);
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
