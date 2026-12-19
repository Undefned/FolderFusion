namespace FolderFusion.Core;

public enum InclusionSource
{
    Rule,
    Manual,
}

/// <summary>Файл, который попадёт в Result.txt.</summary>
public sealed class IncludedFile
{
    public string FullPath { get; }
    public InclusionSource Source { get; }

    public IncludedFile(string fullPath, InclusionSource source)
    {
        FullPath = fullPath;
        Source = source;
    }
}

/// <summary>Папка с правилами: откуда сканировать и какие правила к ней применять.</summary>
public sealed class ScanFolder
{
    public string Path { get; }
    public bool UseRules { get; }

    public ScanFolder(string path, bool useRules = true)
    {
        Path = path;
        UseRules = useRules;
    }
}

public sealed class ScanOptions
{
    public FilterMode Mode { get; set; } = FilterMode.OnlyConsider;
    public IReadOnlyList<ScanFolder> Folders { get; set; } = [];
    /// <summary>Файлы, выбранные руками, всегда попадают в результат.</summary>
    public IReadOnlyList<string> ManualFiles { get; set; } = [];
    /// <summary>Сколько потоков использовать (1 — без параллельности).</summary>
    public int MaxParallelism { get; set; } = Math.Max(1, Environment.ProcessorCount);
}

/// <summary>Узел дерева: папка или файл.</summary>
public sealed class TreeNode
{
    public string FullPath { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public bool IsIncluded { get; }
    public string? Reason { get; }
    /// <summary>Папка из списка закрытых: внутрь не заходим.</summary>
    public bool IsBlocked { get; }
    public List<TreeNode> Children { get; } = [];

    public TreeNode(string fullPath, bool isDirectory, bool isIncluded, string? reason, bool isBlocked = false)
    {
        FullPath = fullPath;
        Name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        IsDirectory = isDirectory;
        IsIncluded = isIncluded;
        Reason = reason;
        IsBlocked = isBlocked;
    }
}

public sealed class ScanResult
{
    public List<TreeNode> Roots { get; } = [];
    public List<IncludedFile> Files { get; } = [];
    public List<string> LockedDirectories { get; } = [];
}

/// <summary>Служебные папки проекта на верхнем уровне: закрыты всегда, даже при пустых списках правил.</summary>
public static class ServiceDirs
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", ".git" };

    public static bool IsService(string name) => Names.Contains(name);
}

/// <summary>
/// Обход папок по правилам. Вложенные папки обходятся параллельно (async + Task.WhenAll,
/// без блокирующих ожиданий), результаты собираются под замком, обход можно отменить через CancellationToken.
///
/// Модель:
///  - папка с именем из Ignore не показывается в дереве и не обходится (закрыта);
///  - скрытые папки и файлы (.git, .vs, .gitignore, .idea…) при активных правилах не показываются и не обходятся;
///  - файл включается по режиму:
///       OnlyConsider        — подходит под Consider (пустой Consider — все);
///       OnlyIgnore          — не подходит под Ignore;
///       ConsiderAndIgnore   — подходит под Consider (пустой — все) и не подходит под Ignore.
/// </summary>
public static class Scanner
{
    public static ScanResult Scan(ScanOptions options, RuleSet rules, bool fullTree, CancellationToken cancellationToken = default)
    {
        var context = new ScanContext(options, rules, fullTree, cancellationToken);
        var rootTasks = new List<Task>();

        foreach (ScanFolder folder in options.Folders)
        {
            string root = Path.GetFullPath(folder.Path);

            // Дубликаты папок (например, C:\proj и C:\proj\) не обходим дважды.
            if (!context.SeenRoots.Add(Normalize(root)) || !Directory.Exists(root))
            {
                continue;
            }

            rootTasks.Add(ScanRootAsync(root, folder.UseRules, context));
        }

        Task.WhenAll(rootTasks).GetAwaiter().GetResult();

        foreach (string file in options.ManualFiles)
        {
            string full = Path.GetFullPath(file);
            if (File.Exists(full))
            {
                context.AddManualFile(full);
            }
        }

        return context.ToResult();
    }

    private static async Task ScanRootAsync(string root, bool useRules, ScanContext ctx)
    {
        TreeNode node = await WalkAsync(root, useRules, ctx).ConfigureAwait(false);
        ctx.AddRoot(node);
    }

    /// <summary>
    /// Асинхронный обход папки: вложенные папки запускаются параллельно через Task.WhenAll.
    /// Никаких блокирующих Wait — потоки пула не простаивают, поэтому холодный пул не тормозит обход.
    /// </summary>
    private static async Task<TreeNode> WalkAsync(string dir, bool useRules, ScanContext ctx)
    {
        ctx.Token.ThrowIfCancellationRequested();

        string? accessError = null;
        List<string> rawDirs = [];
        List<string> rawFiles = [];
        try
        {
            rawDirs = Directory.EnumerateDirectories(dir).ToList();
            rawFiles = Directory.EnumerateFiles(dir).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            accessError = "нет доступа: " + ex.Message;
        }

        var node = new TreeNode(dir, isDirectory: true, isIncluded: accessError is null, reason: accessError);

        // 1. Файлы текущей папки.
        foreach (string file in rawFiles.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(file))
            {
                continue;
            }

            string name = Path.GetFileName(file);
            if (useRules && (RuleSet.IsHiddenName(name) || ctx.Rules.IsIgnoredName(name)))
            {
                // Имя из Ignore (или скрытое вроде .gitignore/.git) — не показываем и не берём, в любом режиме.
                continue;
            }

            bool included = !useRules || ctx.Rules.IsFileIncluded(name, ctx.Options.Mode);
            string? reason = useRules ? ctx.Rules.ExcludedReason(name, ctx.Options.Mode) : null;

            if (included)
            {
                ctx.AddRuleFile(file);
            }

            if (ctx.FullTree || included)
            {
                node.Children.Add(new TreeNode(file, isDirectory: false, isIncluded: included, reason: reason));
            }
        }

        // 2. Вложенные папки — параллельно, каждая в своём потоке.
        List<string> candidates = rawDirs
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Where(Directory.Exists)
            .ToList();

        var childNodes = new TreeNode?[candidates.Count];
        var childTasks = new List<(int Index, Task<TreeNode> Task)>(candidates.Count);

        for (int i = 0; i < candidates.Count; i++)
        {
            int index = i;
            string sub = candidates[index];
            string name = Path.GetFileName(sub);

            bool defaultService = ctx.IsRootLevel(dir) && ServiceDirs.IsService(name);
            if (useRules && (RuleSet.IsHiddenName(name) || ctx.Rules.IsIgnoredName(name) || defaultService))
            {
                // Папка из Ignore (или скрытая вроде .git/.vs/.idea) — в дерево не попадает, внутрь не идём.
                ctx.AddLocked(sub);
                continue;
            }

            if (TryResolveLink(sub) is not null)
            {
                // Симлинк не обходим, чтобы не зациклиться, и в дерево не показываем.
                continue;
            }

            childTasks.Add((index, WalkAsync(sub, useRules, ctx)));
        }

        foreach ((int index, Task<TreeNode> task) in childTasks)
        {
            TreeNode child = await task.ConfigureAwait(false);
            if (ctx.FullTree || HasIncluded(child))
            {
                childNodes[index] = child;
            }
        }

        foreach (TreeNode? child in childNodes)
        {
            if (child is not null)
            {
                node.Children.Add(child);
            }
        }

        return node;
    }

    private static bool HasIncluded(TreeNode node)
    {
        if (!node.IsDirectory)
        {
            return node.IsIncluded;
        }

        return node.Children.Any(HasIncluded);
    }

    private static string Normalize(string path)
    {
        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();
    }

    private static string? TryResolveLink(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return info.LinkTarget ?? "(reparse point)";
            }

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Не смогли прочитать атрибуты (например, нет доступа) — считаем папку ссылкой и не обходим,
            // чтобы одна проблемная папка не срывала весь обход.
            return "(не удалось проверить: " + ex.Message + ")";
        }
    }

    /// <summary>Общее состояние параллельного обхода: потоки складывают результаты под замком.</summary>
    private sealed class ScanContext
    {
        public ScanOptions Options { get; }
        public RuleSet Rules { get; }
        public bool FullTree { get; }
        public CancellationToken Token { get; }

        public HashSet<string> SeenRoots { get; } = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _rootDirs = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _seenFiles = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<IncludedFile> _ruleFiles = [];
        private readonly List<IncludedFile> _manualFiles = [];
        private readonly List<TreeNode> _roots = [];
        private readonly List<string> _locked = [];
        private readonly object _gate = new();

        public ScanContext(ScanOptions options, RuleSet rules, bool fullTree, CancellationToken token)
        {
            Options = options;
            Rules = rules;
            FullTree = fullTree;
            Token = token;
            foreach (ScanFolder folder in options.Folders)
            {
                _rootDirs.Add(Normalize(Path.GetFullPath(folder.Path)));
            }
        }

        /// <summary>Папка лежит внутри одного из выбранных корней (не глубже 2 уровней).</summary>
        public bool IsRootLevel(string dir)
        {
            string full = Normalize(Path.GetFullPath(dir));
            string sep = Path.DirectorySeparatorChar.ToString();
            string altSep = Path.AltDirectorySeparatorChar.ToString();
            foreach (string root in _rootDirs)
            {
                if (full == root)
                {
                    return true;
                }

                if (!full.StartsWith(root, StringComparison.Ordinal))
                {
                    continue;
                }

                string rest = full[root.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (rest.Length == 0)
                {
                    return true;
                }

                int depth = rest.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Length;
                if (depth == 1)
                {
                    return true;
                }
            }

            return false;
        }

        public void AddRoot(TreeNode node)
        {
            lock (_gate)
            {
                _roots.Add(node);
            }
        }

        public void AddLocked(string dir)
        {
            lock (_gate)
            {
                _locked.Add(dir);
            }
        }

        public void AddRuleFile(string fullPath)
        {
            string key = Normalize(fullPath);
            lock (_gate)
            {
                if (_seenFiles.Add(key))
                {
                    _ruleFiles.Add(new IncludedFile(fullPath, InclusionSource.Rule));
                }
            }
        }

        public void AddManualFile(string fullPath)
        {
            string key = Normalize(fullPath);
            lock (_gate)
            {
                if (_seenFiles.Add(key))
                {
                    _manualFiles.Add(new IncludedFile(fullPath, InclusionSource.Manual));
                }
            }
        }

        public ScanResult ToResult()
        {
            var result = new ScanResult();
            result.Roots.AddRange(_roots);
            result.Files.AddRange(_ruleFiles);
            result.Files.AddRange(_manualFiles);
            result.LockedDirectories.AddRange(_locked);
            return result;
        }
    }
}
