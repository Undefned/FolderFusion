namespace FolderFusion.Core;

/// <summary>
/// Прочитанные и разобранные списки Consider.txt и Ignore.txt.
/// </summary>
public sealed class RuleSet
{
    public IReadOnlyList<Pattern> Consider { get; }
    public IReadOnlyList<Pattern> Ignore { get; }

    public RuleSet(IEnumerable<string> considerLines, IEnumerable<string> ignoreLines)
    {
        Consider = ParseLines(considerLines);
        Ignore = ParseLines(ignoreLines);
    }

    public static RuleSet Load(string considerPath, string ignorePath)
    {
        IEnumerable<string> consider = File.Exists(considerPath) ? File.ReadAllLines(considerPath) : [];
        IEnumerable<string> ignore = File.Exists(ignorePath) ? File.ReadAllLines(ignorePath) : [];
        return new RuleSet(consider, ignore);
    }

    private static IReadOnlyList<Pattern> ParseLines(IEnumerable<string> lines)
    {
        var result = new List<Pattern>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || Pattern.IsComment(line))
            {
                continue;
            }

            if (seen.Add(line))
            {
                result.Add(new Pattern(line));
            }
        }

        return result;
    }

    public static bool AnyMatchesFile(IReadOnlyList<Pattern> patterns, string fileName)
    {
        foreach (Pattern p in patterns)
        {
            if (p.MatchesFile(fileName))
            {
                return true;
            }
        }

        return false;
    }

    public static bool AnyMatchesDirectory(IReadOnlyList<Pattern> patterns, string dirName)
    {
        foreach (Pattern p in patterns)
        {
            if (p.MatchesDirectory(dirName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Можно ли заходить в папку с данным именем.
    /// Папка с именем из Ignore — закрыта (даже если она же указана в Consider).
    /// </summary>
    public bool CanEnterDirectory(string dirName)
    {
        return !AnyMatchesDirectory(Ignore, dirName);
    }

    /// <summary>
    /// Скрытое имя (начинается с точки и это не «.»/«..»): .git, .vs, .gitignore, .idea и т.п.
    /// </summary>
    public static bool IsHiddenName(string name)
    {
        return name.Length > 1 && name[0] == '.' && name != "..";
    }

    /// <summary>
    /// Имя из Ignore (файл или папка): такие папки не показываются и не обходятся, а файлы не берутся.
    /// </summary>
    public bool IsIgnoredName(string name)
    {
        return AnyMatchesDirectory(Ignore, name) || AnyMatchesFile(Ignore, name);
    }

    /// <summary>Файл подходит под Ignore (по имени или расширению).</summary>
    public bool IsIgnoredFile(string fileName)
    {
        return AnyMatchesFile(Ignore, fileName);
    }

    /// <summary>
    /// Нужно ли брать файл по текущему режиму.
    /// Пустой Consider означает «все файлы» (режим OnlyConsider с пустым списком = взять всё).
    /// </summary>
    public bool IsFileIncluded(string fileName, FilterMode mode)
    {
        bool ignored = AnyMatchesFile(Ignore, fileName);
        bool considered = Consider.Count == 0 || AnyMatchesFile(Consider, fileName);
        return mode switch
        {
            FilterMode.OnlyConsider => considered,
            FilterMode.OnlyIgnore => !ignored,
            FilterMode.ConsiderAndIgnore => considered && !ignored,
            _ => false,
        };
    }

    /// <summary>
    /// Причина, по которой файл НЕ взят (null — взят).
    /// </summary>
    public string? ExcludedReason(string fileName, FilterMode mode)
    {
        if (IsFileIncluded(fileName, mode))
        {
            return null;
        }

        return mode switch
        {
            FilterMode.OnlyConsider => "не подходит под Consider",
            FilterMode.OnlyIgnore => "подходит под Ignore",
            FilterMode.ConsiderAndIgnore => AnyMatchesFile(Ignore, fileName)
                ? "подходит под Ignore"
                : "не подходит под Consider",
            _ => "неизвестный режим",
        };
    }
}
