using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using AlphaTab.Synth;
using ScoreView = AlphaTab.Wpf.AlphaTab;

namespace Rustychops.Editor;

/// <summary>
/// Hosts the AlphaTab Skia score canvas with a Guitar Pro-style paper-on-desk backdrop,
/// string-accurate WPF editing caret overlay, range selection highlight, bar rhythm error tinting,
/// live playback cursor sync, and direct (Beat, String) mouse hit-testing.
/// </summary>
public sealed class ScoreCanvasHost : Border
{
    private readonly ScoreView _notation = new();
    private readonly Border _paperFrame;
    private readonly Canvas _overlay = new() { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Tag = "rc-editor-overlay" };
    private readonly Rectangle _playheadLine = new() { Width = 2.5, Fill = StudioTheme.Hex("#C8E84E"), IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    private Score? _renderedScore;
    private int _renderedTrack = -1;
    private bool _renderedMultiTrack;
    private bool _renderedHorizontal;
    private double _renderedZoom = -1;
    private ScorePaperTheme _renderedTheme = ScorePaperTheme.White;

    private bool _notationInitialized;
    private bool _notationRendered;
    private bool _overlayAttached;
    private ScrollViewer? _scrollViewer;
    private double _savedVerticalOffset;
    private double _savedHorizontalOffset;
    private bool _restoreScrollPending;
    private bool _isDraggingSelection;

    private ScoreDocument? _document;
    private EditorState? _state;

    public bool NotationReady => _notationRendered && _notation.Api?.Score != null;
    public AlphaTabApiBase<ScoreView>? NotationApi => _notation.Api;

    public event Action<int, int, int, int, int, int, bool>? BeatStringClicked;
    public event Action<int, int>? BeatDragSelected;
    public event Action<double>? ZoomRequested;

    public ScoreCanvasHost()
    {
        Background = StudioTheme.Hex("#151922");
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(12, 10, 12, 10);
        ClipToBounds = true;

        var settings = new Settings();
        settings.Core.Engine = "skia";
        settings.Core.UseWorkers = false;
        settings.Core.IncludeNoteBounds = true;
        settings.Display.Scale = 0.90;
        settings.Player.PlayerMode = PlayerMode.Disabled;
        settings.Player.EnableCursor = false;
        settings.Player.EnableUserInteraction = false;
#pragma warning disable CS0618
        settings.Display.StaveProfile = StaveProfile.ScoreTab;
#pragma warning restore CS0618

        _notation.Settings = settings;
        _notation.Background = Brushes.White;
        _notation.Foreground = Brushes.Black;
        _notation.SelectionFill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(42, 200, 232, 78));
        _notation.Focusable = true;

        _notation.Loaded += (_, _) => Dispatcher.BeginInvoke(InitializeNotation, DispatcherPriority.ContextIdle);
        _notation.LayoutUpdated += (_, _) =>
        {
            if (_notation.IsVisible && _notation.Api != null && !_notationInitialized)
                Dispatcher.BeginInvoke(InitializeNotation, DispatcherPriority.ContextIdle);
        };
        _notation.IsVisibleChanged += (_, _) =>
        {
            if (_notation.IsVisible)
                Dispatcher.BeginInvoke(() => { InitializeNotation(); RenderIfNeeded(force: false); }, DispatcherPriority.ContextIdle);
        };

        _notation.PreviewMouseLeftButtonDown += OnNotationMouseDown;
        _notation.PreviewMouseMove += OnNotationMouseMove;
        _notation.PreviewMouseLeftButtonUp += (_, _) => _isDraggingSelection = false;
        _notation.PreviewMouseWheel += OnNotationMouseWheel;

        _paperFrame = new Border
        {
            Background = Brushes.White,
            BorderBrush = StudioTheme.Hex("#28FFFFFF"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = _notation
        };
        Child = _paperFrame;
    }

    public void FocusCanvas() => _notation.Focus();

    public void Bind(ScoreDocument document, EditorState state)
    {
        _document = document;
        _state = state;
        ApplyPaperTheme(state.PaperTheme);
        RenderIfNeeded(force: false);
    }

    public void InvalidateAndRender(bool force = false)
    {
        if (_state != null) ApplyPaperTheme(_state.PaperTheme);
        RenderIfNeeded(force);
    }

    public void RedrawOverlay()
    {
        if (_document == null || _state == null || !_notationRendered || _notation.Api?.BoundsLookup == null) return;
        EnsureOverlayAttached();
        DrawEditorOverlays();
    }

    public void UpdatePlayhead(double currentTick)
    {
        if (!_notationRendered || _notation.Api?.BoundsLookup == null || _notation.Api.Score == null || _state == null)
        {
            _playheadLine.Visibility = Visibility.Collapsed;
            return;
        }
        EnsureOverlayAttached();
        var score = _notation.Api.Score;
        int trackIdx = Math.Clamp(_state.TrackIndex, 0, score.Tracks.Count - 1);
        var staff = score.Tracks[trackIdx].Staves[Math.Clamp(_state.StaffIndex, 0, score.Tracks[trackIdx].Staves.Count - 1)];
        Beat? activeBeat = null;
        foreach (var bar in staff.Bars)
        {
            if (bar.MasterBar.Start > currentTick) break;
            var voice = bar.Voices[Math.Clamp(_state.VoiceIndex, 0, bar.Voices.Count - 1)];
            foreach (var b in voice.Beats)
            {
                double start = b.AbsolutePlaybackStart;
                double end = start + b.PlaybackDuration;
                if (currentTick >= start && currentTick <= end + 1)
                {
                    activeBeat = b;
                    break;
                }
            }
        }
        if (activeBeat == null) return;
        var bb = _notation.Api.BoundsLookup.FindBeat(activeBeat);
        if (bb == null) return;
        double progress = activeBeat.PlaybackDuration > 0
            ? Math.Clamp((currentTick - activeBeat.AbsolutePlaybackStart) / activeBeat.PlaybackDuration, 0, 1)
            : 0;
        double x = bb.VisualBounds.X + progress * Math.Max(12, bb.VisualBounds.W);
        double y = bb.BarBounds.VisualBounds.Y;
        double h = Math.Max(30, bb.BarBounds.VisualBounds.H);
        Canvas.SetLeft(_playheadLine, x);
        Canvas.SetTop(_playheadLine, y);
        _playheadLine.Height = h;
        _playheadLine.Visibility = Visibility.Visible;
        ScrollRectIntoView(x, y, 20, h);
    }

    public void HidePlayhead() => _playheadLine.Visibility = Visibility.Collapsed;

    private void InitializeNotation()
    {
        if (_notationInitialized || _notation.Api == null) return;
        _notationInitialized = true;
        _notation.Api.Settings.Player.EnableCursor = true;
        _notation.Api.Settings.Player.EnableUserInteraction = true;
        _notation.Api.UpdateSettings();

        _notation.Api.RenderFinished.On(_ => Dispatcher.BeginInvoke(() =>
        {
            _notationRendered = true;
            EnsureOverlayAttached();
            if (_restoreScrollPending && _scrollViewer != null)
            {
                _scrollViewer.ScrollToVerticalOffset(_savedVerticalOffset);
                _scrollViewer.ScrollToHorizontalOffset(_savedHorizontalOffset);
                _restoreScrollPending = false;
            }
            DrawEditorOverlays();
        }));
        RenderIfNeeded(force: true);
    }

    private FrameworkElement? ResolveCanvasControl()
    {
        if (_notation.Api?.CanvasElement is { } container)
        {
            var prop = container.GetType().GetProperty("Control");
            if (prop?.GetValue(container) is FrameworkElement fe) return fe;
        }
        return FindVisualDescendant<Canvas>(_notation, c => Equals(c.Tag, "at-cursors"));
    }

    private void EnsureOverlayAttached()
    {
        var canvasControl = ResolveCanvasControl();
        if (canvasControl?.Parent is not Panel parentPanel) return;

        if (!_overlayAttached || !parentPanel.Children.Contains(_overlay))
        {
            if (_overlay.Parent is Panel oldParent) oldParent.Children.Remove(_overlay);
            parentPanel.Children.Add(_overlay);
            Panel.SetZIndex(_overlay, 50);
            _overlayAttached = true;
        }
        if (!_overlay.Children.Contains(_playheadLine))
            _overlay.Children.Add(_playheadLine);

        _scrollViewer ??= FindAncestor<ScrollViewer>(canvasControl);
    }

    private void ApplyPaperTheme(ScorePaperTheme theme)
    {
        if (_renderedTheme == theme && _notation.Api != null) return;
        switch (theme)
        {
            case ScorePaperTheme.White:
                _paperFrame.Background = Brushes.White;
                _notation.Background = Brushes.White;
                _notation.Foreground = Brushes.Black;
                break;
            case ScorePaperTheme.Parchment:
                _paperFrame.Background = StudioTheme.ScorePaperBg;
                _notation.Background = StudioTheme.ScorePaperBg;
                _notation.Foreground = Brushes.Black;
                break;
            case ScorePaperTheme.Dark:
                _paperFrame.Background = StudioTheme.ScoreDarkBg;
                _notation.Background = StudioTheme.ScoreDarkBg;
                _notation.Foreground = StudioTheme.TextPrimary;
                break;
        }
    }

    private void RenderIfNeeded(bool force)
    {
        if (!_notationInitialized || _document == null || _state == null || !_notation.IsVisible || _notation.ActualWidth < 1) return;

        bool settingsChanged =
            force ||
            _renderedMultiTrack != _state.MultiTrackView ||
            _renderedHorizontal != _state.HorizontalLayout ||
            Math.Abs(_renderedZoom - _state.Zoom) > 0.005 ||
            _renderedTheme != _state.PaperTheme;

        if (!settingsChanged && ReferenceEquals(_renderedScore, _document.Score) && _renderedTrack == _state.TrackIndex)
        {
            DrawEditorOverlays();
            return;
        }

        if (_scrollViewer != null)
        {
            _savedVerticalOffset = _scrollViewer.VerticalOffset;
            _savedHorizontalOffset = _scrollViewer.HorizontalOffset;
            _restoreScrollPending = true;
        }

        var api = _notation.Api!;
        api.Settings.Display.Scale = _state.Zoom;
        api.Settings.Display.LayoutMode = _state.HorizontalLayout ? LayoutMode.Horizontal : LayoutMode.Page;
        ConfigureScoreColors(api.Settings.Display.Resources, _state.PaperTheme);
        api.UpdateSettings();

        // Reuse cached encoded GP7 bytes from ScoreDocument instead of re-encoding on every render!
        var preview = AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(_document.CurrentBytes, new Settings());
        foreach (var track in preview.Tracks)
            foreach (var staff in track.Staves)
            {
                if (!staff.ShowStandardNotation && !staff.ShowTablature && !staff.ShowSlash)
                {
                    staff.ShowStandardNotation = true;
                    staff.ShowTablature = true;
                }
            }

        _renderedScore = _document.Score;
        _renderedTrack = _state.TrackIndex;
        _renderedMultiTrack = _state.MultiTrackView;
        _renderedHorizontal = _state.HorizontalLayout;
        _renderedZoom = _state.Zoom;
        _renderedTheme = _state.PaperTheme;
        _notationRendered = false;

        double[] tracksToRender = _state.MultiTrackView
            ? Enumerable.Range(0, preview.Tracks.Count).Select(i => (double)i).ToArray()
            : [(double)_state.TrackIndex];

        api.RenderScore(preview, tracksToRender, null!);
    }

    private static void ConfigureScoreColors(RenderingResources res, ScorePaperTheme theme)
    {
        if (theme == ScorePaperTheme.Dark)
        {
            res.MainGlyphColor = new AlphaTab.Model.Color(236, 240, 245, 255);
            res.SecondaryGlyphColor = new AlphaTab.Model.Color(156, 168, 186, 255);
            res.StaffLineColor = new AlphaTab.Model.Color(74, 86, 104, 255);
            res.BarSeparatorColor = new AlphaTab.Model.Color(102, 114, 134, 255);
            res.ScoreInfoColor = new AlphaTab.Model.Color(243, 245, 248, 255);
            res.BarNumberColor = new AlphaTab.Model.Color(200, 232, 78, 255);
        }
        else
        {
            res.MainGlyphColor = new AlphaTab.Model.Color(0, 0, 0, 255);
            res.SecondaryGlyphColor = new AlphaTab.Model.Color(0, 0, 0, 128);
            res.StaffLineColor = new AlphaTab.Model.Color(165, 165, 165, 255);
            res.BarSeparatorColor = new AlphaTab.Model.Color(34, 34, 17, 255);
            res.ScoreInfoColor = new AlphaTab.Model.Color(0, 0, 0, 255);
            res.BarNumberColor = new AlphaTab.Model.Color(200, 0, 0, 255);
        }
    }

    private void DrawEditorOverlays()
    {
        _overlay.Children.Clear();
        _overlay.Children.Add(_playheadLine);

        var api = _notation.Api;
        if (api?.Score == null || api.BoundsLookup == null || _document == null || _state == null) return;

        var score = api.Score;
        int trackIdx = Math.Clamp(_state.TrackIndex, 0, score.Tracks.Count - 1);
        var track = score.Tracks[trackIdx];
        int staffIdx = Math.Clamp(_state.StaffIndex, 0, track.Staves.Count - 1);
        var staff = track.Staves[staffIdx];
        int barIdx = Math.Clamp(_state.BarIndex, 0, staff.Bars.Count - 1);

        // 1. Bar completeness visual indicators (red = overfull, subtle amber = incomplete)
        for (int b = 0; b < staff.Bars.Count; b++)
        {
            var rhythm = _document.GetBarRhythmState(trackIdx, staffIdx, b, Math.Min(_state.VoiceIndex, staff.Bars[b].Voices.Count - 1));
            if (rhythm == BarRhythmState.Complete) continue;
            var mb = api.BoundsLookup.FindMasterBarByIndex(b);
            if (mb == null) continue;
            var fill = rhythm == BarRhythmState.Overfull
                ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(34, 244, 63, 94))
                : new SolidColorBrush(System.Windows.Media.Color.FromArgb(18, 251, 191, 36));
            var barRect = new Rectangle
            {
                Width = Math.Max(4, mb.VisualBounds.W),
                Height = Math.Max(10, mb.VisualBounds.H),
                Fill = fill,
                Stroke = rhythm == BarRhythmState.Overfull ? StudioTheme.Rose : null,
                StrokeThickness = rhythm == BarRhythmState.Overfull ? 1.2 : 0,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(barRect, mb.VisualBounds.X);
            Canvas.SetTop(barRect, mb.VisualBounds.Y);
            _overlay.Children.Add(barRect);
        }

        // 2. Active bar subtle backdrop
        var bar = staff.Bars[barIdx];
        int voiceIdx = Math.Clamp(_state.VoiceIndex, 0, bar.Voices.Count - 1);
        var voice = bar.Voices[voiceIdx];
        int beatIdx = Math.Clamp(_state.BeatIndex, 0, voice.Beats.Count - 1);
        var activeBeat = voice.Beats[beatIdx];
        var activeBeatBounds = api.BoundsLookup.FindBeat(activeBeat);
        if (activeBeatBounds == null) return;

        var barVisual = activeBeatBounds.BarBounds.VisualBounds;
        var activeBarHighlight = new Rectangle
        {
            Width = Math.Max(8, barVisual.W),
            Height = Math.Max(16, barVisual.H),
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(14, 200, 232, 78)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(activeBarHighlight, barVisual.X);
        Canvas.SetTop(activeBarHighlight, barVisual.Y);
        _overlay.Children.Add(activeBarHighlight);

        // 3. Range selection highlight (if Shift+Arrows or drag active)
        var selectedIndices = _state.SelectedBeatIndicesInCurrentBar(voice.Beats.Count);
        if (selectedIndices.Length > 1)
        {
            foreach (var idx in selectedIndices)
            {
                var sb = api.BoundsLookup.FindBeat(voice.Beats[idx]);
                if (sb == null) continue;
                var selRect = new Rectangle
                {
                    Width = Math.Max(12, sb.VisualBounds.W),
                    Height = Math.Max(16, sb.BarBounds.VisualBounds.H),
                    Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 56, 189, 248)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(selRect, sb.VisualBounds.X);
                Canvas.SetTop(selRect, sb.BarBounds.VisualBounds.Y);
                _overlay.Children.Add(selRect);
            }
        }

        // 4. Vertical beat column band
        double beatX = activeBeatBounds.OnNotesX > 0 ? activeBeatBounds.OnNotesX : activeBeatBounds.VisualBounds.X + activeBeatBounds.VisualBounds.W * 0.4;
        double caretW = Math.Max(22 * _state.Zoom, 18);
        var beatBand = new Rectangle
        {
            Width = caretW,
            Height = Math.Max(20, barVisual.H),
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(24, 200, 232, 78)),
            RadiusX = 3,
            RadiusY = 3,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(beatBand, beatX - caretW / 2);
        Canvas.SetTop(beatBand, barVisual.Y);
        _overlay.Children.Add(beatBand);

        // 5. String-accurate rectangular editing caret (Guitar Pro signature box!)
        int stringCount = Math.Max(1, staff.Tuning.Count);
        var (tabTop, tabStep) = EstimateTablatureGeometry(staff, activeBeatBounds);
        int clampedStr = Math.Clamp(_state.StringIndex, 0, stringCount - 1);
        double caretH = Math.Max(tabStep * 1.18, 12);
        double caretY = tabTop + clampedStr * tabStep - caretH / 2;

        // If the active beat already has a rendered note on this string, snap Y directly to its NoteHeadBounds!
        int internalStr = stringCount - clampedStr;
        if (activeBeatBounds.Notes != null)
        {
            var noteBounds = activeBeatBounds.Notes.FirstOrDefault(nb => (int)nb.Note.String == internalStr);
            if (noteBounds != null && noteBounds.NoteHeadBounds.H > 0)
            {
                caretY = noteBounds.NoteHeadBounds.Y + noteBounds.NoteHeadBounds.H / 2 - caretH / 2;
            }
        }

        var voiceBrush = _state.ActiveVoiceBrush;
        var caretFillColor = voiceBrush is SolidColorBrush scb
            ? System.Windows.Media.Color.FromArgb(72, scb.Color.R, scb.Color.G, scb.Color.B)
            : System.Windows.Media.Color.FromArgb(72, 200, 232, 78);

        var caret = new Rectangle
        {
            Width = caretW,
            Height = caretH,
            Fill = new SolidColorBrush(caretFillColor),
            Stroke = voiceBrush,
            StrokeThickness = 1.8,
            RadiusX = 3,
            RadiusY = 3,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(caret, beatX - caretW / 2);
        Canvas.SetTop(caret, caretY);
        _overlay.Children.Add(caret);
    }

    private (double TabTop, double TabStep) EstimateTablatureGeometry(Staff staff, BeatBounds beatBounds)
    {
        int stringCount = Math.Max(1, staff.Tuning.Count);
        double scale = _state?.Zoom ?? 0.90;
        double defaultStep = 10.0 * scale;

        // Try calibrating directly from any rendered notes in this bar or staff system first!
        var barNotes = beatBounds.BarBounds.Beats
            .Where(b => b.Notes != null)
            .SelectMany(b => b.Notes!)
            .Where(nb => nb.Note.String >= 1 && nb.Note.String <= stringCount && nb.NoteHeadBounds.H > 0)
            .ToList();

        if (barNotes.Count >= 2)
        {
            var distinct = barNotes
                .GroupBy(n => (int)n.Note.String)
                .Select(g => (UiIndex: stringCount - g.Key, CenterY: g.Average(x => x.NoteHeadBounds.Y + x.NoteHeadBounds.H / 2)))
                .OrderBy(p => p.UiIndex)
                .ToList();
            if (distinct.Count >= 2)
            {
                var first = distinct[0];
                var last = distinct[^1];
                double step = (last.CenterY - first.CenterY) / (last.UiIndex - first.UiIndex);
                if (step > 4 && step < 40)
                {
                    double top = first.CenterY - first.UiIndex * step;
                    return (top, step);
                }
            }
        }
        else if (barNotes.Count == 1)
        {
            var only = barNotes[0];
            int uiIdx = stringCount - (int)only.Note.String;
            double centerY = only.NoteHeadBounds.Y + only.NoteHeadBounds.H / 2;
            return (centerY - uiIdx * defaultStep, defaultStep);
        }

        // Fallback when bar has only rests:
        // AlphaTab places standard notation above and tablature in the lower band of BarBounds.
        var rb = beatBounds.BarBounds.RealBounds;
        var vb = beatBounds.BarBounds.VisualBounds;
        double tabHeight = Math.Max(1, stringCount - 1) * defaultStep;
        if (staff.ShowStandardNotation && staff.ShowTablature)
        {
            double tabBottom = rb.Y + rb.H - 12 * scale;
            double tabTop = Math.Max(rb.Y + rb.H * 0.48, tabBottom - tabHeight);
            return (tabTop, defaultStep);
        }
        else
        {
            return (vb.Y + 4 * scale, defaultStep);
        }
    }

    private void OnNotationMouseDown(object sender, MouseButtonEventArgs e)
    {
        _notation.Focus();
        var canvasControl = ResolveCanvasControl();
        if (_notation.Api?.BoundsLookup == null || canvasControl == null || _document == null || _state == null)
            return;

        var pt = e.GetPosition(canvasControl);
        var beat = _notation.Api.BoundsLookup.GetBeatAtPos(pt.X, pt.Y);
        if (beat == null) return;

        var bb = _notation.Api.BoundsLookup.FindBeat(beat);
        int trackIdx = (int)beat.Voice.Bar.Staff.Track.Index;
        int staffIdx = (int)beat.Voice.Bar.Staff.Index;
        int barIdx = (int)beat.Voice.Bar.Index;
        int voiceIdx = (int)beat.Voice.Index;
        int beatIdx = (int)beat.Index;

        int stringIdx = _state.StringIndex;
        var staff = beat.Voice.Bar.Staff;
        if (bb != null && staff.Tuning.Count > 0)
        {
            var (tabTop, tabStep) = EstimateTablatureGeometry(staff, bb);
            if (tabStep > 1)
            {
                int guessed = (int)Math.Round((pt.Y - tabTop) / tabStep);
                stringIdx = Math.Clamp(guessed, 0, staff.Tuning.Count - 1);
            }
        }

        bool extendSelection = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        _isDraggingSelection = true;
        BeatStringClicked?.Invoke(trackIdx, staffIdx, barIdx, voiceIdx, beatIdx, stringIdx, extendSelection);
        e.Handled = true;
    }

    private void OnNotationMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingSelection || e.LeftButton != MouseButtonState.Pressed) { _isDraggingSelection = false; return; }
        var canvasControl = ResolveCanvasControl();
        if (_notation.Api?.BoundsLookup == null || canvasControl == null) return;

        var pt = e.GetPosition(canvasControl);
        var beat = _notation.Api.BoundsLookup.GetBeatAtPos(pt.X, pt.Y);
        if (beat == null) return;
        BeatDragSelected?.Invoke((int)beat.Voice.Bar.Index, (int)beat.Index);
    }

    private void OnNotationMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _state == null) return;
        double next = Math.Clamp(Math.Round((_state.Zoom + (e.Delta > 0 ? 0.1 : -0.1)) * 10) / 10, 0.5, 1.8);
        ZoomRequested?.Invoke(next);
        e.Handled = true;
    }

    private void ScrollRectIntoView(double x, double y, double w, double h)
    {
        if (_scrollViewer == null) return;
        double viewTop = _scrollViewer.VerticalOffset;
        double viewBottom = viewTop + _scrollViewer.ViewportHeight;
        if (y < viewTop + 20) _scrollViewer.ScrollToVerticalOffset(Math.Max(0, y - 40));
        else if (y + h > viewBottom - 20) _scrollViewer.ScrollToVerticalOffset(Math.Max(0, y + h - _scrollViewer.ViewportHeight + 40));

        double viewLeft = _scrollViewer.HorizontalOffset;
        double viewRight = viewLeft + _scrollViewer.ViewportWidth;
        if (x < viewLeft + 20) _scrollViewer.ScrollToHorizontalOffset(Math.Max(0, x - 40));
        else if (x + w > viewRight - 20) _scrollViewer.ScrollToHorizontalOffset(Math.Max(0, x + w - _scrollViewer.ViewportWidth + 40));
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private static T? FindVisualDescendant<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && predicate(match)) return match;
            var nested = FindVisualDescendant(child, predicate);
            if (nested != null) return nested;
        }
        return null;
    }
}
