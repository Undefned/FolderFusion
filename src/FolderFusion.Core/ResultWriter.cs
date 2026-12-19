using System.Text;
using System.Xml.Linq;

namespace FolderFusion.Core;

/// <summary>
/// Сборка содержимого Result.txt.
/// Формат каждого файла (путь и содержимое однозначно разделены):
///
/// ------ FILE PATH ------
/// C:/Users/project/src/main.cs
/// ------ FILE CONTENT ------
/// using System;
/// ...
/// ------ END OF FILE ------
///
/// Если какой-то из блоков отключён настройками (WritePaths / WriteContent),
/// его маркер не пишется. Если отключены оба — в файл пишется только счётчик.
/// </summary>
public static class ResultWriter
{
    public const string PathHeader = "------ FILE PATH ------";
    public const string ContentHeader = "------ FILE CONTENT ------";
    public const string EndMarker = "------ END OF FILE ------";

    /// <summary>Ограничение на один файл, чтобы Result.txt не превращался в гигабайты.</summary>
    public const int MaxFileChars = 2_000_000;

    public static string Build(IEnumerable<IncludedFile> files, AppSettings settings, PathFormatter formatter)
    {
        var sb = new StringBuilder();
        int written = 0;

        foreach (IncludedFile file in files)
        {
            string content = ReadText(file.FullPath, out bool truncated, out bool binary);
            if (binary || !File.Exists(file.FullPath))
            {
                continue;
            }

            if (written > 0)
            {
                sb.AppendLine();
            }

            written++;

            if (settings.WritePaths)
            {
                sb.AppendLine(PathHeader);
                sb.AppendLine(formatter.Format(file.FullPath));
            }

            if (settings.WriteContent)
            {
                sb.AppendLine(ContentHeader);
                if (truncated)
                {
                    sb.AppendLine($"[FolderFusion] Файл обрезан: больше {MaxFileChars} символов.");
                }

                sb.AppendLine(content.TrimEnd('\r', '\n'));
            }

            if (settings.WritePaths || settings.WriteContent)
            {
                sb.AppendLine(EndMarker);
            }
        }

        if (!settings.WritePaths && !settings.WriteContent)
        {
            sb.AppendLine($"Файлов: {written}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Читает файл как текст. Файлы с нулевыми байтами считаются бинарными.
    /// </summary>
    public static string ReadText(string path, out bool truncated, out bool binary)
    {
        truncated = false;
        binary = false;

        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            int probe = Math.Min(bytes.Length, 8192);
            for (int i = 0; i < probe; i++)
            {
                if (bytes[i] == 0)
                {
                    binary = true;
                    return string.Empty;
                }
            }

            var text = Encoding.UTF8.GetString(bytes);
            if (text.Length > MaxFileChars)
            {
                text = text[..MaxFileChars];
                truncated = true;
            }

            return text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"[FolderFusion] Не удалось прочитать файл: {ex.Message}";
        }
    }

    /// <summary>Пишет результат в файл и возвращает путь.</summary>
    public static string Write(string resultPath, IEnumerable<IncludedFile> files, AppSettings settings, PathFormatter formatter)
    {
        string content = Build(files, settings, formatter);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(resultPath))!);
        File.WriteAllText(resultPath, content);
        return resultPath;
    }
}
