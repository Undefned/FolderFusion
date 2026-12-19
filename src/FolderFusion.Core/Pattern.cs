namespace FolderFusion.Core;

/// <summary>Одно правило из Consider.txt / Ignore.txt.</summary>
public enum PatternKind
{
    /// <summary>Расширение: «.js», «*.js» — маска «*.js».</summary>
    Extension,
    /// <summary>Маска по имени файла: «*config.json», «app-?.cs».</summary>
    Wildcard,
    /// <summary>Точное имя файла или папки: «README.md», «bin», «.gitignore».</summary>
    ExactName,
}

/// <summary>
/// Одно правило из Consider.txt / Ignore.txt (регистр не важен, кроме отображения):
///   .js        — расширение файла (маска *.js);
///   *.config   — маска по имени файла (? и *);
///   bin / node_modules / README.md — точное имя папки или файла.
/// Строки, начинающиеся с // или #, — комментарии.
/// </summary>
public sealed class Pattern
{
    public string Text { get; }
    public PatternKind Kind { get; }

    /// <summary>Точное имя похоже на имя файла с расширением («README.md», «appsettings.json») — скорее файл, не папка.</summary>
    public bool HasExtensionLook => Kind == PatternKind.ExactName && Text.LastIndexOf('.') > 0;

    private readonly string _lower;

    public Pattern(string text)
    {
        Text = text.Trim();
        _lower = Text.ToLowerInvariant();

        if (Text.StartsWith("*.") && Text.Length > 2 && Text.IndexOfAny(['*', '?'], 2) < 0)
        {
            Kind = PatternKind.Extension;
            _lower = _lower[2..];
        }
        else if (Text.StartsWith('.') && Text.Length > 1 && IsExtensionText(Text.AsSpan(1)))
        {
            // «.js» — расширение: только буквы/цифры и без точек.
            // «.gitignore», «.sln» — имена файлов, «.git-ignore» — имя папки.
            Kind = PatternKind.Extension;
            _lower = _lower[1..];
        }
        else if (Text.IndexOfAny(['*', '?']) >= 0)
        {
            Kind = PatternKind.Wildcard;
        }
        else
        {
            Kind = PatternKind.ExactName;
        }
    }

    public bool MatchesFile(string fileName)
    {
        return Kind switch
        {
            PatternKind.Extension => string.Equals(Path.GetExtension(fileName).ToLowerInvariant(), "." + _lower, StringComparison.Ordinal),
            PatternKind.Wildcard => Wildcard.IsMatch(fileName.ToLowerInvariant(), _lower),
            _ => string.Equals(fileName, Text, StringComparison.OrdinalIgnoreCase),
        };
    }

    public bool MatchesDirectory(string dirName)
    {
        return Kind switch
        {
            PatternKind.Extension => false,
            PatternKind.Wildcard => Wildcard.IsMatch(dirName.ToLowerInvariant(), _lower),
            _ => string.Equals(dirName, Text, StringComparison.OrdinalIgnoreCase),
        };
    }

    public static bool IsComment(string line)
    {
        string t = line.TrimStart();
        return t.StartsWith("//") || t.StartsWith('#');
    }

    /// <summary>Похоже ли на расширение: «js», «ts», «csproj», «hpp» — буквы и цифры без точек и дефисов.</summary>
    private static bool IsExtensionText(ReadOnlySpan<char> ext)
    {
        foreach (char c in ext)
        {
            if (!char.IsLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static class Wildcard
    {
        public static bool IsMatch(string text, string pattern)
        {
            int t = 0, p = 0, star = -1, match = 0;
            while (t < text.Length)
            {
                if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == text[t]))
                {
                    t++;
                    p++;
                }
                else if (p < pattern.Length && pattern[p] == '*')
                {
                    star = p++;
                    match = t;
                }
                else if (star != -1)
                {
                    p = star + 1;
                    t = ++match;
                }
                else
                {
                    return false;
                }
            }

            while (p < pattern.Length && pattern[p] == '*')
            {
                p++;
            }

            return p == pattern.Length;
        }
    }
}
