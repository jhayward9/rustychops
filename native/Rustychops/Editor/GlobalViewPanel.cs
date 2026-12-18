using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Rustychops.Editor;

/// <summary>Guitar Pro-style bottom Global View (F8): multi-track mixer (S/M/Vol/+Track), section ruler, and measure matrix.</summary>
public sealed class GlobalViewPanel : Border
{
    private readonly StackPanel _rows = new();
    private readonly TextBlock _summary = new() { FontSize = 11, Foreground = StudioTheme.TextMuted, VerticalAlignment = VerticalAlignment.Center };

    public event Action<int>? TrackSelected;
    public event Action<int, int>? TrackMeasureSelected;
    public event Action<int, bool>? TrackMuteToggled;
    public event Action<int, bool>? TrackSoloToggled;
    public event Action<int, int>? TrackVolumeChanged;
    public event Action? AddTrackRequested;
    public event Action? AddMeasureRequested;

    public GlobalViewPanel()
    {
        Background = StudioTheme.BgPanel;
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(8, 6, 8, 6);
        Margin = new Thickness(0, 6, 0, 0);
        MaxHeight = 175;

        var layout = new DockPanel();

        // Top mini header bar
        var header = new DockPanel { Margin = new Thickness(2, 0, 2, 5) };
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var addTrackBtn = new Button { Content = "+ Track", Height = 22, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, 4, 0), FontSize = 11, Focusable = false };
        addTrackBtn.Click += (_, _) => AddTrackRequested?.Invoke();
        var addBarBtn = new Button { Content = "+ Bar", Height = 22, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0), FontSize = 11, Focusable = false };
        addBarBtn.Click += (_, _) => AddMeasureRequested?.Invoke();
        rightBtns.Children.Add(addTrackBtn);
        rightBtns.Children.Add(addBarBtn);
        DockPanel.SetDock(rightBtns, Dock.Right);
        header.Children.Add(rightBtns);

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "GLOBAL VIEW",
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.Accent,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        titleStack.Children.Add(_summary);
        header.Children.Add(titleStack);

        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var scroll = new ScrollViewer
        {
            Content = _rows,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        layout.Children.Add(scroll);
        Child = layout;
    }

    public void Refresh(ScoreDocument doc, EditorState state)
    {
        var score = doc.Score;
        _summary.Text = $"{score.Tracks.Count} track{(score.Tracks.Count == 1 ? "" : "s")} · {score.MasterBars.Count} bars";
        _rows.Children.Clear();

        const double mixerWidth = 248;
        const double cellW = 34;

        // Ruler row: section markers + bar numbers
        var ruler = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
        ruler.Children.Add(new Border
        {
            Width = mixerWidth,
            Child = new TextBlock { Text = "TRACK / MIXER", FontSize = 9.5, Foreground = StudioTheme.TextDim, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 1) }
        });
        for (int b = 0; b < score.MasterBars.Count; b++)
        {
            var mb = score.MasterBars[b];
            string? sec = !string.IsNullOrWhiteSpace(mb.Section?.Text) ? mb.Section!.Text : !string.IsNullOrWhiteSpace(mb.Section?.Marker) ? mb.Section!.Marker : null;
            string rep = (mb.IsRepeatStart ? "|:" : "") + (mb.IsRepeatEnd ? $":|{mb.RepeatCount}" : "");
            var cell = new StackPanel { Width = cellW, Margin = new Thickness(1, 0, 1, 0) };
            if (sec != null)
            {
                cell.Children.Add(new Border
                {
                    Background = StudioTheme.AccentMuted,
                    BorderBrush = StudioTheme.AccentBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(2, 0, 2, 0),
                    Child = new TextBlock { Text = sec, FontSize = 8.5, Foreground = StudioTheme.Accent, TextTrimming = TextTrimming.CharacterEllipsis }
                });
            }
            cell.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(rep) ? (b + 1).ToString() : $"{b + 1}{rep}",
                FontSize = 9.5,
                FontFamily = StudioTheme.MonoFont,
                Foreground = b == state.BarIndex ? StudioTheme.Accent : StudioTheme.TextDim,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            ruler.Children.Add(cell);
        }
        _rows.Children.Add(ruler);

        // Track rows
        for (int t = 0; t < score.Tracks.Count; t++)
        {
            int trackIdx = t;
            var track = score.Tracks[t];
            bool isSelectedTrack = t == state.TrackIndex;
            var trackBrush = new SolidColorBrush(Color.FromRgb((byte)Math.Clamp(track.Color.R, 40, 255), (byte)Math.Clamp(track.Color.G, 40, 255), (byte)Math.Clamp(track.Color.B, 40, 255)));

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };

            // Mixer header cell
            var mixer = new Grid { Width = mixerWidth - 6, Margin = new Thickness(0, 0, 6, 0) };
            mixer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            mixer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mixer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mixer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mixer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

            var colorBar = new Border { Background = trackBrush, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 2) };
            mixer.Children.Add(colorBar);

            var nameBtn = new Button
            {
                Content = track.Name,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(7, 2, 4, 2),
                Margin = new Thickness(3, 0, 3, 0),
                Height = 26,
                FontSize = 11,
                Focusable = false,
                Background = isSelectedTrack ? StudioTheme.AccentMuted : StudioTheme.BgElevated,
                BorderBrush = isSelectedTrack ? StudioTheme.AccentBorder : StudioTheme.BorderSubtle,
                Foreground = isSelectedTrack ? StudioTheme.Accent : StudioTheme.TextPrimary
            };
            nameBtn.Click += (_, _) => TrackSelected?.Invoke(trackIdx);
            Grid.SetColumn(nameBtn, 1);
            mixer.Children.Add(nameBtn);

            var solo = new ToggleButton { Content = "S", Width = 24, Height = 24, Margin = new Thickness(1, 0, 1, 0), IsChecked = track.PlaybackInfo.IsSolo, ToolTip = "Solo track", Focusable = false };
            solo.SetResourceReference(StyleProperty, "SoloChip");
            solo.Click += (_, _) => TrackSoloToggled?.Invoke(trackIdx, solo.IsChecked == true);
            Grid.SetColumn(solo, 2);
            mixer.Children.Add(solo);

            var mute = new ToggleButton { Content = "M", Width = 24, Height = 24, Margin = new Thickness(1, 0, 3, 0), IsChecked = track.PlaybackInfo.IsMute, ToolTip = "Mute track", Focusable = false };
            mute.SetResourceReference(StyleProperty, "MuteChip");
            mute.Click += (_, _) => TrackMuteToggled?.Invoke(trackIdx, mute.IsChecked == true);
            Grid.SetColumn(mute, 3);
            mixer.Children.Add(mute);

            var vol = new Slider { Minimum = 0, Maximum = 16, Value = Math.Clamp(track.PlaybackInfo.Volume, 0, 16), IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Track volume", Focusable = false };
            vol.SetResourceReference(StyleProperty, "StudioSlider");
            vol.PreviewMouseLeftButtonUp += (_, _) => TrackVolumeChanged?.Invoke(trackIdx, (int)vol.Value);
            Grid.SetColumn(vol, 4);
            mixer.Children.Add(vol);

            row.Children.Add(mixer);

            // Measure cells
            for (int b = 0; b < score.MasterBars.Count; b++)
            {
                int barIdx = b;
                bool isCurrent = isSelectedTrack && b == state.BarIndex;
                bool hasNotes = track.Staves.Any(s => b < s.Bars.Count && s.Bars[b].Voices.Any(v => v.Beats.Any(beat => beat.Notes.Count > 0)));
                var rhythm = b < track.Staves[0].Bars.Count ? doc.GetBarRhythmState(t, 0, b, 0) : BarRhythmState.Complete;

                Brush cellBg = isCurrent
                    ? StudioTheme.Accent
                    : rhythm == BarRhythmState.Overfull
                        ? StudioTheme.Hex("#44FB7185")
                        : hasNotes
                            ? StudioTheme.Hex("#2838BDF8")
                            : StudioTheme.BgBase;

                Brush cellBorder = isCurrent
                    ? StudioTheme.Accent
                    : rhythm == BarRhythmState.Overfull
                        ? StudioTheme.Rose
                        : StudioTheme.BorderSubtle;

                var cellBtn = new Button
                {
                    Width = cellW,
                    Height = 24,
                    Padding = new Thickness(0),
                    Margin = new Thickness(1, 1, 1, 1),
                    Background = cellBg,
                    BorderBrush = cellBorder,
                    Foreground = isCurrent ? StudioTheme.BgBase : (hasNotes ? StudioTheme.TextPrimary : StudioTheme.TextDim),
                    FontSize = 10,
                    FontFamily = StudioTheme.MonoFont,
                    Content = hasNotes ? "▪" : "·",
                    Focusable = false,
                    ToolTip = $"{track.Name} · Measure {b + 1} · {score.MasterBars[b].TimeSignatureNumerator}/{score.MasterBars[b].TimeSignatureDenominator}" + (rhythm == BarRhythmState.Overfull ? " (Overfull)" : "")
                };
                cellBtn.Click += (_, _) => TrackMeasureSelected?.Invoke(trackIdx, barIdx);
                row.Children.Add(cellBtn);
            }

            _rows.Children.Add(row);
        }
    }
}
