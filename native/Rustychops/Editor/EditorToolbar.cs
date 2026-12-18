using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Rustychops.Editor;

/// <summary>Guitar Pro-style compact top toolbar with centered LCD transport display, view toggles, and zoom controls.</summary>
public sealed class EditorToolbar : Border
{
    public readonly Button SaveButton;
    public readonly Button SaveAndViewButton;
    public readonly Button ExportButton;
    public readonly Button UndoButton;
    public readonly Button RedoButton;
    public readonly Button LibraryButton;

    public readonly Button JumpStartButton;
    public readonly Button PlayButton;
    public readonly Button StopButton;
    public readonly ToggleButton LoopToggle;
    public readonly ToggleButton MetronomeToggle;
    public readonly ToggleButton CountInToggle;
    public readonly ToggleButton AuditionToggle;
    public readonly Button SpeedDownButton;
    public readonly TextBlock SpeedLabel;
    public readonly Button SpeedUpButton;

    public readonly TextBlock LcdTitle;
    public readonly TextBlock LcdMeta;
    public readonly TextBlock LcdPosition;
    public readonly TextBlock LcdTime;

    public readonly ToggleButton PaletteToggle;
    public readonly ToggleButton InspectorToggle;
    public readonly ToggleButton GlobalViewToggle;
    public readonly ToggleButton FretboardToggle;
    public readonly ToggleButton LayoutToggle;
    public readonly ToggleButton MultiTrackToggle;
    public readonly Button ZoomOutButton;
    public readonly TextBlock ZoomLabel;
    public readonly Button ZoomInButton;
    public readonly Button ThemeButton;
    public readonly Button CommandPaletteButton;

    public EditorToolbar()
    {
        Background = StudioTheme.BgPanel;
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(8, 6, 8, 6);
        Margin = new Thickness(0, 0, 0, 8);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // LEFT: File & History actions
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        SaveButton = MakeButton("Save", StudioTheme.Icons.Save, "Save score locally (Ctrl+S)", accent: true);
        SaveAndViewButton = MakeButton("Practice", StudioTheme.Icons.Eye, "Save and open in Practice view");
        ExportButton = MakeButton("Export", StudioTheme.Icons.Download, "Export Guitar Pro 7 (.gp)");
        UndoButton = MakeIconButton(StudioTheme.Icons.Undo, "Undo (Ctrl+Z)");
        RedoButton = MakeIconButton(StudioTheme.Icons.Redo, "Redo (Ctrl+Y)");
        LibraryButton = MakeButton("Library", StudioTheme.Icons.Library, "Back to Library");

        left.Children.Add(SaveButton);
        left.Children.Add(SaveAndViewButton);
        left.Children.Add(ExportButton);
        left.Children.Add(Sep());
        left.Children.Add(UndoButton);
        left.Children.Add(RedoButton);
        left.Children.Add(Sep());
        left.Children.Add(LibraryButton);
        grid.Children.Add(left);

        // CENTER: Guitar Pro LCD Transport Deck
        var center = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        JumpStartButton = MakeIconButton(StudioTheme.Icons.SkipBack, "Jump to measure 1 (Home)");
        PlayButton = MakeButton("▶ Play", null, "Play / Pause from cursor (Space)");
        PlayButton.MinWidth = 68;
        StopButton = MakeButton("■ Stop", null, "Stop playback");
        StopButton.MinWidth = 60;

        LoopToggle = MakeToggle("Loop", StudioTheme.Icons.Repeat, "Loop active bar/selection (L)");
        MetronomeToggle = MakeToggle("Click", StudioTheme.Icons.Hash, "Toggle metronome (M)");
        CountInToggle = MakeToggle("1-2", StudioTheme.Icons.Timer, "Toggle count-in");
        AuditionToggle = MakeToggle("Hear", StudioTheme.Icons.Volume2, "Audition notes as you type frets", isChecked: true);

        // LCD Readout
        LcdTitle = new TextBlock
        {
            Text = "Untitled score",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary,
            MaxWidth = 175,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        LcdMeta = new TextBlock
        {
            Text = "♩= 100 · 4/4",
            FontSize = 10.5,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.Accent
        };
        LcdPosition = new TextBlock
        {
            Text = "M1/8 · B1 · S1",
            FontSize = 10.5,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextSecondary
        };
        LcdTime = new TextBlock
        {
            Text = "00:00",
            FontSize = 10.5,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextMuted,
            Margin = new Thickness(8, 0, 0, 0)
        };

        var lcdTop = new DockPanel();
        DockPanel.SetDock(LcdMeta, Dock.Right);
        lcdTop.Children.Add(LcdMeta);
        lcdTop.Children.Add(LcdTitle);

        var lcdBottom = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(LcdTime, Dock.Right);
        lcdBottom.Children.Add(LcdTime);
        lcdBottom.Children.Add(LcdPosition);

        var lcdStack = new StackPanel();
        lcdStack.Children.Add(lcdTop);
        lcdStack.Children.Add(lcdBottom);

        var lcdBorder = new Border
        {
            Background = StudioTheme.Hex("#090C11"),
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(6, 0, 6, 0),
            MinWidth = 230,
            Child = lcdStack
        };

        SpeedDownButton = MakeCompactTextButton("−", "Decrease playback speed 10%");
        SpeedLabel = new TextBlock
        {
            Text = "100%",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0, 3, 0)
        };
        SpeedUpButton = MakeCompactTextButton("+", "Increase playback speed 10%");

        center.Children.Add(JumpStartButton);
        center.Children.Add(PlayButton);
        center.Children.Add(StopButton);
        center.Children.Add(lcdBorder);
        center.Children.Add(LoopToggle);
        center.Children.Add(MetronomeToggle);
        center.Children.Add(CountInToggle);
        center.Children.Add(AuditionToggle);
        center.Children.Add(Sep());
        center.Children.Add(SpeedDownButton);
        center.Children.Add(SpeedLabel);
        center.Children.Add(SpeedUpButton);

        Grid.SetColumn(center, 1);
        grid.Children.Add(center);

        // RIGHT: View Toggles, Zoom & Command Palette
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        PaletteToggle = MakeToggle(null, StudioTheme.Icons.SidebarLeft, "Edition Palette (F2)", isChecked: true);
        InspectorToggle = MakeToggle(null, StudioTheme.Icons.SidebarRight, "Song & Track Inspector (F5 / F6)", isChecked: true);
        GlobalViewToggle = MakeToggle(null, StudioTheme.Icons.BottomPanel, "Global View Mixer (F8)", isChecked: true);
        FretboardToggle = MakeToggle(null, StudioTheme.Icons.Fretboard, "Virtual Fretboard (Ctrl+F6)", isChecked: false);

        LayoutToggle = MakeToggle("Horiz", null, "Toggle Horizontal vs Page layout");
        MultiTrackToggle = MakeToggle("All", null, "Toggle Multi-track vs Active track view");

        ZoomOutButton = MakeCompactTextButton("−", "Zoom out (Ctrl+-)");
        ZoomLabel = new TextBlock
        {
            Text = "90%",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0, 3, 0)
        };
        ZoomInButton = MakeCompactTextButton("+", "Zoom in (Ctrl++)");

        ThemeButton = MakeIconButton(StudioTheme.Icons.Sun, "Cycle score paper theme (White / Parchment / Dark)");
        CommandPaletteButton = MakeButton("Ctrl+E", StudioTheme.Icons.Search, "Open Command Palette (Ctrl+E)");

        right.Children.Add(PaletteToggle);
        right.Children.Add(InspectorToggle);
        right.Children.Add(GlobalViewToggle);
        right.Children.Add(FretboardToggle);
        right.Children.Add(Sep());
        right.Children.Add(LayoutToggle);
        right.Children.Add(MultiTrackToggle);
        right.Children.Add(Sep());
        right.Children.Add(ZoomOutButton);
        right.Children.Add(ZoomLabel);
        right.Children.Add(ZoomInButton);
        right.Children.Add(ThemeButton);
        right.Children.Add(Sep());
        right.Children.Add(CommandPaletteButton);

        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        Child = grid;
    }

    public void UpdateLcd(ScoreDocument doc, EditorState state, string? timeText = null)
    {
        var score = doc.Score;
        var master = score.MasterBars[state.BarIndex];
        LcdTitle.Text = score.Title + (doc.Dirty ? " *" : "");
        LcdMeta.Text = $"♩={score.Tempo:0} · {master.TimeSignatureNumerator}/{master.TimeSignatureDenominator}";
        LcdPosition.Text = $"M{state.BarIndex + 1}/{score.MasterBars.Count} · B{state.BeatIndex + 1} · S{state.StringIndex + 1} · V{state.VoiceIndex + 1}";
        if (timeText != null) LcdTime.Text = timeText;
        SpeedLabel.Text = $"{Math.Round(state.PlaybackSpeed * 100):0}%";
        ZoomLabel.Text = $"{Math.Round(state.Zoom * 100):0}%";
        UndoButton.IsEnabled = doc.CanUndo;
        RedoButton.IsEnabled = doc.CanRedo;
        PlayButton.Content = state.IsPlaying ? "❚❚ Pause" : "▶ Play";
    }

    private static Border Sep() => new()
    {
        Width = 1,
        Height = 18,
        Background = StudioTheme.BorderSubtle,
        Margin = new Thickness(5, 0, 5, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Button MakeButton(string label, string? icon, string tooltip, bool accent = false)
    {
        object content;
        if (icon != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(StudioTheme.InheritIcon(icon, 13, 1.9));
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            content = sp;
        }
        else
        {
            content = label;
        }

        var btn = new Button
        {
            Content = content,
            ToolTip = tooltip,
            Height = 28,
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(2, 0, 2, 0),
            FontSize = 11.5,
            Focusable = false
        };
        if (accent)
        {
            btn.Background = StudioTheme.Accent;
            btn.Foreground = StudioTheme.BgBase;
            btn.BorderBrush = StudioTheme.Accent;
            btn.FontWeight = FontWeights.SemiBold;
        }
        return btn;
    }

    private static Button MakeIconButton(string icon, string tooltip) => new()
    {
        Content = StudioTheme.InheritIcon(icon, 14, 1.9),
        ToolTip = tooltip,
        Width = 28,
        Height = 28,
        Padding = new Thickness(0),
        Margin = new Thickness(2, 0, 2, 0),
        Focusable = false
    };

    private static Button MakeCompactTextButton(string text, string tooltip) => new()
    {
        Content = text,
        ToolTip = tooltip,
        Width = 22,
        Height = 24,
        Padding = new Thickness(0),
        Margin = new Thickness(1, 0, 1, 0),
        FontSize = 12,
        Focusable = false
    };

    private static ToggleButton MakeToggle(string? label, string? icon, string tooltip, bool isChecked = false)
    {
        object content;
        if (label != null && icon != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(StudioTheme.InheritIcon(icon, 12, 1.9));
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11 });
            content = sp;
        }
        else if (icon != null)
        {
            content = StudioTheme.InheritIcon(icon, 14, 1.9);
        }
        else
        {
            content = label ?? "";
        }

        var tb = new ToggleButton
        {
            Content = content,
            ToolTip = tooltip,
            IsChecked = isChecked,
            Height = 28,
            MinWidth = 28,
            Padding = label != null ? new Thickness(7, 2, 7, 2) : new Thickness(4, 2, 4, 2),
            Margin = new Thickness(2, 0, 2, 0),
            Focusable = false
        };
        tb.SetResourceReference(StyleProperty, "ToolChip");
        return tb;
    }
}
