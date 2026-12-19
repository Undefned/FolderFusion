using System.Collections.ObjectModel;
using System.IO;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public static class TextFiles
{
    /// <summary>Открывает файл системным редактором (обычно Блокнотом).</summary>
    public static void OpenInNotepad(string path)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{path}\"")
        {
            UseShellExecute = true,
        };
        System.Diagnostics.Process.Start(psi);
    }
}

/// <summary>
/// Состояние GUI-сессии: выбранные папки, ручные файлы, результат обхода и последняя сессия.
/// Все коллекции, привязанные к интерфейсу (Folders, ManualFiles, ScanRoots, AllFileRoots),
/// меняются только в UI-потоке. Обходы выполняются в фоне (Task.Run), а готовые деревья
/// переносятся в UI-поток одним действием.
/// </summary>
public sealed class SessionState
{
    public SharedPaths Paths { get; }
    public AppSettings Settings { get; private set; }
    public RuleSet Rules { get; private set; }

    /// <summary>Папки, которые сканируются по правилам Consider/Ignore.</summary>
    public ObservableCollection<string> Folders { get; } = [];
    /// <summary>Файлы, выбранные руками (всегда в результате).</summary>
    public ObservableCollection<string> ManualFiles { get; } = [];

    /// <summary>Дерево «Что включаем»: узлы обхода по правилам.</summary>
    public ObservableCollection<TreeNodeVm> ScanRoots { get; } = [];

    /// <summary>Дерево «Все файлы»: узлы полного дерева без правил, галочки = ручные файлы.</summary>
    public ObservableCollection<TreeNodeVm> AllFileRoots { get; } = [];

    public string? LastSessionName { get; private set; }

    /// <summary>Текст последней ошибки обхода (null — ошибок не было).</summary>
    public string? LastScanError { get; private set; }

    /// <summary>Поколение дерева: при любом изменении папок/настроек/правил старое дерево считается устаревшим.</summary>
    private int _treeVersion;
    private CancellationTokenSource? _scanCts;

    public event Action? StateChanged;

    public SessionState(SharedPaths paths)
    {
        Paths = paths;
        Settings = SettingsStore.Load(paths);
        Rules = RuleSet.Load(paths.ConsiderPath, paths.IgnorePath);
    }

    // ---------- Настройки и правила ----------

    /// <summary>Перечитывает настройки и правила из файлов (после окна настроек или правки списков в Блокноте).</summary>
    public void ReloadSettings()
    {
        Settings = SettingsStore.Load(Paths);
        Rules = RuleSet.Load(Paths.ConsiderPath, Paths.IgnorePath);
        _ = RebuildTreesAsync();
    }

    /// <summary>Сохраняет настройки и перестраивает деревья с учётом нового режима.</summary>
    public void SaveSettings(AppSettings settings)
    {
        Settings = settings;
        SettingsStore.Save(Paths, settings);
        _ = RebuildTreesAsync();
    }

    /// <summary>Сохраняет настройки без перестройки деревьев (например, смена темы).</summary>
    public void SaveSettingsOnly(AppSettings settings)
    {
        Settings = settings;
        SettingsStore.Save(Paths, settings);
        NotifyChanged();
    }

    /// <summary>После смены настроек/правил перестраивает уже открытые деревья, сохраняя галочки пользователя.</summary>
    private async Task RebuildTreesAsync()
    {
        if (Folders.Count == 0)
        {
            NotifyChanged();
            return;
        }

        int version = ++_treeVersion;
        CancelScan();

        // Что пользователь уже выбрал в деревьях — это нужно перенести в новые деревья.
        var scanChecked = CollectCheckedFiles(ScanRoots);
        var allChecked = CollectCheckedFiles(AllFileRoots);
        bool needScan = ScanRoots.Count > 0;
        bool needAll = AllFileRoots.Count > 0;

        AppSettings settings = Settings;
        RuleSet rules = Rules;
        List<string> folders = Folders.ToList();
        List<string> manual = ManualFiles.ToList();

        try
        {
            if (needScan)
            {
                var builtScan = await Task.Run(() => BuildTrees(folders, manual, rules, settings, TreeWindowMode.Rules, true, scanChecked, CancellationToken.None));
                if (version == _treeVersion && builtScan.scan is not null)
                {
                    Replace(ScanRoots, builtScan.scan);
                    NotifyChanged();
                }
            }

            if (needAll)
            {
                var builtAll = await Task.Run(() => BuildTrees(folders, manual, rules, settings, TreeWindowMode.AllFiles, false, allChecked, CancellationToken.None));
                if (version == _treeVersion && builtAll.all is not null)
                {
                    Replace(AllFileRoots, builtAll.all);
                    NotifyChanged();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static List<string> CollectCheckedFiles(IEnumerable<TreeNodeVm> roots)
    {
        return roots
            .SelectMany(r => r.Flatten())
            .Where(n => !n.IsDirectory && n.IsIncluded)
            .Select(n => n.FullPath)
            .ToList();
    }

    private static void Replace(ObservableCollection<TreeNodeVm> target, List<TreeNodeVm> newRoots)
    {
        target.Clear();
        foreach (TreeNodeVm root in newRoots)
        {
            target.Add(root);
        }
    }

    // ---------- Папки и ручные файлы ----------

    public void AddFolder(string path)
    {
        string full = Path.GetFullPath(path);
        if (Folders.Contains(full, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        Folders.Add(full);
        _treeVersion++;
        _ = RefreshTreesIfOpenAsync();
        NotifyChanged();
    }

    public void RemoveFolder(string path)
    {
        Folders.Remove(path);
        _treeVersion++;
        _ = RefreshTreesIfOpenAsync();
        NotifyChanged();
    }

    /// <summary>Папки изменились — если окна деревьев открыты, перестраиваем их в фоне.</summary>
    private Task RefreshTreesIfOpenAsync()
    {
        return ScanRoots.Count > 0 || AllFileRoots.Count > 0 ? RebuildTreesAsync() : Task.CompletedTask;
    }

    public void AddManualFile(string path)
    {
        string full = Path.GetFullPath(path);
        if (ManualFiles.Contains(full, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        ManualFiles.Add(full);
        NotifyChanged();
    }

    public void RemoveManualFile(string path)
    {
        ManualFiles.Remove(path);
        NotifyChanged();
    }

    // ---------- Обход в фоне ----------

    /// <summary>Дерево «Что включаем»: обход по правилам в фоне.</summary>
    public Task RunScanAsync() => RunScanCoreAsync(TreeWindowMode.Rules);

    /// <summary>Дерево всех файлов без фильтра по правилам (для ручного выбора).</summary>
    public Task RunFullTreeScanAsync() => RunScanCoreAsync(TreeWindowMode.AllFiles);

    private async Task RunScanCoreAsync(TreeWindowMode mode)
    {
        if (Folders.Count == 0)
        {
            NotifyChanged();
            return;
        }

        int version = ++_treeVersion;
        CancelScan();
        var cts = new CancellationTokenSource();
        _scanCts = cts;
        CancellationToken token = cts.Token;

        LastScanError = null;
        RuleSet rules = RuleSet.Load(Paths.ConsiderPath, Paths.IgnorePath);
        Rules = rules;
        AppSettings settings = Settings;
        List<string> folders = Folders.ToList();
        List<string> manual = ManualFiles.ToList();
        List<string> scanChecked = CollectCheckedFiles(ScanRoots);
        bool hasScanTree = ScanRoots.Count > 0;

        try
        {
            var built = await Task.Run(() =>
                BuildTrees(folders, manual, rules, settings, mode, hasScanTree, scanChecked, token), token);

            if (token.IsCancellationRequested || version != _treeVersion)
            {
                return;
            }

            if (built.scan is not null)
            {
                Replace(ScanRoots, built.scan);
            }

            if (built.all is not null)
            {
                Replace(AllFileRoots, built.all);
            }

            NotifyChanged();
        }
        catch (OperationCanceledException)
        {
            // Отменено повторным запуском или закрытием окна.
        }
        catch (Exception ex)
        {
            // Ошибку обхода не теряем молча: окно дерева покажет её внизу.
            LastScanError = ex.Message;
            NotifyChanged();
        }
    }

    public void CancelScan()
    {
        try
        {
            _scanCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _scanCts = null;
    }

    /// <summary>Строит нужное дерево в фоновом потоке: возвращает готовые списки узлов (только данные, без UI).</summary>
    private static (List<TreeNodeVm>? scan, List<TreeNodeVm>? all) BuildTrees(
        List<string> folders,
        List<string> manual,
        RuleSet rules,
        AppSettings settings,
        TreeWindowMode mode,
        bool haveScanTree,
        List<string> checkedFiles,
        CancellationToken token)
    {
        if (mode == TreeWindowMode.Rules)
        {
            ScanResult ruled = Scanner.Scan(new ScanOptions
            {
                Mode = settings.Mode,
                Folders = folders.Select(f => new ScanFolder(f)).ToList(),
                MaxParallelism = Math.Max(1, Environment.ProcessorCount),
            }, rules, settings.UseFullTree, token);

            List<TreeNodeVm> scan = ruled.Roots.Select(r => new TreeNodeVm(r, null)).ToList();

            // Если дерево уже было открыто — возвращаем прежние пользовательские отметки.
            if (haveScanTree)
            {
                var wanted = new HashSet<string>(checkedFiles, StringComparer.OrdinalIgnoreCase);
                foreach (TreeNodeVm node in scan.SelectMany(r => r.Flatten()).Where(n => !n.IsDirectory))
                {
                    if (node.IsIncluded != wanted.Contains(node.FullPath))
                    {
                        node.IsIncluded = wanted.Contains(node.FullPath);
                    }
                }
            }

            return (scan, null);
        }

        // Дерево всех файлов: без фильтра по правилам, скрытые не скрываем (useRules = false).
        ScanResult full = Scanner.Scan(new ScanOptions
        {
            Folders = folders.Select(f => new ScanFolder(f, useRules: false)).ToList(),
            MaxParallelism = Math.Max(1, Environment.ProcessorCount),
        }, rules, fullTree: true, token);

        var checkedSet = new HashSet<string>(checkedFiles, StringComparer.OrdinalIgnoreCase);
        List<TreeNodeVm> all = full.Roots.Select(r =>
        {
            var vm = new TreeNodeVm(r, null, markRuleIncluded: false, checkedFiles: checkedSet);
            vm.AllowIgnored = true;
            return vm;
        }).ToList();

        return (null, all);
    }

    // ---------- Результат ----------

    /// <summary>Файлы, которые попадут в Result.txt с учётом галочек из окна «Что включаем».</summary>
    public List<IncludedFile> BuildIncludedFiles()
    {
        var result = new List<IncludedFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string fullPath, InclusionSource source)
        {
            if (seen.Add(Path.GetFullPath(fullPath)))
            {
                result.Add(new IncludedFile(fullPath, source));
            }
        }

        foreach (TreeNodeVm root in ScanRoots)
        {
            foreach (TreeNodeVm node in root.Flatten())
            {
                if (!node.IsDirectory && node.IsIncluded)
                {
                    Add(node.FullPath, InclusionSource.Rule);
                }
            }
        }

        if (Settings.IncludeRuleFolders)
        {
            foreach (string folder in ExpandFoldersByRules())
            {
                foreach (string file in EnumerateFolderFiles(folder))
                {
                    Add(file, InclusionSource.Rule);
                }
            }
        }

        foreach (string file in ManualFiles)
        {
            Add(file, InclusionSource.Manual);
        }

        return result;
    }

    /// <summary>
    /// Папки, которые нужно взять целиком: строки без масок и расширений из Consider.txt
    /// (например, «wwwroot» или «Assets»), совпавшие с именем папки внутри выбранных папок.
    /// Ignore.txt здесь не участвует — это список запретов, а не «взять целиком».
    /// </summary>
    private List<string> ExpandFoldersByRules()
    {
        var result = new List<string>();
        if (Folders.Count == 0)
        {
            return result;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Pattern p in Rules.Consider)
        {
            if (p.Kind == PatternKind.ExactName && !p.HasExtensionLook)
            {
                names.Add(p.Text);
            }
        }

        if (names.Count == 0)
        {
            return result;
        }

        foreach (string root in Folders)
        {
            string fullRoot = Path.GetFullPath(root);
            if (!Directory.Exists(fullRoot))
            {
                continue;
            }

            CollectMatchingFolders(fullRoot, names, result, isRoot: true);
        }

        return result;
    }

    /// <summary>Ищет папки с нужными именами, не заходя в скрытые и закрытые по Ignore папки.</summary>
    private void CollectMatchingFolders(string dir, HashSet<string> names, List<string> result, bool isRoot)
    {
        List<string> subDirs;
        try
        {
            subDirs = Directory.EnumerateDirectories(dir).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (string sub in subDirs)
        {
            string name = Path.GetFileName(sub);
            if (RuleSet.IsHiddenName(name) || Rules.IsIgnoredName(name))
            {
                continue;
            }

            if (isRoot && ServiceDirs.IsService(name))
            {
                continue;
            }

            if (names.Contains(name))
            {
                // Папку берём целиком, глубже искать уже нечего.
                result.Add(sub);
                continue;
            }

            CollectMatchingFolders(sub, names, result, isRoot: false);
        }
    }

    /// <summary>Файлы папки, взятой целиком: без скрытых и без исключённых по Ignore.</summary>
    private IEnumerable<string> EnumerateFolderFiles(string folder)
    {
        var result = new List<string>();
        var pending = new Stack<string>();
        pending.Push(folder);

        while (pending.Count > 0)
        {
            string dir = pending.Pop();
            List<string> files;
            List<string> dirs;
            try
            {
                files = Directory.EnumerateFiles(dir).ToList();
                dirs = Directory.EnumerateDirectories(dir).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (!RuleSet.IsHiddenName(name) && !Rules.IsIgnoredName(name))
                {
                    result.Add(file);
                }
            }

            foreach (string sub in dirs)
            {
                string name = Path.GetFileName(sub);
                if (!RuleSet.IsHiddenName(name) && !Rules.IsIgnoredName(name))
                {
                    pending.Push(sub);
                }
            }
        }

        return result;
    }

    // ---------- Сессии ----------

    public void SaveCurrentSession(string name)
    {
        var store = new SessionStore(Paths);
        store.Save(new SessionEntry
        {
            Name = name,
            SavedAt = DateTime.Now,
            Folders = Folders.ToList(),
            ManualFiles = ManualFiles.ToList(),
            Settings = Settings,
        });
        LastSessionName = name;
        NotifyChanged();
    }

    public void SaveSessions(IEnumerable<SessionEntry> sessions)
    {
        new SessionStore(Paths).SaveAll(sessions);
        NotifyChanged();
    }

    public List<SessionEntry> LoadSessions()
    {
        return new SessionStore(Paths).LoadAll();
    }

    public void LoadSession(SessionEntry entry)
    {
        Folders.Clear();
        foreach (string f in entry.Folders)
        {
            Folders.Add(f);
        }

        ManualFiles.Clear();
        foreach (string f in entry.ManualFiles)
        {
            ManualFiles.Add(f);
        }

        Settings = entry.Settings;
        SettingsStore.Save(Paths, Settings);
        Rules = RuleSet.Load(Paths.ConsiderPath, Paths.IgnorePath);
        ThemeManager.Apply(Settings.Theme);
        LastSessionName = entry.Name;
        _treeVersion++;
        _ = RefreshTreesIfOpenAsync();
        NotifyChanged();
    }

    public string RootPathForRelative()
    {
        return Folders.Count > 0 ? Folders[0] : string.Empty;
    }

    private void NotifyChanged()
    {
        StateChanged?.Invoke();
    }
}
