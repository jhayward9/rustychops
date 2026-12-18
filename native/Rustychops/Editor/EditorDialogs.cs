using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rustychops.Editor;

/// <summary>Compact modal dialogs for Guitar Pro compound symbols: Bend curves, Chord diagrams, Sections, Tempo, and New Tracks.</summary>
public static class EditorDialogs
{
    public static (int Offset, int Value)[]? ShowBendDialog(Window? owner, (int Offset, int Value)[]? current)
    {
        (int Offset, int Value)[]? result = null;
        bool confirmed = false;

        var presets = new (string Name, (int Offset, int Value)[] Points)[]
        {
            ("None (clear bend)", []),
            ("Half step (1/2)", [(0, 0), (30, 2), (60, 2)]),
            ("Full step (1)", [(0, 0), (30, 4), (60, 4)]),
            ("1½ steps (1.5)", [(0, 0), (30, 6), (60, 6)]),
            ("Bend & Release (1)", [(0, 0), (20, 4), (40, 4), (60, 0)]),
            ("Bend & Release (1/2)", [(0, 0), (20, 2), (40, 2), (60, 0)]),
            ("Pre-bend (1)", [(0, 4), (60, 4)]),
            ("Pre-bend & Release (1)", [(0, 4), (30, 4), (60, 0)]),
            ("Quarter-tone Blues (1/4)", [(0, 0), (30, 1), (60, 1)]),
        };

        var win = CreateDialogWindow(owner, "Bend Editor", 360, 340);
        var root = new StackPanel { Margin = new Thickness(16) };

        var preview = new Canvas { Width = 310, Height = 110, Background = StudioTheme.Hex("#090C11"), Margin = new Thickness(0, 0, 0, 10) };
        var previewBorder = new Border { BorderBrush = StudioTheme.BorderStrong, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = preview, Margin = new Thickness(0, 0, 0, 10) };

        var combo = new ComboBox { Margin = new Thickness(0, 0, 0, 12) };
        combo.SetResourceReference(FrameworkElement.StyleProperty, "DarkComboBox");
        combo.ItemsSource = presets.Select(p => p.Name).ToArray();
        combo.SelectedIndex = current != null && current.Length >= 2 ? 2 : 2;

        void DrawCurve((int Offset, int Value)[] pts)
        {
            preview.Children.Clear();
            // Horizontal semitone grid lines
            for (int v = 0; v <= 8; v += 2)
            {
                double y = 96 - (v / 8.0) * 80;
                preview.Children.Add(new Line { X1 = 10, X2 = 300, Y1 = y, Y2 = y, Stroke = StudioTheme.BorderSubtle, StrokeThickness = 1 });
                var lbl = new TextBlock { Text = v == 0 ? "0" : $"{v / 4.0:0.##}", FontSize = 9, Foreground = StudioTheme.TextDim };
                Canvas.SetLeft(lbl, 2); Canvas.SetTop(lbl, y - 6);
                preview.Children.Add(lbl);
            }
            if (pts.Length < 2) return;
            var poly = new Polyline { Stroke = StudioTheme.Accent, StrokeThickness = 2.4 };
            foreach (var (o, v) in pts)
            {
                double x = 22 + (o / 60.0) * 272;
                double y = 96 - (Math.Clamp(v, 0, 8) / 8.0) * 80;
                poly.Points.Add(new Point(x, y));
                var dot = new Ellipse { Width = 7, Height = 7, Fill = StudioTheme.Accent };
                Canvas.SetLeft(dot, x - 3.5); Canvas.SetTop(dot, y - 3.5);
                preview.Children.Add(dot);
            }
            preview.Children.Add(poly);
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) DrawCurve(presets[combo.SelectedIndex].Points);
        };
        DrawCurve(presets[combo.SelectedIndex].Points);

        root.Children.Add(new TextBlock { Text = "Bend curve preset", FontSize = 11.5, Foreground = StudioTheme.TextMuted, Margin = new Thickness(0, 0, 0, 6) });
        root.Children.Add(combo);
        root.Children.Add(previewBorder);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 6, 12, 6) };
        cancel.Click += (_, _) => win.Close();
        var apply = new Button { Content = "Apply Bend", Padding = new Thickness(14, 6, 14, 6) };
        apply.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        apply.Click += (_, _) => { result = presets[Math.Max(0, combo.SelectedIndex)].Points; confirmed = true; win.Close(); };
        buttons.Children.Add(cancel);
        buttons.Children.Add(apply);
        root.Children.Add(buttons);

        win.Content = root;
        win.ShowDialog();
        return confirmed ? result : null;
    }

    public static (string? Name, int[]? Strings, int FirstFret)? ShowChordDialog(Window? owner, int stringCount, string? existingName)
    {
        var common = new Dictionary<string, int[]>
        {
            ["C"] = [0, 1, 0, 2, 3, -1],
            ["G"] = [3, 0, 0, 0, 2, 3],
            ["D"] = [2, 3, 2, 0, -1, -1],
            ["A"] = [0, 2, 2, 2, 0, -1],
            ["E"] = [0, 0, 1, 2, 2, 0],
            ["Am"] = [0, 1, 2, 2, 0, -1],
            ["Em"] = [0, 0, 0, 2, 2, 0],
            ["Dm"] = [1, 3, 2, 0, -1, -1],
            ["F"] = [1, 1, 2, 3, 3, 1],
            ["E5"] = [-1, -1, -1, 2, 2, 0],
            ["A5"] = [-1, -1, 2, 2, 0, -1],
            ["D5"] = [-1, 3, 2, 0, -1, -1],
        };

        (string? Name, int[]? Strings, int FirstFret)? result = null;
        var win = CreateDialogWindow(owner, "Chord Diagram", 350, 290);
        var root = new StackPanel { Margin = new Thickness(16) };

        var nameBox = new TextBox { Text = existingName ?? "Em", Margin = new Thickness(0, 0, 0, 10) };
        nameBox.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");

        var fretsBox = new TextBox { Text = "0,0,0,2,2,0", Margin = new Thickness(0, 0, 0, 10) };
        fretsBox.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");

        var presetCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 10) };
        presetCombo.SetResourceReference(FrameworkElement.StyleProperty, "DarkComboBox");
        presetCombo.ItemsSource = common.Keys.ToArray();
        presetCombo.SelectionChanged += (_, _) =>
        {
            if (presetCombo.SelectedItem is string key && common.TryGetValue(key, out var shape))
            {
                nameBox.Text = key;
                fretsBox.Text = string.Join(",", shape.Take(stringCount).Select(f => f < 0 ? "x" : f.ToString()));
            }
        };

        root.Children.Add(Label("Quick chord preset"));
        root.Children.Add(presetCombo);
        root.Children.Add(Label("Chord name (blank clears chord)"));
        root.Children.Add(nameBox);
        root.Children.Add(Label("Frets high→low string (comma-separated, x = muted)"));
        root.Children.Add(fretsBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var clear = new Button { Content = "Clear", Padding = new Thickness(10, 6, 10, 6) };
        clear.Click += (_, _) => { result = (null, null, 1); win.Close(); };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 6, 10, 6) };
        cancel.Click += (_, _) => win.Close();
        var apply = new Button { Content = "Apply", Padding = new Thickness(14, 6, 14, 6) };
        apply.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        apply.Click += (_, _) =>
        {
            var parts = fretsBox.Text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
            var parsed = parts.Select(p => p.Equals("x", StringComparison.OrdinalIgnoreCase) ? -1 : int.TryParse(p, out var n) ? n : -1).ToArray();
            int first = parsed.Where(f => f > 0).DefaultIfEmpty(1).Min();
            if (first <= 3) first = 1;
            result = (nameBox.Text.Trim(), parsed.Length > 0 ? parsed : null, first);
            win.Close();
        };
        buttons.Children.Add(clear);
        buttons.Children.Add(cancel);
        buttons.Children.Add(apply);
        root.Children.Add(buttons);

        win.Content = root;
        win.ShowDialog();
        return result;
    }

    public static (string? Marker, string? Text)? ShowSectionDialog(Window? owner, string? currentMarker, string? currentText)
    {
        (string? Marker, string? Text)? result = null;
        var win = CreateDialogWindow(owner, "Section Marker", 330, 230);
        var root = new StackPanel { Margin = new Thickness(16) };

        var markerBox = new TextBox { Text = currentMarker ?? "", Margin = new Thickness(0, 0, 0, 10) };
        markerBox.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");
        var textBox = new TextBox { Text = currentText ?? "Verse", Margin = new Thickness(0, 0, 0, 12) };
        textBox.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");

        root.Children.Add(Label("Marker letter (optional, e.g. A, B)"));
        root.Children.Add(markerBox);
        root.Children.Add(Label("Section name (e.g. Intro, Verse, Chorus, Solo)"));
        root.Children.Add(textBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var clear = new Button { Content = "Clear", Padding = new Thickness(10, 6, 10, 6) };
        clear.Click += (_, _) => { result = ("", ""); win.Close(); };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 6, 10, 6) };
        cancel.Click += (_, _) => win.Close();
        var ok = new Button { Content = "Apply", Padding = new Thickness(14, 6, 14, 6) };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        ok.Click += (_, _) => { result = (markerBox.Text, textBox.Text); win.Close(); };
        buttons.Children.Add(clear);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        win.Content = root;
        win.ShowDialog();
        return result;
    }

    public static string? ShowPromptDialog(Window? owner, string title, string prompt, string initialValue)
    {
        string? result = null;
        var win = CreateDialogWindow(owner, title, 320, 170);
        var root = new StackPanel { Margin = new Thickness(16) };
        var box = new TextBox { Text = initialValue, Margin = new Thickness(0, 0, 0, 12) };
        box.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };

        root.Children.Add(Label(prompt));
        root.Children.Add(box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 6, 10, 6) };
        cancel.Click += (_, _) => win.Close();
        var ok = new Button { Content = "OK", Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        ok.Click += (_, _) => { result = box.Text; win.Close(); };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        win.Content = root;
        win.ShowDialog();
        return result;
    }

    public static TrackTemplate? ShowAddTrackDialog(Window? owner)
    {
        var templates = new TrackTemplate[]
        {
            new("Lead Guitar", 30, [64, 59, 55, 50, 45, 40], false, 200, 232, 78),
            new("Rhythm Guitar", 29, [64, 59, 55, 50, 45, 40], false, 56, 189, 248),
            new("Clean Electric", 27, [64, 59, 55, 50, 45, 40], false, 52, 211, 153),
            new("Acoustic Steel", 25, [64, 59, 55, 50, 45, 40], false, 251, 191, 36),
            new("7-String Guitar", 30, [64, 59, 55, 50, 45, 40, 35], false, 244, 114, 182),
            new("4-String Bass", 34, [43, 38, 33, 28], false, 167, 139, 250),
            new("5-String Bass", 34, [43, 38, 33, 28, 23], false, 139, 92, 246),
            new("Drumkit", 0, [], true, 251, 113, 133),
        };

        TrackTemplate? result = null;
        var win = CreateDialogWindow(owner, "Add Track", 350, 230);
        var root = new StackPanel { Margin = new Thickness(16) };

        var templateCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 10) };
        templateCombo.SetResourceReference(FrameworkElement.StyleProperty, "DarkComboBox");
        templateCombo.ItemsSource = templates.Select(t => t.Name).ToArray();
        templateCombo.SelectedIndex = 0;

        var nameBox = new TextBox { Text = templates[0].Name, Margin = new Thickness(0, 0, 0, 12) };
        nameBox.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");
        templateCombo.SelectionChanged += (_, _) =>
        {
            if (templateCombo.SelectedIndex >= 0) nameBox.Text = templates[templateCombo.SelectedIndex].Name;
        };

        root.Children.Add(Label("Instrument template"));
        root.Children.Add(templateCombo);
        root.Children.Add(Label("Track name"));
        root.Children.Add(nameBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 6, 10, 6) };
        cancel.Click += (_, _) => win.Close();
        var ok = new Button { Content = "Add Track", Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        ok.Click += (_, _) =>
        {
            var chosen = templates[Math.Max(0, templateCombo.SelectedIndex)];
            result = chosen with { Name = string.IsNullOrWhiteSpace(nameBox.Text) ? chosen.Name : nameBox.Text.Trim() };
            win.Close();
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        win.Content = root;
        win.ShowDialog();
        return result;
    }

    private static Window CreateDialogWindow(Window? owner, string title, double width, double height)
    {
        var win = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = StudioTheme.BgPanel,
            Foreground = StudioTheme.TextPrimary,
            FontFamily = StudioTheme.SansFont,
            ShowInTaskbar = false
        };
        win.Resources.MergedDictionaries.Add(StudioTheme.CreateResources());
        return win;
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = StudioTheme.TextMuted,
        Margin = new Thickness(0, 0, 0, 4)
    };
}
