using FolderFusion.Core;

namespace FolderFusion.Core.Tests;

/// <summary>
/// Простой прогон проверок без внешних пакетов (нет доступа к NuGet:
/// MSTest/xUnit не скачиваются). Запуск: dotnet run --project tests/FolderFusion.Core.Tests
/// Ненулевой код возврата — есть упавшие проверки.
/// </summary>
public static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = [];

    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "ff_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            BuildTree(root);
            TestPatterns();
            TestModes(root);
            TestLockedDirs(root);
            TestFullTree(root);
            TestManualAndDuplicates(root);
            TestParallelScan(root);
            TestResultFormat(root);
            TestSettingsRoundTrip(root);
            TestSessions(root);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }

        foreach (string f in Failures)
        {
            Console.WriteLine("FAIL: " + f);
        }

        Console.WriteLine($"Пройдено: {_passed}, провалено: {Failures.Count}");
        return Failures.Count == 0 ? 0 : 1;
    }

    // ---------- инфраструктура ----------

    private static void Check(string name, bool condition)
    {
        if (condition)
        {
            _passed++;
        }
        else
        {
            Failures.Add(name);
        }
    }

    private static void Eq<T>(string name, T expected, T actual)
    {
        bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
        if (!ok)
        {
            Failures.Add($"{name}: ожидалось [{expected}], получено [{actual}]");
        }
        else
        {
            _passed++;
        }
    }

    private static void Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    // ---------- данные ----------

    private static void BuildTree(string root)
    {
        Touch(Path.Combine(root, "src", "main.cs"), "class Program {}");
        Touch(Path.Combine(root, "src", "app.js"), "console.log(1)");
        Touch(Path.Combine(root, "src", "data.json"), "{}");
        Touch(Path.Combine(root, "src", "notes.txt"), "hello");
        Touch(Path.Combine(root, "bin", "Debug", "hidden.cs"), "class Bin {}");
        Touch(Path.Combine(root, "obj", "hidden.cs"), "class Obj {}");
        // Windows не входит в скрытые папки, если сам путь лежит внутри .git,
        // поэтому вместо .git в тесте похожая скрытая папка .git-hooks (её закрывает правило .git*).
        Touch(Path.Combine(root, ".git-hooks", "config"), "[core]");
        Touch(Path.Combine(root, "README.md"), "# readme");
        Touch(Path.Combine(root, ".gitignore"), "bin\nobj");
        Touch(Path.Combine(root, "src", "secret.log"), "log line");
        Touch(Path.Combine(root, "src", "binary.cs"), "a\0b");
        Touch(Path.Combine(root, "src", "bin", "Debug", "z.cs"), "class Z {}");
        Touch(Path.Combine(root, "repo", "src", "a.cs"), "class A {}");
        Touch(Path.Combine(root, "repo", "node_modules", "pkg", "index.js"), "module.exports = 1");
        Touch(Path.Combine(root, "repo", "page.js"), "console.log(1)");
    }

    private static RuleSet BaseRules() => new(
        considerLines: new[] { ".cs", ".js", ".json", "README.md", "*.config" },
        ignoreLines: new[] { "bin", "obj", ".git", ".git*", ".gitignore", ".sln", "*.log", "node_modules" });

    // ---------- тесты ----------

    private static void TestPatterns()
    {
        var p = new Pattern(".js");
        Check("ext .js matches a.js", p.MatchesFile("a.js"));
        Check("ext .js not matches a.jsx", !p.MatchesFile("a.jsx"));
        Check("ext .js is not directory", !p.MatchesDirectory("js"));

        var star = new Pattern("*.tmp");
        Check("wildcard *.tmp matches x.tmp", star.MatchesFile("x.tmp"));
        Check("wildcard *.tmp not matches x.tmpx", !star.MatchesFile("x.tmpx"));

        var exact = new Pattern("bin");
        Check("exact bin matches dir", exact.MatchesDirectory("BIN"));
        Check("exact bin not matches file", !exact.MatchesFile("bin.txt"));
        Check("exact .gitignore matches file", new Pattern(".gitignore").MatchesFile(".gitignore"));
        Check("exact .sln matches file", new Pattern(".sln").MatchesFile("x.sln"));

        var q = new Pattern("app-?.cs");
        Check("? wildcard", q.MatchesFile("app-1.cs") && !q.MatchesFile("app-12.cs"));

        Check("comment //", Pattern.IsComment("  // x"));
        Check("comment #", Pattern.IsComment("# x"));
    }

    private static List<string> Names(ScanResult r) => r.Files.Select(f => Path.GetFileName(f.FullPath)).ToList();

    private static void TestModes(string root)
    {
        RuleSet rules = BaseRules();

        ScanResult consider = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)] }, rules, fullTree: false);
        List<string> c = Names(consider);
        Check("OnlyConsider: main.cs", c.Contains("main.cs"));
        Check("OnlyConsider: app.js", c.Contains("app.js"));
        Check("OnlyConsider: data.json", c.Contains("data.json"));
        Check("OnlyConsider: README.md", c.Contains("README.md"));
        Check("OnlyConsider: no notes.txt", !c.Contains("notes.txt"));
        Check("OnlyConsider: no .gitignore", !c.Contains(".gitignore"));
        Check("OnlyConsider: no bin", !c.Contains("hidden.cs"));

        ScanResult ignore = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyIgnore, Folders = [new ScanFolder(root)] }, rules, fullTree: false);
        List<string> i = Names(ignore);
        Check("OnlyIgnore: main.cs", i.Contains("main.cs"));
        Check("OnlyIgnore: notes.txt", i.Contains("notes.txt"));
        Check("OnlyIgnore: README.md", i.Contains("README.md"));
        Check("OnlyIgnore: no secret.log", !i.Contains("secret.log"));
        Check("OnlyIgnore: no .gitignore", !i.Contains(".gitignore"));
        Check("OnlyIgnore: no bin", !i.Contains("hidden.cs"));

        ScanResult both = Scanner.Scan(new ScanOptions { Mode = FilterMode.ConsiderAndIgnore, Folders = [new ScanFolder(root)] }, rules, fullTree: false);
        List<string> b = Names(both);
        Check("Both: main.cs", b.Contains("main.cs"));
        Check("Both: no notes.txt (не в Consider)", !b.Contains("notes.txt"));
        Check("Both: no secret.log (в Ignore)", !b.Contains("secret.log"));
        Check("Both: no bin", !b.Contains("hidden.cs"));
        Check("Both: no .gitignore", !b.Contains(".gitignore"));
        Check("Both: README.md passes Consider as exact name", b.Contains("README.md"));

        // Пустой Consider — берём всё, что не в Ignore.
        RuleSet emptyConsider = new([], new[] { "bin", "*.log" });
        ScanResult empty = Scanner.Scan(new ScanOptions { Mode = FilterMode.ConsiderAndIgnore, Folders = [new ScanFolder(root)] }, emptyConsider, fullTree: false);
        Check("empty Consider + Both: notes.txt taken", Names(empty).Contains("notes.txt"));
        Check("empty Consider + Both: README.md taken", Names(empty).Contains("README.md"));
        Check("empty Consider + Both: secret.log ignored", !Names(empty).Contains("secret.log"));
        Check("empty Consider + Both: top-level bin ignored", !Names(empty).Contains("z.cs"));

        ScanResult emptyOnly = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)] }, new RuleSet([], []), fullTree: false);
        Check("empty Consider + OnlyConsider: notes.txt taken", Names(emptyOnly).Contains("notes.txt"));
        Check("empty Consider + OnlyConsider: .gitignore hidden", !Names(emptyOnly).Contains(".gitignore"));
        Check("empty Consider + OnlyConsider: top-level bin still hidden", !Names(emptyOnly).Contains("hidden.cs") && !Names(emptyOnly).Contains("z.cs"));
        // При пустом Ignore bin уже не игнорируется (пустые списки = брать всё).
        // bin/obj на верхнем уровне — служебные каталоги проекта, они закрыты всегда, независимо от списков.
        List<string> binFiles = emptyOnly.Files.Select(f => f.FullPath).Where(p => p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")).ToList();
        Check("empty Ignore: top-level bin/obj closed anyway", binFiles.Count == 0);
        Check("empty: top-level bin path check", !emptyOnly.Files.Any(f => f.FullPath.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}Debug{Path.DirectorySeparatorChar}hidden.cs")));

        // Файл/папка из Ignore не появляются в дереве и в результате ни в одном режиме.
        foreach (FilterMode mode in new[] { FilterMode.OnlyConsider, FilterMode.OnlyIgnore, FilterMode.ConsiderAndIgnore })
        {
            ScanResult r = Scanner.Scan(new ScanOptions { Mode = mode, Folders = [new ScanFolder(root)] }, rules, fullTree: true);
            List<TreeNode> nodes = Flatten(r.Roots);
            Check($"mode {mode}: secret.log нигде", nodes.All(n => n.Name != "secret.log") && !Names(r).Contains("secret.log"));
            Check($"mode {mode}: bin нигде", nodes.All(n => n.Name != "bin") && r.Files.All(f => !f.FullPath.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")));
            Check($"mode {mode}: .git-hooks нигде", nodes.All(n => n.Name != ".git-hooks" && !n.FullPath.Contains(".git")));
            Check($"mode {mode}: .gitignore нигде", nodes.All(n => n.Name != ".gitignore"));
        }
    }

    private static void TestLockedDirs(string root)
    {
        ScanResult r = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)] }, BaseRules(), fullTree: false);
        Check("locked bin reported", r.LockedDirectories.Any(d => d.EndsWith("bin")));
        Check("locked obj reported", r.LockedDirectories.Any(d => d.EndsWith("obj")));
        Check("locked .gitignore-dir reported", r.LockedDirectories.Any(d => d.EndsWith(".git-hooks")));
        Check("no scanning inside locked", r.Files.All(f => !f.FullPath.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")));

        string repo = Path.Combine(root, "repo");
        ScanResult repoScan = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(repo)] }, BaseRules(), fullTree: true);
        Check("repo: src/a.cs included", repoScan.Files.Any(f => f.FullPath.EndsWith("a.cs")));
        Check("repo: page.js included", repoScan.Files.Any(f => f.FullPath.EndsWith("page.js")));
        Check("repo: nothing from node_modules", repoScan.Files.All(f => !f.FullPath.Contains("node_modules")));
        Check("repo: node_modules reported locked", repoScan.LockedDirectories.Any(d => d.EndsWith("node_modules")));
        Check("repo: node_modules not in tree", Flatten(repoScan.Roots).All(n => n.Name != "node_modules"));
    }

    private static void TestFullTree(string root)
    {
        ScanResult r = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)] }, BaseRules(), fullTree: true);
        List<TreeNode> all = Flatten(r.Roots);
        Check("fullTree has notes.txt node", all.Any(n => n.Name == "notes.txt" && !n.IsDirectory && !n.IsIncluded));
        Check("fullTree has no bin node", all.All(n => n.Name != "bin"));
        Check("fullTree has no node_modules", all.All(n => n.Name != "node_modules" && !n.FullPath.Contains("node_modules")));
        Check("fullTree has no hidden files", all.All(n => !n.Name.StartsWith('.')));
        Check("fullTree never includes blocked files", all.Where(n => !n.IsDirectory).All(n => n.IsIncluded == r.Files.Any(f => string.Equals(f.FullPath, n.FullPath, StringComparison.OrdinalIgnoreCase))));

        ScanResult compact = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)] }, BaseRules(), fullTree: false);
        Check("compact has no notes.txt node", !Flatten(compact.Roots).Any(n => n.Name == "notes.txt"));
    }

    private static void TestManualAndDuplicates(string root)
    {
        ScanResult dup = Scanner.Scan(new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root), new ScanFolder(root + Path.DirectorySeparatorChar)] }, BaseRules(), fullTree: false);
        Eq("duplicate folders scanned once", 1, dup.Roots.Count);

        string note = Path.Combine(root, "src", "notes.txt");
        ScanResult manual = Scanner.Scan(
            new ScanOptions { Mode = FilterMode.OnlyConsider, Folders = [new ScanFolder(root)], ManualFiles = [note, note] },
            BaseRules(),
            fullTree: false);
        Eq("manual notes.txt added once", 1, manual.Files.Count(f => f.FullPath.EndsWith("notes.txt")));
        Check("manual file marked as Manual", manual.Files.Single(f => f.FullPath.EndsWith("notes.txt")).Source == InclusionSource.Manual);
    }

    /// <summary>Параллельный обход даёт тот же результат, что и однопоточный, и отменяется через токен.</summary>
    private static void TestParallelScan(string root)
    {
        // Набор данных побольше: много папок и файлов, чтобы задеть пачку потоков.
        string big = Path.Combine(root, "big");
        for (int d = 0; d < 40; d++)
        {
            for (int f = 0; f < 10; f++)
            {
                Touch(Path.Combine(big, $"dir{d}", $"sub{f % 3}", $"file{f}.cs"), $"{d}-{f}");
            }
        }

        ScanResult seq = Scanner.Scan(new ScanOptions { Mode = FilterMode.ConsiderAndIgnore, MaxParallelism = 1, Folders = [new ScanFolder(big)] }, BaseRules(), fullTree: true);
        ScanResult par = Scanner.Scan(new ScanOptions { Mode = FilterMode.ConsiderAndIgnore, MaxParallelism = 8, Folders = [new ScanFolder(big)] }, BaseRules(), fullTree: true);
        Eq("parallel scan same file count", seq.Files.Count, par.Files.Count);
        Eq("parallel scan expected count", 400, par.Files.Count);
        Eq("parallel scan no duplicates", par.Files.Count, par.Files.Select(f => f.FullPath.ToLowerInvariant()).Distinct().Count());
        Check("parallel scan same files", seq.Files.Select(f => f.FullPath).OrderBy(x => x).SequenceEqual(par.Files.Select(f => f.FullPath).OrderBy(x => x)));

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try
        {
            Scanner.Scan(new ScanOptions { Mode = FilterMode.ConsiderAndIgnore, MaxParallelism = 8, Folders = [new ScanFolder(big)] }, BaseRules(), fullTree: true, cts.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        Check("cancelled scan throws OperationCanceledException", cancelled);
    }

    private static void TestResultFormat(string root)
    {
        var settings = new AppSettings { Mode = FilterMode.OnlyConsider, WritePaths = true, WriteContent = true, RelativePaths = false };
        var files = new List<IncludedFile>
        {
            new(Path.Combine(root, "src", "main.cs"), InclusionSource.Rule),
            new(Path.Combine(root, "src", "binary.cs"), InclusionSource.Rule),
            new(Path.Combine(root, "src", "notes.txt"), InclusionSource.Manual),
        };

        string text = ResultWriter.Build(files, settings, new PathFormatter(root, false));
        Check("binary file skipped", !text.Contains("binary.cs"));
        Check("path header present", text.Contains(ResultWriter.PathHeader));
        Check("content header present", text.Contains(ResultWriter.ContentHeader));
        Check("end marker present", text.Contains(ResultWriter.EndMarker));
        Check("content present", text.Contains("class Program {}") && text.Contains("hello"));

        int firstPath = text.IndexOf(ResultWriter.PathHeader, StringComparison.Ordinal);
        int firstPathValue = text.IndexOf(Path.Combine(root, "src", "main.cs"), StringComparison.Ordinal);
        int firstContent = text.IndexOf(ResultWriter.ContentHeader, StringComparison.Ordinal);
        int firstContentValue = text.IndexOf("class Program {}", StringComparison.Ordinal);
        Check("path before content", firstPath < firstPathValue && firstPathValue < firstContent && firstContent < firstContentValue);

        settings.WritePaths = false;
        string noPaths = ResultWriter.Build(files, settings, new PathFormatter(root, false));
        Check("no path header when WritePaths=false", !noPaths.Contains(ResultWriter.PathHeader));
        Check("content still there", noPaths.Contains("class Program {}") && noPaths.Contains(ResultWriter.EndMarker));

        settings.WritePaths = true;
        settings.RelativePaths = true;
        string rel = ResultWriter.Build(files, settings, new PathFormatter(root, true));
        Check("relative path written with forward slashes", rel.Contains("src/main.cs") && !rel.Contains(root + Path.DirectorySeparatorChar));

        settings.WritePaths = false;
        settings.WriteContent = false;
        string counter = ResultWriter.Build(files, settings, new PathFormatter(root, false));
        Check("counter only", counter.Trim() == "Файлов: 2");
    }

    private static void TestSettingsRoundTrip(string root)
    {
        string dir = Path.Combine(root, "shared_test");
        Directory.CreateDirectory(dir);
        var paths = new SharedPaths(dir);
        var s = new AppSettings { Mode = FilterMode.ConsiderAndIgnore, WritePaths = false, WriteContent = true, RelativePaths = true, UseFullTree = false };
        SettingsStore.Save(paths, s);
        AppSettings loaded = SettingsStore.Load(paths);
        Eq("mode persisted", FilterMode.ConsiderAndIgnore, loaded.Mode);
        Eq("WritePaths persisted", false, loaded.WritePaths);
        Eq("RelativePaths persisted", true, loaded.RelativePaths);
        Eq("UseFullTree persisted", false, loaded.UseFullTree);

        File.WriteAllText(paths.SettingsPath, "{ not json");
        AppSettings fallback = SettingsStore.Load(paths);
        Eq("broken json falls back to default mode", FilterMode.OnlyConsider, fallback.Mode);
    }

    private static void TestSessions(string root)
    {
        string dir = Path.Combine(root, "shared_sessions");
        Directory.CreateDirectory(dir);
        var paths = new SharedPaths(dir);
        var store = new SessionStore(paths);
        for (int n = 0; n < 12; n++)
        {
            store.Save(new SessionEntry
            {
                Name = $"s{n}",
                SavedAt = new DateTime(2026, 1, 1).AddMinutes(n),
                Folders = [$@"C:\p{n}"],
            });
        }

        List<SessionEntry> all = store.LoadAll();
        Eq("only 10 sessions kept", 10, all.Count);
        Check("oldest dropped", all.All(s => s.Name != "s0" && s.Name != "s1"));
        Check("newest kept", all.Any(s => s.Name == "s11"));
        Check("sorted newest first", all[0].Name == "s11");

        store.Save(new SessionEntry { Name = "s5", SavedAt = new DateTime(2026, 2, 1) });
        List<SessionEntry> after = store.LoadAll();
        Eq("same name replaced not duplicated", 10, after.Count);
        Eq("replaced session is newest", "s5", after[0].Name);
    }

    private static List<TreeNode> Flatten(List<TreeNode> roots)
    {
        var result = new List<TreeNode>();
        void Visit(TreeNode n)
        {
            result.Add(n);
            foreach (TreeNode c in n.Children)
            {
                Visit(c);
            }
        }

        foreach (TreeNode r in roots)
        {
            Visit(r);
        }

        return result;
    }
}
