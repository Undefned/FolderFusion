using System.Windows;
using FolderFusion.Core;

namespace FolderFusion.Gui;

public partial class SessionsWindow : Window
{
    private sealed record SessionRow(string Name, string Details, string When, SessionEntry Entry);

    private readonly SessionState _state;

    public SessionsWindow(SessionState state)
    {
        InitializeComponent();
        _state = state;
        Refresh();
    }

    private void Refresh()
    {
        List<SessionEntry> sessions = _state.LoadSessions().OrderByDescending(s => s.SavedAt).ToList();
        SessionsList.ItemsSource = sessions.Select(s => new SessionRow(
            s.Name,
            $"Папок: {s.Folders.Count} · ручных файлов: {s.ManualFiles.Count} · режим: {s.Settings.Mode}",
            s.SavedAt.ToString("dd.MM.yyyy HH:mm"),
            s)).ToList();
    }

    private void Load_Click(object sender, RoutedEventArgs e)
    {
        if (SessionsList.SelectedItem is not SessionRow row)
        {
            return;
        }

        _state.LoadSession(row.Entry);
        Close();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (SessionsList.SelectedItem is not SessionRow row)
        {
            return;
        }

        if (!Prompts.Confirm(this, "Удалить сессию", $"Удалить «{row.Name}»?"))
        {
            return;
        }

        List<SessionEntry> all = _state.LoadSessions();
        all.RemoveAll(s => string.Equals(s.Name, row.Name, StringComparison.OrdinalIgnoreCase));
        _state.SaveSessions(all);
        Refresh();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
