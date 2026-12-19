using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using FolderFusion.Core;

namespace FolderFusion.Gui;

/// <summary>Узел дерева в окне «Что включаем» / «Дерево всех файлов» с явными галочками.</summary>
public sealed class TreeNodeVm : INotifyPropertyChanged
{
    public TreeNodeVm? Parent { get; private set; }
    public string FullPath { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public string? Reason { get; }
    public bool IsBlocked { get; }
    public List<TreeNodeVm> Children { get; } = [];

    /// <summary>Папка, закрытая по Ignore (её нельзя включить принудительно).</summary>
    public bool IsIgnoredDirectory { get; private set; }

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    private bool _isIncluded;
    public bool IsIncluded
    {
        get => _isIncluded;
        set
        {
            if (_isIncluded == value)
            {
                return;
            }

            _isIncluded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IncludedBrush));

            if (IsDirectory)
            {
                foreach (TreeNodeVm child in Children)
                {
                    if (!child.IsIgnoredDirectory)
                    {
                        child.IsIncluded = value;
                    }
                }
            }

            Parent?.SyncFromChildren();
        }
    }

    private bool? _checkState = true;
    public bool? CheckState
    {
        get => _checkState;
        private set
        {
            if (_checkState != value)
            {
                _checkState = value;
                OnPropertyChanged();
            }
        }
    }

    public string Glyph => IsDirectory ? "▸" : "•";

    public Brush IncludedBrush => (Brush)(System.Windows.Application.Current?.TryFindResource(
        _isIncluded ? (IsDirectory ? "Brush.Dir" : "Brush.File") : "Brush.TextFaint") ?? (object)(_isIncluded ? Brushes.Black : Brushes.Gray));

    /// <param name="tree">Узел из сканера.</param>
    /// <param name="parent">Родитель.</param>
    /// <param name="markRuleIncluded">true — это окно «Что включаем» (показываем статус по правилам);
    /// false — дерево всех файлов, галочки = checkedFiles (ручные файлы).</param>
    /// <param name="checkedFiles">Изначально отмеченные файлы для дерева всех файлов.</param>
    public TreeNodeVm(TreeNode tree, TreeNodeVm? parent, bool markRuleIncluded = true, ISet<string>? checkedFiles = null)
    {
        Parent = parent;
        FullPath = tree.FullPath;
        Name = tree.Name;
        IsDirectory = tree.IsDirectory;
        Reason = markRuleIncluded ? tree.Reason : null;
        IsBlocked = tree.IsBlocked;
        IsIgnoredDirectory = IsBlocked;

        if (!markRuleIncluded && checkedFiles is not null && !IsDirectory)
        {
            _isIncluded = checkedFiles.Contains(tree.FullPath);
        }
        else
        {
            _isIncluded = tree.IsIncluded;
        }

        // Корень всегда раскрыт, у вложенных папок раскрываем только ветки, где что-то выбрано.
        IsExpanded = parent is null || (IsDirectory && HasIncludedChild(tree));

        foreach (TreeNode child in tree.Children)
        {
            Children.Add(new TreeNodeVm(child, this, markRuleIncluded, checkedFiles));
        }

        if (IsDirectory && !IsBlocked && Children.Count > 0)
        {
            SyncFromChildren();
        }
        else
        {
            CheckState = IsIncluded;
        }
    }

    private static bool HasIncludedChild(TreeNode node)
    {
        if (!node.IsDirectory)
        {
            return node.IsIncluded;
        }

        return node.Children.Any(HasIncludedChild);
    }

    /// <summary>Отключить блокировку закрытых папок (дерево всех файлов выбирается руками).</summary>
    public bool AllowIgnored
    {
        set
        {
            IsIgnoredDirectory = !value && IsBlocked;
            foreach (TreeNodeVm child in Children)
            {
                child.AllowIgnored = value;
            }
        }
    }

    private void SyncFromChildren()
    {
        if (Children.Count == 0)
        {
            return;
        }

        bool all = Children.All(c => c.IsIncluded);
        bool none = Children.All(c => !c.IsIncluded);
        _isIncluded = all;
        CheckState = all ? true : none ? false : null;
        OnPropertyChanged(nameof(IsIncluded));
        OnPropertyChanged(nameof(IncludedBrush));
        Parent?.SyncFromChildren();
    }

    public IEnumerable<TreeNodeVm> Flatten()
    {
        yield return this;
        foreach (TreeNodeVm child in Children)
        {
            foreach (TreeNodeVm item in child.Flatten())
            {
                yield return item;
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
