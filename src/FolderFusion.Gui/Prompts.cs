using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FolderFusion.Gui;

/// <summary>Небольшие диалоги ввода и вопросов, чтобы не плодить окна.</summary>
public static class Prompts
{
    private static Brush Res(string key, Brush fallback)
    {
        return (Application.Current?.TryFindResource(key) as Brush) ?? fallback;
    }

    public static string? AskText(Window owner, string title, string label, string initial = "")
    {
        var window = new Window
        {
            Title = title,
            Width = 420,
            Height = 170,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = Res("Brush.Window", Brushes.White),
            Foreground = Res("Brush.Text", Brushes.Black),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
        };

        var grid = new Grid { Margin = new Thickness(14) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) };
        Grid.SetRow(labelBlock, 0);
        grid.Children.Add(labelBlock);

        var box = new TextBox
        {
            Text = initial,
            Padding = new Thickness(6, 4, 6, 4),
            Background = Res("Brush.Input", Brushes.White),
            Foreground = Res("Brush.Text", Brushes.Black),
            CaretBrush = Res("Brush.Text", Brushes.Black),
            BorderBrush = Res("Brush.BorderStrong", Brushes.LightGray),
        };
        Grid.SetRow(box, 1);
        grid.Children.Add(box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "ОК", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Отмена", Width = 80, IsCancel = true };
        ok.Style = (Style)Application.Current.FindResource("ToolButton");
        cancel.Style = (Style)Application.Current.FindResource("ToolButton");
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 3);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        ok.Click += (_, _) => window.DialogResult = true;

        return window.ShowDialog() == true ? box.Text : null;
    }

    public static bool Confirm(Window owner, string title, string text)
    {
        return MessageBox.Show(owner, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}
