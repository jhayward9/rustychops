using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Rustychops.Editor;

public sealed record EditorCommand(string Category, string Name, string Shortcut, Action Execute);

/// <summary>Guitar Pro 8-style fuzzy-searchable Command Palette (Ctrl+E) overlay.</summary>
public sealed class CommandPaletteModal : Grid
{
    private readonly TextBox _search = new() { Height = 34, FontSize = 13 };
    private readonly ListBox _list = new() { MaxHeight = 320, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private IReadOnlyList<EditorCommand> _all = [];
    private List<EditorCommand> _filtered = [];

    public event Action? Closed;

    public CommandPaletteModal()
    {
        Background = StudioTheme.Hex("#A6000000");
        Visibility = Visibility.Collapsed;
        MouseDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, this)) Close(); };

        _search.SetResourceReference(StyleProperty, "DarkTextBox");
        _search.TextChanged += (_, _) => ApplyFilter();
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.Down && _filtered.Count > 0)
            {
                _list.SelectedIndex = Math.Min(_filtered.Count - 1, _list.SelectedIndex + 1);
                _list.ScrollIntoView(_list.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && _filtered.Count > 0)
            {
                _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                _list.ScrollIntoView(_list.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                RunSelected();
                e.Handled = true;
            }
        };

        _list.MouseDoubleClick += (_, _) => RunSelected();
        _list.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { RunSelected(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var hint = new TextBlock { Text = "Enter to run · Esc to close", FontSize = 10.5, Foreground = StudioTheme.TextDim, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(hint, Dock.Right);
        header.Children.Add(hint);
        header.Children.Add(new TextBlock { Text = "COMMAND PALETTE", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = StudioTheme.Accent, VerticalAlignment = VerticalAlignment.Center });

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(_search);
        stack.Children.Add(new Border { Height = 1, Background = StudioTheme.BorderSubtle, Margin = new Thickness(0, 10, 0, 6) });
        stack.Children.Add(_list);

        var card = new Border
        {
            Width = 480,
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 64, 0, 0),
            Child = stack
        };
        Children.Add(card);
    }

    public void Open(IReadOnlyList<EditorCommand> commands)
    {
        _all = commands;
        _search.Text = "";
        ApplyFilter();
        Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => { _search.Focus(); _search.SelectAll(); });
    }

    public void Close()
    {
        Visibility = Visibility.Collapsed;
        Closed?.Invoke();
    }

    private void ApplyFilter()
    {
        var q = _search.Text.Trim();
        _filtered = string.IsNullOrEmpty(q)
            ? _all.ToList()
            : _all.Where(c =>
                c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Shortcut.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _list.Items.Clear();
        foreach (var cmd in _filtered)
        {
            var row = new DockPanel { Margin = new Thickness(4, 3, 4, 3) };
            if (!string.IsNullOrEmpty(cmd.Shortcut))
            {
                var badge = new Border
                {
                    Background = StudioTheme.BgBase,
                    BorderBrush = StudioTheme.BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 1, 6, 1),
                    Child = new TextBlock { Text = cmd.Shortcut, FontSize = 10.5, FontFamily = StudioTheme.MonoFont, Foreground = StudioTheme.Accent }
                };
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);
            }
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock { Text = cmd.Category, FontSize = 10, Foreground = StudioTheme.TextDim, Width = 86, VerticalAlignment = VerticalAlignment.Center });
            left.Children.Add(new TextBlock { Text = cmd.Name, FontSize = 12.5, Foreground = StudioTheme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(left);

            var item = new ListBoxItem { Content = row, Tag = cmd, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(4, 3, 4, 3), Cursor = Cursors.Hand };
            item.PreviewMouseLeftButtonUp += (_, _) =>
            {
                var target = cmd;
                Close();
                target.Execute();
            };
            _list.Items.Add(item);
        }
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    private void RunSelected()
    {
        if (_list.SelectedIndex >= 0 && _list.SelectedIndex < _filtered.Count)
        {
            var cmd = _filtered[_list.SelectedIndex];
            Close();
            cmd.Execute();
        }
    }
}
