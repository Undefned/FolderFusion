using System.Xml.Linq;

namespace FolderFusion.Core;

/// <summary>
/// Отображение абсолютного пути на путь относительно корня сессии.
/// </summary>
public sealed class PathFormatter
{
    private readonly string? _root;

    public PathFormatter(string? root, bool relative)
    {
        _root = relative && !string.IsNullOrEmpty(root) ? Path.GetFullPath(root) : null;
    }

    public string Format(string absolutePath)
    {
        if (_root is null)
        {
            return absolutePath;
        }

        string rel = Path.GetRelativePath(_root, absolutePath);
        if (rel.StartsWith("..", StringComparison.Ordinal))
        {
            return absolutePath;
        }

        return rel.Replace('\\', '/');
    }
}
