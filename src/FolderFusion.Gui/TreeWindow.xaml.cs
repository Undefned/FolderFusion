using System.Windows;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public enum TreeWindowMode
{
    /// <summary>Дерево «Что включаем»: результат обхода по правилам, галочки попадают в Result.txt.</summary>
    Rules,
    /// <summary>Дерево всех файлов без фильтра по правилам, отмеченные файлы становятся ручными.</summary>
    AllFiles,
}

public partial class TreeWindow : Window
{
    private readonly SessionState _state;
    private readonly TreeWindowMode _mode;
    private readonly HashSet<string> _manualBefore;
    private bool _done;

    private IEnumerable<TreeNodeVm> Roots => _mode == TreeWindowMode.Rules ? _state.ScanRoots : _state.AllFileRoots;

    public TreeWindow(SessionState state, TreeWindowMode mode, string title)
    {
        InitializeComponent();
        _state = state;
        _mode = mode;
        Tree.ItemsSource = Roots;
        _manualBefore = new HashSet<string>(state.ManualFiles, StringComparer.OrdinalIgnoreCase);

        Title = title;
        HeaderText.Text = title;
        HintText.Text = mode == TreeWindowMode.Rules
            ? "Отметьте, что включать в Result.txt. Галочки сохраняются. Главное окно можно использовать, пока идёт обход. Папки и файлы из Ignore в дерево не попадают."
            : "Все файлы без фильтра по правилам. Отмеченные файлы станут «выбранными руками» и всегда попадут в Result.txt.";

        _state.StateChanged += OnStateChanged;
        Closed += (_, _) => { _state.StateChanged -= OnStateChanged; };
        UpdateCount();

        // Запускаем (или перезапускаем) обход в фоне после показа окна, не блокируя интерфейс.
        Loaded += (_, _) =>
        {
            // Если дерево уже наполнено (повторное открытие окна), заново его не строим — только показываем.
            bool alreadyBuilt = _mode == TreeWindowMode.Rules ? _state.ScanRoots.Count > 0 : _state.AllFileRoots.Count > 0;
            if (!alreadyBuilt)
            {
                _ = mode == TreeWindowMode.Rules ? _state.RunScanAsync() : _state.RunFullTreeScanAsync();
            }
        };
    }

    private void OnStateChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            // Элементы интерфейса меняет только UI-поток: событие из фона просто просит обновить счётчик.
            Dispatcher.BeginInvoke(new Action(UpdateCount));
            return;
        }

        UpdateCount();
    }

    private IEnumerable<TreeNodeVm> Files => Roots.SelectMany(r => r.Flatten()).Where(n => !n.IsDirectory);

    private void UpdateCount()
    {
        if (_state.LastScanError is not null)
        {
            CountText.Text = "Ошибка обхода: " + _state.LastScanError;
            return;
        }

        int total = Files.Count();
        int included = Files.Count(n => n.IsIncluded);
        CountText.Text = $"Включено {included} из {total} файлов";
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        SetAll(false);
    }

    private void CheckAll_Click(object sender, RoutedEventArgs e)
    {
        SetAll(true);
    }

    private void SetAll(bool value)
    {
        foreach (TreeNodeVm root in Roots)
        {
            if (!root.IsIgnoredDirectory)
            {
                root.IsIncluded = value;
            }
        }

        UpdateCount();
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _done = true;

        if (_mode == TreeWindowMode.AllFiles)
        {
            // Дерево всех файлов: отметки переносим в ручные файлы.
            var checkedNow = new HashSet<string>(
                Files.Where(n => n.IsIncluded).Select(n => n.FullPath),
                StringComparer.OrdinalIgnoreCase);

            // Файлы, отмеченные ранее, но снятые сейчас — убираем из ручных.
            foreach (string path in _manualBefore.ToList())
            {
                if (!checkedNow.Contains(path))
                {
                    _state.RemoveManualFile(path);
                }
            }

            foreach (string path in checkedNow)
            {
                _state.AddManualFile(path);
            }
        }

        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_done)
        {
            // Окно закрыли без «Готово»: отметки в дереве всех файлов не применяем,
            // фоновый обход ещё может идти — отменяем его.
            _state.CancelScan();
        }

        base.OnClosed(e);
    }
}
