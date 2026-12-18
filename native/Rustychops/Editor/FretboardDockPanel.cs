using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rustychops.Editor;

/// <summary>Guitar Pro-style interactive Virtual Fretboard (Ctrl+F6): visualizes active beat notes, scale shapes, and supports click-to-enter frets.</summary>
public sealed class FretboardDockPanel : Border
{
    private const int FretCount = 24;
    private readonly Canvas _neckCanvas = new() { Height = 128, Background = Brushes.Transparent, ClipToBounds = true, Cursor = Cursors.Hand };
    private readonly ComboBox _scaleRoot = new() { Width = 64, Height = 24 };
    private readonly ComboBox _scaleMode = new() { Width = 148, Height = 24 };
    private readonly TextBlock _tuningLabel = new() { FontSize = 11, FontFamily = StudioTheme.MonoFont, Foreground = StudioTheme.TextMuted, VerticalAlignment = VerticalAlignment.Center };

    private int[] _tuning = [64, 59, 55, 50, 45, 40];
    private int _capo;
    private int _activeString;
    private readonly Dictionary<int, int> _activeNotes = new(); // uiString -> fret

    private static readonly string[] NoteNames = ["C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"];
    private static readonly (string Name, int[] Intervals)[] Scales =
    [
        ("No scale overlay", []),
        ("Minor Pentatonic", [0, 3, 5, 7, 10]),
        ("Blues Scale", [0, 3, 5, 6, 7, 10]),
        ("Natural Minor (Aeolian)", [0, 2, 3, 5, 7, 8, 10]),
        ("Major (Ionian)", [0, 2, 4, 5, 7, 9, 11]),
        ("Dorian", [0, 2, 3, 5, 7, 9, 10]),
        ("Phrygian Dominant", [0, 1, 4, 5, 7, 8, 10]),
        ("Harmonic Minor", [0, 2, 3, 5, 7, 8, 11]),
    ];

    public event Action<int, int>? FretClicked;

    public FretboardDockPanel()
    {
        Background = StudioTheme.BgPanel;
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(10, 6, 10, 8);
        Margin = new Thickness(0, 6, 0, 0);

        var root = new StackPanel();

        // Top controls bar
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var scaleControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _scaleRoot.SetResourceReference(StyleProperty, "DarkComboBox");
        _scaleRoot.ItemsSource = NoteNames;
        _scaleRoot.SelectedIndex = 4; // E
        _scaleRoot.Margin = new Thickness(0, 0, 6, 0);
        _scaleRoot.SelectionChanged += (_, _) => Redraw();

        _scaleMode.SetResourceReference(StyleProperty, "DarkComboBox");
        _scaleMode.ItemsSource = Scales.Select(s => s.Name).ToArray();
        _scaleMode.SelectedIndex = 0;
        _scaleMode.SelectionChanged += (_, _) => Redraw();

        scaleControls.Children.Add(new TextBlock { Text = "Scale:", FontSize = 11, Foreground = StudioTheme.TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        scaleControls.Children.Add(_scaleRoot);
        scaleControls.Children.Add(_scaleMode);
        DockPanel.SetDock(scaleControls, Dock.Right);
        header.Children.Add(scaleControls);

        var leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftInfo.Children.Add(new TextBlock
        {
            Text = "VIRTUAL FRETBOARD",
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.Accent,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        leftInfo.Children.Add(_tuningLabel);
        leftInfo.Children.Add(new TextBlock
        {
            Text = " · Click any fret to enter or toggle note",
            FontSize = 10.5,
            Foreground = StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(leftInfo);

        root.Children.Add(header);
        root.Children.Add(_neckCanvas);

        _neckCanvas.SizeChanged += (_, _) => Redraw();
        _neckCanvas.MouseLeftButtonDown += OnNeckClick;

        Child = root;
    }

    public void Sync(ScoreDocument doc, EditorState state)
    {
        var staff = doc.Score.Tracks[state.TrackIndex].Staves[state.StaffIndex];
        _tuning = staff.Tuning.Count > 0 ? staff.Tuning.Select(t => (int)t).ToArray() : [64, 59, 55, 50, 45, 40];
        _capo = Math.Clamp((int)staff.Capo, 0, 12);
        _activeString = Math.Clamp(state.StringIndex, 0, _tuning.Length - 1);

        _activeNotes.Clear();
        var voice = doc.Voice(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex);
        var beat = voice.Beats[Math.Clamp(state.BeatIndex, 0, voice.Beats.Count - 1)];
        foreach (var n in beat.Notes)
        {
            int uiStr = _tuning.Length - (int)n.String;
            if (uiStr >= 0 && uiStr < _tuning.Length) _activeNotes[uiStr] = (int)n.Fret;
        }

        _tuningLabel.Text = string.Join(" ", _tuning.Reverse().Select(m => PitchDetector.Describe(440 * Math.Pow(2, (m - 69) / 12.0)).Name))
            + (_capo > 0 ? $" · Capo {_capo}" : "");
        Redraw();
    }

    private void Redraw()
    {
        _neckCanvas.Children.Clear();
        double w = _neckCanvas.ActualWidth;
        double h = _neckCanvas.ActualHeight;
        if (w < 60 || h < 40 || _tuning.Length == 0) return;

        double leftPad = 38;
        double rightPad = 12;
        double topPad = 18;
        double bottomPad = 16;
        double usableW = Math.Max(40, w - leftPad - rightPad);
        double usableH = Math.Max(30, h - topPad - bottomPad);
        int strings = _tuning.Length;
        double fretW = usableW / (FretCount + 1); // slot 0 = open string, 1..24 = frets
        double strStep = strings > 1 ? usableH / (strings - 1) : 0;

        // Rosewood fretboard wood background
        var board = new Rectangle
        {
            Width = usableW - fretW,
            Height = usableH + 14,
            Fill = StudioTheme.Hex("#1A1614"),
            Stroke = StudioTheme.Hex("#33FFFFFF"),
            StrokeThickness = 1,
            RadiusX = 3,
            RadiusY = 3
        };
        Canvas.SetLeft(board, leftPad + fretW);
        Canvas.SetTop(board, topPad - 7);
        _neckCanvas.Children.Add(board);

        // Fret wires & fret numbers + inlays
        int[] singleInlays = [3, 5, 7, 9, 15, 17, 19, 21];
        int[] doubleInlays = [12, 24];
        for (int f = 0; f <= FretCount; f++)
        {
            double x = leftPad + (f + 1) * fretW;
            var wire = new Line
            {
                X1 = x, X2 = x,
                Y1 = topPad - 7, Y2 = topPad + usableH + 7,
                Stroke = f == 0 ? StudioTheme.TextPrimary : (f == _capo ? StudioTheme.Amber : StudioTheme.Hex("#38FFFFFF")),
                StrokeThickness = f == 0 ? 3.5 : (f == _capo ? 4.0 : 1.1)
            };
            _neckCanvas.Children.Add(wire);

            double centerX = leftPad + f * fretW + fretW / 2;
            if (f == 0 || f % 2 == 1 || f == 12 || f == 24)
            {
                var lbl = new TextBlock
                {
                    Text = f.ToString(),
                    FontSize = 9,
                    FontFamily = StudioTheme.MonoFont,
                    Foreground = f is 3 or 5 or 7 or 9 or 12 or 15 or 17 or 19 or 24 ? StudioTheme.TextSecondary : StudioTheme.TextDim
                };
                Canvas.SetLeft(lbl, centerX - 5);
                Canvas.SetTop(lbl, 1);
                _neckCanvas.Children.Add(lbl);
            }

            if (singleInlays.Contains(f))
                DrawInlay(centerX, topPad + usableH / 2);
            else if (doubleInlays.Contains(f))
            {
                DrawInlay(centerX, topPad + usableH * 0.28);
                DrawInlay(centerX, topPad + usableH * 0.72);
            }
        }

        // Scale overlay
        int scaleIdx = Math.Max(0, _scaleMode.SelectedIndex);
        int rootPc = Math.Max(0, _scaleRoot.SelectedIndex);
        int[] scaleIntervals = Scales[scaleIdx].Intervals;

        // Strings (high string on top, matching tablature!)
        for (int s = 0; s < strings; s++)
        {
            double y = topPad + s * strStep;
            double thickness = 1.0 + (s / (double)Math.Max(1, strings - 1)) * 1.8;
            var strLine = new Line
            {
                X1 = leftPad + fretW, X2 = leftPad + usableW,
                Y1 = y, Y2 = y,
                Stroke = s == _activeString ? StudioTheme.Accent : StudioTheme.Hex("#88CBD5E1"),
                StrokeThickness = s == _activeString ? thickness + 0.6 : thickness
            };
            _neckCanvas.Children.Add(strLine);

            // Open string pitch label on left
            var openName = PitchDetector.Describe(440 * Math.Pow(2, (_tuning[s] - 69) / 12.0)).Name;
            var strLbl = new TextBlock
            {
                Text = openName,
                FontSize = 10,
                FontFamily = StudioTheme.MonoFont,
                FontWeight = s == _activeString ? FontWeights.Bold : FontWeights.Normal,
                Foreground = s == _activeString ? StudioTheme.Accent : StudioTheme.TextMuted
            };
            Canvas.SetLeft(strLbl, 4);
            Canvas.SetTop(strLbl, y - 7);
            _neckCanvas.Children.Add(strLbl);

            // Scale dots
            if (scaleIntervals.Length > 0)
            {
                for (int f = 0; f <= FretCount; f++)
                {
                    int pc = (_tuning[s] + _capo + f) % 12;
                    int rel = (pc - rootPc + 12) % 12;
                    if (!scaleIntervals.Contains(rel)) continue;
                    double cx = leftPad + f * fretW + fretW / 2;
                    bool isRoot = rel == 0;
                    var dot = new Ellipse
                    {
                        Width = isRoot ? 11 : 8,
                        Height = isRoot ? 11 : 8,
                        Fill = isRoot ? StudioTheme.Hex("#55FBBF24") : StudioTheme.Hex("#4438BDF8"),
                        Stroke = isRoot ? StudioTheme.Amber : StudioTheme.Hex("#8838BDF8"),
                        StrokeThickness = 1
                    };
                    Canvas.SetLeft(dot, cx - dot.Width / 2);
                    Canvas.SetTop(dot, y - dot.Height / 2);
                    _neckCanvas.Children.Add(dot);
                }
            }

            // Active beat note dot
            if (_activeNotes.TryGetValue(s, out int activeFret) && activeFret >= 0 && activeFret <= FretCount)
            {
                double cx = leftPad + activeFret * fretW + fretW / 2;
                var pill = new Border
                {
                    Width = 18,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Background = s == _activeString ? StudioTheme.Accent : StudioTheme.Hex("#38BDF8"),
                    BorderBrush = StudioTheme.BgBase,
                    BorderThickness = new Thickness(1.2),
                    Child = new TextBlock
                    {
                        Text = activeFret.ToString(),
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = StudioTheme.BgBase,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Canvas.SetLeft(pill, cx - 9);
                Canvas.SetTop(pill, y - 8);
                _neckCanvas.Children.Add(pill);
            }
        }
    }

    private void DrawInlay(double cx, double cy)
    {
        var dot = new Ellipse { Width = 7, Height = 7, Fill = StudioTheme.Hex("#38FFFFFF") };
        Canvas.SetLeft(dot, cx - 3.5);
        Canvas.SetTop(dot, cy - 3.5);
        _neckCanvas.Children.Add(dot);
    }

    private void OnNeckClick(object sender, MouseButtonEventArgs e)
    {
        double w = _neckCanvas.ActualWidth;
        double h = _neckCanvas.ActualHeight;
        if (w < 60 || h < 40 || _tuning.Length == 0) return;

        var pt = e.GetPosition(_neckCanvas);
        double leftPad = 38, rightPad = 12, topPad = 18, bottomPad = 16;
        double usableW = Math.Max(40, w - leftPad - rightPad);
        double usableH = Math.Max(30, h - topPad - bottomPad);
        double fretW = usableW / (FretCount + 1);
        double strStep = _tuning.Length > 1 ? usableH / (_tuning.Length - 1) : 1;

        int fret = Math.Clamp((int)Math.Floor((pt.X - leftPad) / fretW), 0, FretCount);
        int uiString = Math.Clamp((int)Math.Round((pt.Y - topPad) / strStep), 0, _tuning.Length - 1);
        FretClicked?.Invoke(uiString, fret);
    }
}
