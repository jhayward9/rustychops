using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AlphaTab;
using AlphaTab.Model;
using Microsoft.Win32;
using Rustychops.Editor;
using ScoreView = AlphaTab.Wpf.AlphaTab;

namespace Rustychops;

public sealed record EditorPlaybackRequest(Score Score, double StartTick, double? LoopStartTick, double? LoopEndTick, double Speed, bool Loop, bool Metronome, bool CountIn);

/// <summary>Guitar Pro-inspired native tablature and notation score editor.</summary>
public sealed class ScoreEditorPage : Grid
{
    private readonly ScoreLibrary _library;
    private LibraryScore? _entry;

    public ScoreDocument? Document { get; private set; }
    public EditorState State { get; } = new();
    public LibraryScore? Entry => _entry;

    private readonly EditorToolbar _toolbar = new();
    private readonly EditionPalettePanel _palette = new();
    private readonly ScoreCanvasHost _canvas = new();
    private readonly EditorInspectorPanel _inspector = new();
    private readonly FretboardDockPanel _fretboard = new() { Visibility = Visibility.Collapsed };
    private readonly GlobalViewPanel _globalView = new();
    private readonly CommandPaletteModal _commandPalette = new();
    private readonly TextBlock _status = new()
    {
        FontSize = 11.5,
        Foreground = StudioTheme.TextMuted,
        Margin = new Thickness(4, 5, 4, 0),
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    public bool NotationReady => _canvas.NotationReady;
    public AlphaTabApiBase<ScoreView>? NotationApi => _canvas.NotationApi;

    public event Action<LibraryScore>? Saved;
    public event Action<LibraryScore>? ViewRequested;
    public event Action? LibraryRequested;
    public event Action<EditorPlaybackRequest>? PlayRequested;
    public event Action? StopRequested;
    public event Action<Note>? AuditionNoteRequested;

    public void SetStatus(string message) => _status.Text = message;

    public void SetPlaying(bool playing)
    {
        State.IsPlaying = playing;
        if (!playing) _canvas.HidePlayhead();
        if (Document != null) _toolbar.UpdateLcd(Document, State);
    }

    public void UpdatePlaybackPosition(double currentTick, double currentTimeMs, double endTimeMs)
    {
        if (Document == null || Visibility != Visibility.Visible) return;
        _canvas.UpdatePlayhead(currentTick);
        var cur = TimeSpan.FromMilliseconds(Math.Max(0, currentTimeMs));
        var end = TimeSpan.FromMilliseconds(Math.Max(0, endTimeMs));
        _toolbar.UpdateLcd(Document, State, $"{cur:mm\\:ss}/{end:mm\\:ss}");
    }

    public ScoreEditorPage(ScoreLibrary library)
    {
        _library = library;
        Focusable = true;

        var mainGrid = new Grid();
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Top toolbar
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Palette + Canvas + Inspector
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Optional Fretboard dock
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Optional Global View dock
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Status bar

        mainGrid.Children.Add(_toolbar);

        // Middle workspace
        var workspace = new Grid();
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        workspace.Children.Add(_palette);
        Grid.SetColumn(_canvas, 1);
        workspace.Children.Add(_canvas);
        Grid.SetColumn(_inspector, 2);
        workspace.Children.Add(_inspector);
        Grid.SetRow(workspace, 1);
        mainGrid.Children.Add(workspace);

        Grid.SetRow(_fretboard, 2);
        mainGrid.Children.Add(_fretboard);

        Grid.SetRow(_globalView, 3);
        mainGrid.Children.Add(_globalView);

        Grid.SetRow(_status, 4);
        mainGrid.Children.Add(_status);

        Children.Add(mainGrid);
        Children.Add(_commandPalette);

        WireToolbar();
        WireCanvas();
        WirePalette();
        WireInspector();
        WireGlobalView();
        WireFretboard();
        _commandPalette.Closed += () => _canvas.FocusCanvas();

        PreviewKeyDown += OnEditorKeyDown;
    }

    public void Load(LibraryScore entry)
    {
        var document = new ScoreDocument(_library.Read(entry));
        _entry = entry;
        Document = document;
        State.TrackIndex = 0;
        State.StaffIndex = 0;
        State.BarIndex = 0;
        State.VoiceIndex = 0;
        State.BeatIndex = 0;
        State.StringIndex = 0;
        State.ClearSelection();
        State.ClearPendingDigit();
        State.IsPlaying = false;
        _canvas.HidePlayhead();
        _status.Text = "Type 0–9 directly on any string to enter frets · Arrows move string/beat · Ctrl+E opens Command Palette.";
        RefreshAll(forceRender: true);
        Dispatcher.BeginInvoke(() => _canvas.FocusCanvas());
    }

    // -------------------------------------------------------------------------
    // Public Programmatic Editing API (also used by Rustychops.Checks)
    // -------------------------------------------------------------------------

    public void SelectBeat(int measure, int beat, int? uiString = null, bool extendSelection = false)
    {
        if (Document == null) return;
        State.ClearPendingDigit();
        if (extendSelection && State.SelectionAnchorBar == null)
        {
            State.SelectionAnchorBar = State.BarIndex;
            State.SelectionAnchorBeat = State.BeatIndex;
        }
        else if (!extendSelection)
        {
            State.ClearSelection();
        }

        if (beat < 0 && measure > 0)
        {
            measure--;
            beat = Document.Voice(State.TrackIndex, State.StaffIndex, measure, State.VoiceIndex).Beats.Count - 1;
        }
        else if (beat >= Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count && measure + 1 < Document.Score.MasterBars.Count)
        {
            measure++;
            beat = 0;
        }

        State.BarIndex = Math.Clamp(measure, 0, Document.Score.MasterBars.Count - 1);
        State.BeatIndex = Math.Clamp(beat, 0, Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count - 1);
        if (uiString.HasValue)
        {
            int maxStr = Math.Max(1, Document.Score.Tracks[State.TrackIndex].Staves[State.StaffIndex].Tuning.Count);
            State.StringIndex = Math.Clamp(uiString.Value, 0, maxStr - 1);
        }
        RefreshSelectionOnly();
    }

    public void EnterFretDigit(int digit)
    {
        if (Document == null || digit is < 0 or > 9) return;
        var slot = (State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex);
        bool combine = State.PendingFirstDigit >= 1 &&
                       State.PendingFirstDigit <= 3 &&
                       State.PendingDigitSlot == slot &&
                       (DateTime.UtcNow - State.PendingDigitUtc).TotalMilliseconds <= 480;

        int fret = digit;
        bool coalesce = false;
        if (combine)
        {
            int candidate = State.PendingFirstDigit * 10 + digit;
            if (candidate <= 36)
            {
                fret = candidate;
                coalesce = true;
                State.ClearPendingDigit();
            }
            else
            {
                State.PendingFirstDigit = digit;
                State.PendingDigitUtc = DateTime.UtcNow;
                State.PendingDigitSlot = slot;
            }
        }
        else
        {
            State.PendingFirstDigit = digit;
            State.PendingDigitUtc = DateTime.UtcNow;
            State.PendingDigitSlot = slot;
        }

        Mutate(() => Document.SetStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, fret, autoSplitRest: true, coalesce: coalesce),
            $"Fret {fret} on string {State.StringIndex + 1}");
        AuditionCurrentNote();
    }

    public void TogglePalettePanel()
    {
        State.ShowPalette = !State.ShowPalette;
        _palette.Visibility = State.ShowPalette ? Visibility.Visible : Visibility.Collapsed;
        _toolbar.PaletteToggle.IsChecked = State.ShowPalette;
    }

    public void ToggleInspectorPanel(int? selectTab = null)
    {
        if (selectTab.HasValue)
        {
            if (State.ShowInspector && _inspector.Tabs.SelectedIndex == selectTab.Value)
            {
                State.ShowInspector = false;
            }
            else
            {
                State.ShowInspector = true;
                _inspector.Tabs.SelectedIndex = selectTab.Value;
            }
        }
        else
        {
            State.ShowInspector = !State.ShowInspector;
        }
        _inspector.Visibility = State.ShowInspector ? Visibility.Visible : Visibility.Collapsed;
        _toolbar.InspectorToggle.IsChecked = State.ShowInspector;
    }

    public void ToggleGlobalViewPanel()
    {
        State.ShowGlobalView = !State.ShowGlobalView;
        _globalView.Visibility = State.ShowGlobalView ? Visibility.Visible : Visibility.Collapsed;
        _toolbar.GlobalViewToggle.IsChecked = State.ShowGlobalView;
    }

    public void ToggleFretboardPanel()
    {
        State.ShowFretboard = !State.ShowFretboard;
        _fretboard.Visibility = State.ShowFretboard ? Visibility.Visible : Visibility.Collapsed;
        _toolbar.FretboardToggle.IsChecked = State.ShowFretboard;
        if (State.ShowFretboard && Document != null) _fretboard.Sync(Document, State);
    }

    public void OpenCommandPalette()
    {
        if (Document == null) return;
        _commandPalette.Open(BuildCommands());
    }

    public bool Save()
    {
        if (Document == null || _entry == null) return false;
        try
        {
            Document.ValidateRhythm();
            _entry = _library.SaveScore(_entry, Document.Score);
            Document.MarkSaved();
            RefreshAll(forceRender: false);
            Saved?.Invoke(_entry);
            _status.Text = "Saved locally · " + _entry.Path;
            return true;
        }
        catch (Exception error)
        {
            _status.Text = "Could not save: " + error.Message;
            return false;
        }
    }

    public bool TryLeave()
    {
        if (Document == null || !Document.Dirty) return true;
        var answer = MessageBox.Show(Window.GetWindow(this), "Save your score changes before leaving the editor?", "Unsaved score", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes) return Save();
        if (_entry != null) Load(_entry);
        return true;
    }

    // -------------------------------------------------------------------------
    // Panel Wiring
    // -------------------------------------------------------------------------

    private void WireToolbar()
    {
        _toolbar.SaveButton.Click += (_, _) => Save();
        _toolbar.SaveAndViewButton.Click += (_, _) => { if (Save() && _entry != null) ViewRequested?.Invoke(_entry); };
        _toolbar.ExportButton.Click += (_, _) => Export();
        _toolbar.UndoButton.Click += (_, _) => History(redo: false);
        _toolbar.RedoButton.Click += (_, _) => History(redo: true);
        _toolbar.LibraryButton.Click += (_, _) => LibraryRequested?.Invoke();

        _toolbar.JumpStartButton.Click += (_, _) => SelectBeat(0, 0);
        _toolbar.PlayButton.Click += (_, _) => RequestPlayback(fromCursor: true);
        _toolbar.StopButton.Click += (_, _) => StopRequested?.Invoke();

        _toolbar.LoopToggle.Click += (_, _) => { State.IsLooping = _toolbar.LoopToggle.IsChecked == true; };
        _toolbar.MetronomeToggle.Click += (_, _) => { State.MetronomeOn = _toolbar.MetronomeToggle.IsChecked == true; };
        _toolbar.CountInToggle.Click += (_, _) => { State.CountInOn = _toolbar.CountInToggle.IsChecked == true; };
        _toolbar.AuditionToggle.Click += (_, _) => { State.AuditionOnEdit = _toolbar.AuditionToggle.IsChecked == true; };

        _toolbar.SpeedDownButton.Click += (_, _) => SetSpeed(State.PlaybackSpeed - 0.10);
        _toolbar.SpeedUpButton.Click += (_, _) => SetSpeed(State.PlaybackSpeed + 0.10);

        _toolbar.PaletteToggle.Click += (_, _) => TogglePalettePanel();
        _toolbar.InspectorToggle.Click += (_, _) => ToggleInspectorPanel();
        _toolbar.GlobalViewToggle.Click += (_, _) => ToggleGlobalViewPanel();
        _toolbar.FretboardToggle.Click += (_, _) => ToggleFretboardPanel();

        _toolbar.LayoutToggle.Click += (_, _) =>
        {
            State.HorizontalLayout = _toolbar.LayoutToggle.IsChecked == true;
            _canvas.InvalidateAndRender(force: true);
        };
        _toolbar.MultiTrackToggle.Click += (_, _) =>
        {
            State.MultiTrackView = _toolbar.MultiTrackToggle.IsChecked == true;
            _canvas.InvalidateAndRender(force: true);
        };

        _toolbar.ZoomOutButton.Click += (_, _) => SetZoom(State.Zoom - 0.1);
        _toolbar.ZoomInButton.Click += (_, _) => SetZoom(State.Zoom + 0.1);
        _toolbar.ThemeButton.Click += (_, _) =>
        {
            State.PaperTheme = State.PaperTheme switch
            {
                ScorePaperTheme.White => ScorePaperTheme.Parchment,
                ScorePaperTheme.Parchment => ScorePaperTheme.Dark,
                _ => ScorePaperTheme.White
            };
            _canvas.InvalidateAndRender(force: true);
            _status.Text = $"Score paper theme: {State.PaperTheme}";
        };
        _toolbar.CommandPaletteButton.Click += (_, _) => OpenCommandPalette();
    }

    private void WireCanvas()
    {
        _canvas.BeatStringClicked += (track, staff, bar, voice, beat, uiString, extend) =>
        {
            if (Document == null) return;
            State.ClearPendingDigit();
            if (extend && State.SelectionAnchorBar == null)
            {
                State.SelectionAnchorBar = State.BarIndex;
                State.SelectionAnchorBeat = State.BeatIndex;
            }
            else if (!extend)
            {
                State.ClearSelection();
            }

            bool trackChanged = State.TrackIndex != track;
            State.TrackIndex = track;
            State.StaffIndex = staff;
            State.BarIndex = bar;
            State.VoiceIndex = voice;
            State.BeatIndex = beat;
            State.StringIndex = uiString;
            if (trackChanged) RefreshAll(forceRender: false);
            else RefreshSelectionOnly();
        };

        _canvas.BeatDragSelected += (bar, beat) =>
        {
            if (Document == null || bar != State.BarIndex) return;
            if (State.SelectionAnchorBar == null)
            {
                State.SelectionAnchorBar = State.BarIndex;
                State.SelectionAnchorBeat = State.BeatIndex;
            }
            State.BeatIndex = beat;
            RefreshSelectionOnly();
        };

        _canvas.ZoomRequested += SetZoom;
    }

    private void WirePalette()
    {
        int[] SelectedBeats() => Document == null ? [] : State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);

        _palette.VoiceSelected += v =>
        {
            State.VoiceIndex = Math.Clamp(v, 0, 3);
            State.BeatIndex = 0;
            State.ClearSelection();
            RefreshAll(forceRender: false);
        };
        _palette.DurationSelected += d => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), d), $"Duration 1/{d}");
        _palette.DotsToggled += dots =>
        {
            if (Document == null) return;
            var cur = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].Dots;
            int next = cur == dots ? 0 : dots;
            Mutate(() => Document.SetBeatDots(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), next), next == 0 ? "Cleared dots" : $"{next} dot(s)");
        };
        _palette.TripletToggled += () =>
        {
            if (Document == null) return;
            var cur = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].TupletNumerator;
            bool enable = cur != 3;
            Mutate(() => Document.SetBeatTuplet(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), enable ? 3 : 1, enable ? 2 : 1), enable ? "Triplet (3:2)" : "Cleared tuplet");
        };
        _palette.RestRequested += () => Mutate(() => Document!.MakeRest(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats()), "Converted to rest");
        _palette.TieToggled += () => Mutate(() => Document!.ToggleTie(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex), "Toggled tie");

        _palette.PalmMuteToggled += () => Mutate(() => Document!.TogglePalmMute(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats()), "Toggled palm mute");
        _palette.LetRingToggled += () => Mutate(() => Document!.ToggleLetRing(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats()), "Toggled let ring");
        _palette.DeadNoteToggled += () => Mutate(() => Document!.ToggleDeadNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), State.StringIndex), "Toggled dead note");
        _palette.GhostNoteToggled += () => Mutate(() => Document!.ToggleGhostNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), State.StringIndex), "Toggled ghost note");
        _palette.HammerPullToggled += () => Mutate(() => Document!.ToggleHammerPull(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), State.StringIndex), "Toggled hammer-on / pull-off");
        _palette.SlideOutToggled += () => Mutate(() => Document!.SetSlideOut(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), SlideOutType.Legato, State.StringIndex), "Toggled legato slide");
        _palette.SlideInToggled += () => Mutate(() => Document!.SetSlideIn(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), SlideInType.IntoFromBelow, State.StringIndex), "Toggled slide-in");
        _palette.BendRequested += OpenBendEditor;
        _palette.VibratoToggled += () => Mutate(() => Document!.SetVibrato(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), VibratoType.Slight, State.StringIndex), "Toggled vibrato");
        _palette.HarmonicToggled += h => Mutate(() => Document!.SetHarmonic(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), h, State.StringIndex), $"Toggled {h} harmonic");
        _palette.TapToggled += () => Mutate(() => Document!.ToggleTap(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats()), "Toggled tap");
        _palette.TrillRequested += () =>
        {
            if (Document == null) return;
            var note = Document.GetNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex);
            if (note == null) { _status.Text = "Place a note on this string first before adding a trill."; return; }
            if (note.IsTrill) { Mutate(() => Document.SetTrill(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, null), "Cleared trill"); return; }
            var ans = EditorDialogs.ShowPromptDialog(Window.GetWindow(this), "Trill", "Target fret number (blank clears):", ((int)note.Fret + 2).ToString());
            if (ans == null) return;
            if (string.IsNullOrWhiteSpace(ans)) Mutate(() => Document.SetTrill(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, null), "Cleared trill");
            else if (int.TryParse(ans, out var tf)) Mutate(() => Document.SetTrill(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, tf), $"Trill to fret {tf}");
        };
        _palette.TremoloToggled += () => Mutate(() => Document!.SetTremolo(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), 3), "Toggled tremolo picking");
        _palette.PickStrokeToggled += p => Mutate(() => Document!.SetPickStroke(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), p), $"Pick stroke: {p}");
        _palette.BrushToggled += () => Mutate(() => Document!.SetBrush(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), BrushType.BrushDown), "Toggled brush/arpeggio");

        _palette.DynamicSelected += d => Mutate(() => Document!.SetDynamics(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), d), $"Dynamic {d}");
        _palette.AccentToggled += a => Mutate(() => Document!.SetAccent(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), a, State.StringIndex), $"Accent: {a}");
        _palette.StaccatoToggled += () => Mutate(() => Document!.ToggleStaccato(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), State.StringIndex), "Toggled staccato");
        _palette.GraceToggled += () => Mutate(() => Document!.SetGrace(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), GraceType.BeforeBeat), "Toggled grace note");
        _palette.CrescendoToggled += c => Mutate(() => Document!.SetCrescendo(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, SelectedBeats(), c), $"Toggled {c}");

        _palette.RepeatStartToggled += () => Mutate(() => Document!.ToggleRepeatStart(State.BarIndex), "Toggled repeat start");
        _palette.RepeatEndRequested += () =>
        {
            if (Document == null) return;
            var cur = (int)Document.Score.MasterBars[State.BarIndex].RepeatCount;
            var ans = EditorDialogs.ShowPromptDialog(Window.GetWindow(this), "Repeat Close", "Repeat count (0 clears repeat end, 2+ sets repeat):", cur > 0 ? cur.ToString() : "2");
            if (ans != null && int.TryParse(ans, out var count)) Mutate(() => Document.SetRepeatEnd(State.BarIndex, count), count > 0 ? $"Repeat ×{count}" : "Cleared repeat end");
        };
        _palette.DoubleBarToggled += () => Mutate(() => Document!.ToggleDoubleBar(State.BarIndex), "Toggled double barline");
        _palette.SectionRequested += OpenSectionEditor;
        _palette.TempoRequested += OpenBarTempoEditor;
        _palette.ChordRequested += OpenChordEditor;
        _palette.BeatTextRequested += () =>
        {
            if (Document == null) return;
            var cur = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].Text ?? "";
            var ans = EditorDialogs.ShowPromptDialog(Window.GetWindow(this), "Beat Text", "Annotation text (blank clears):", cur);
            if (ans != null) Mutate(() => Document.SetBeatText(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, ans), "Updated beat annotation");
        };
        _palette.LyricsRequested += () =>
        {
            if (Document == null) return;
            var cur = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].Lyrics?.FirstOrDefault() ?? "";
            var ans = EditorDialogs.ShowPromptDialog(Window.GetWindow(this), "Beat Lyrics", "Lyric syllable (blank clears):", cur);
            if (ans != null) Mutate(() => Document.SetBeatLyrics(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, ans), "Updated beat lyrics");
        };
        _palette.AddBeatRequested += () => Mutate(() => { Document!.AddBeat(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex); State.BeatIndex++; }, "Inserted beat");
        _palette.RemoveBeatRequested += () => Mutate(() => Document!.RemoveBeat(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex), "Removed beat");
        _palette.InsertBarRequested += () => Mutate(() => { Document!.InsertMeasure(State.BarIndex + 1); State.BarIndex++; State.BeatIndex = 0; }, "Inserted measure");
        _palette.DuplicateBarRequested += () => Mutate(() => { Document!.DuplicateMeasure(State.BarIndex); State.BarIndex++; State.BeatIndex = 0; }, "Duplicated measure");
        _palette.DeleteBarRequested += ConfirmDeleteMeasure;
    }

    private void WireInspector()
    {
        _inspector.SongMetadataApplied += (title, sub, artist, album, words, music, copy, bpm) =>
            Mutate(() => Document!.SetSongMetadata(title, sub, artist, album, words, music, copy, bpm), "Updated song metadata");

        _inspector.TrackSettingsApplied += (name, shortName, program, vol, mute, solo) =>
            Mutate(() => Document!.SetTrackSettings(State.TrackIndex, name, shortName, program, vol, 8, mute, solo), $"Updated track '{name}'");

        _inspector.StaffDisplayApplied += (std, tab, slash) =>
            Mutate(() => Document!.SetStaffDisplay(State.TrackIndex, State.StaffIndex, std, tab, slash), "Updated notation display");

        _inspector.StaffTuningApplied += (tuning, capo) =>
            Mutate(() => Document!.SetStaffTuning(State.TrackIndex, State.StaffIndex, tuning, capo), $"Applied tuning ({tuning.Length} strings, capo {capo})");

        _inspector.AddTrackRequested += OpenAddTrackDialog;
        _inspector.RemoveTrackRequested += () =>
        {
            if (Document == null) return;
            if (Document.Score.Tracks.Count <= 1) { _status.Text = "A score must keep at least one track."; return; }
            if (MessageBox.Show(Window.GetWindow(this), $"Remove track '{Document.Score.Tracks[State.TrackIndex].Name}'? You can undo this.", "Remove track", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                Mutate(() => Document.RemoveTrack(State.TrackIndex), "Removed track");
        };

        _inspector.BarSettingsApplied += (num, den, key, minor, feel, barTempo, section) =>
        {
            Mutate(() =>
            {
                Document!.SetMeasure(State.BarIndex, num, den, key, minor);
                Document.SetTripletFeel(State.BarIndex, feel);
                if (barTempo.HasValue) Document.SetMeasureTempo(State.BarIndex, barTempo.Value);
                if (!string.IsNullOrWhiteSpace(section)) Document.SetSection(State.BarIndex, "", section);
            }, $"Updated measure {State.BarIndex + 1}");
        };

        _inspector.QuickFretChanged += (uiStr, fret) =>
        {
            if (Document == null) return;
            if (fret < 0) Mutate(() => Document.ClearStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, uiStr), $"Cleared string {uiStr + 1}");
            else
            {
                Mutate(() => Document.SetStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, uiStr, fret), $"Fret {fret} on string {uiStr + 1}");
                State.StringIndex = uiStr;
                AuditionCurrentNote();
            }
        };

        _inspector.BeatTextChanged += text => Mutate(() => Document!.SetBeatText(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, text), "Updated beat text");
        _inspector.SplitRestRequested += () => Mutate(() => Document!.SplitRest(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex), "Split full-measure rest");
    }

    private void WireGlobalView()
    {
        _globalView.TrackSelected += trackIdx =>
        {
            State.TrackIndex = trackIdx;
            State.StaffIndex = 0;
            State.VoiceIndex = 0;
            State.BeatIndex = 0;
            State.ClearSelection();
            RefreshAll(forceRender: false);
            _canvas.FocusCanvas();
        };

        _globalView.TrackMeasureSelected += (trackIdx, barIdx) =>
        {
            bool changedTrack = State.TrackIndex != trackIdx;
            State.TrackIndex = trackIdx;
            State.StaffIndex = 0;
            State.BarIndex = barIdx;
            State.BeatIndex = 0;
            State.ClearSelection();
            if (changedTrack) RefreshAll(forceRender: false);
            else RefreshSelectionOnly();
            _canvas.FocusCanvas();
        };

        _globalView.TrackMuteToggled += (trackIdx, mute) =>
        {
            if (Document == null) return;
            var t = Document.Score.Tracks[trackIdx];
            Mutate(() => Document.SetTrackSettings(trackIdx, t.Name, t.ShortName, (int)t.PlaybackInfo.Program, (int)t.PlaybackInfo.Volume, (int)t.PlaybackInfo.Balance, mute, t.PlaybackInfo.IsSolo), mute ? $"Muted {t.Name}" : $"Unmuted {t.Name}");
        };

        _globalView.TrackSoloToggled += (trackIdx, solo) =>
        {
            if (Document == null) return;
            var t = Document.Score.Tracks[trackIdx];
            Mutate(() => Document.SetTrackSettings(trackIdx, t.Name, t.ShortName, (int)t.PlaybackInfo.Program, (int)t.PlaybackInfo.Volume, (int)t.PlaybackInfo.Balance, t.PlaybackInfo.IsMute, solo), solo ? $"Soloed {t.Name}" : $"Unsoloed {t.Name}");
        };

        _globalView.TrackVolumeChanged += (trackIdx, vol) =>
        {
            if (Document == null) return;
            var t = Document.Score.Tracks[trackIdx];
            Mutate(() => Document.SetTrackSettings(trackIdx, t.Name, t.ShortName, (int)t.PlaybackInfo.Program, vol, (int)t.PlaybackInfo.Balance, t.PlaybackInfo.IsMute, t.PlaybackInfo.IsSolo), $"{t.Name} volume {vol}/16");
        };

        _globalView.AddTrackRequested += OpenAddTrackDialog;
        _globalView.AddMeasureRequested += () => Mutate(() => { Document!.AppendMeasure(); State.BarIndex = Document.Score.MasterBars.Count - 1; State.BeatIndex = 0; }, "Appended measure");
    }

    private void WireFretboard()
    {
        _fretboard.FretClicked += (uiString, fret) =>
        {
            if (Document == null) return;
            State.StringIndex = uiString;
            var existing = Document.GetNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, uiString);
            if (existing != null && (int)existing.Fret == fret)
            {
                Mutate(() => Document.ClearStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, uiString), $"Cleared fret {fret} on string {uiString + 1}");
            }
            else
            {
                Mutate(() => Document.SetStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, uiString, fret), $"Fret {fret} on string {uiString + 1}");
                AuditionCurrentNote();
            }
            _canvas.FocusCanvas();
        };
    }

    // -------------------------------------------------------------------------
    // Guitar Pro Keyboard Handler
    // -------------------------------------------------------------------------

    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (Document == null) return;
        if (_commandPalette.Visibility == Visibility.Visible) return;

        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

        // Global editor shortcuts that work even from inputs
        if (ctrl && e.Key == Key.S) { Save(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.E) { OpenCommandPalette(); e.Handled = true; return; }
        if (e.Key == Key.F2) { TogglePalettePanel(); e.Handled = true; return; }
        if (e.Key == Key.F5) { ToggleInspectorPanel(0); e.Handled = true; return; }
        if (e.Key == Key.F6 && !ctrl) { ToggleInspectorPanel(1); e.Handled = true; return; }
        if (e.Key == Key.F6 && ctrl) { ToggleFretboardPanel(); e.Handled = true; return; }
        if (e.Key == Key.F8) { ToggleGlobalViewPanel(); e.Handled = true; return; }

        // Don't hijack typing inside TextBox / ComboBox
        if (e.OriginalSource is TextBox || e.OriginalSource is ComboBox) return;

        if (ctrl && !alt)
        {
            switch (e.Key)
            {
                case Key.Z: History(redo: false); e.Handled = true; return;
                case Key.Y: History(redo: true); e.Handled = true; return;
                case Key.C: CopySelection(); e.Handled = true; return;
                case Key.X: CutSelection(); e.Handled = true; return;
                case Key.V: PasteSelection(insert: shift); e.Handled = true; return;
                case Key.D: Mutate(() => { Document.DuplicateMeasure(State.BarIndex); State.BarIndex++; State.BeatIndex = 0; }, "Duplicated measure"); e.Handled = true; return;
                case Key.A: SelectAllInCurrentBar(); e.Handled = true; return;
                case Key.Insert: Mutate(() => { Document.InsertMeasure(State.BarIndex + 1); State.BarIndex++; State.BeatIndex = 0; }, "Inserted measure"); e.Handled = true; return;
                case Key.Delete: ConfirmDeleteMeasure(); e.Handled = true; return;
                case Key.Left: SelectBeat(Math.Max(0, State.BarIndex - 1), 0); e.Handled = true; return;
                case Key.Right: SelectBeat(Math.Min(Document.Score.MasterBars.Count - 1, State.BarIndex + 1), 0); e.Handled = true; return;
                case Key.OemPlus or Key.Add: SetZoom(State.Zoom + 0.1); e.Handled = true; return;
                case Key.OemMinus or Key.Subtract: SetZoom(State.Zoom - 0.1); e.Handled = true; return;
                case Key.Space: RequestPlayback(fromCursor: false); e.Handled = true; return;
            }
            return;
        }

        if (alt)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var sel = State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);
            switch (key)
            {
                case Key.Up when shift:
                    if (Document.ShiftNoteString(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, -1))
                    {
                        State.StringIndex = Math.Max(0, State.StringIndex - 1);
                        RefreshAll(forceRender: false);
                        _status.Text = "Shifted note up one string";
                    }
                    e.Handled = true; return;
                case Key.Down when shift:
                    if (Document.ShiftNoteString(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, +1))
                    {
                        State.StringIndex++;
                        RefreshAll(forceRender: false);
                        _status.Text = "Shifted note down one string";
                    }
                    e.Handled = true; return;
                case Key.Up:
                    Mutate(() => Document.TransposeNotes(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, +1, State.StringIndex), "Transposed +1 semitone");
                    e.Handled = true; return;
                case Key.Down:
                    Mutate(() => Document.TransposeNotes(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, -1, State.StringIndex), "Transposed −1 semitone");
                    e.Handled = true; return;
                case Key.Y:
                    Mutate(() => Document.SetHarmonic(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, HarmonicType.Pinch, State.StringIndex), "Toggled pinch harmonic");
                    e.Handled = true; return;
                case Key.T:
                    OpenBarTempoEditor(); e.Handled = true; return;
            }
            return;
        }

        // Direct digit keys 0-9 -> Fret entry!
        int? digit = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => e.Key - Key.D0,
            >= Key.NumPad0 and <= Key.NumPad9 => e.Key - Key.NumPad0,
            _ => null
        };
        if (digit.HasValue && !shift)
        {
            EnterFretDigit(digit.Value);
            e.Handled = true;
            return;
        }

        var selectedBeats = State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);

        switch (e.Key)
        {
            case Key.Left:
                SelectBeat(State.BarIndex, State.BeatIndex - 1, extendSelection: shift);
                e.Handled = true;
                break;
            case Key.Right:
                {
                    var v = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex);
                    if (!shift && State.BeatIndex >= v.Beats.Count - 1 && State.BarIndex == Document.Score.MasterBars.Count - 1)
                    {
                        // Guitar Pro convenience: pressing Right at the end of the last bar appends a new measure!
                        Mutate(() => { Document.AppendMeasure(); State.BarIndex = Document.Score.MasterBars.Count - 1; State.BeatIndex = 0; }, "Appended measure");
                    }
                    else
                    {
                        SelectBeat(State.BarIndex, State.BeatIndex + 1, extendSelection: shift);
                    }
                    e.Handled = true;
                    break;
                }
            case Key.Up:
                SelectBeat(State.BarIndex, State.BeatIndex, State.StringIndex - 1);
                e.Handled = true;
                break;
            case Key.Down:
                SelectBeat(State.BarIndex, State.BeatIndex, State.StringIndex + 1);
                e.Handled = true;
                break;
            case Key.Tab:
                SelectBeat(shift ? Math.Max(0, State.BarIndex - 1) : Math.Min(Document.Score.MasterBars.Count - 1, State.BarIndex + 1), 0);
                e.Handled = true;
                break;
            case Key.Home:
                SelectBeat(0, 0);
                e.Handled = true;
                break;
            case Key.End:
                SelectBeat(Document.Score.MasterBars.Count - 1, 0);
                e.Handled = true;
                break;
            case Key.Space:
                if (State.IsPlaying) StopRequested?.Invoke();
                else RequestPlayback(fromCursor: true);
                e.Handled = true;
                break;
            case Key.OemPlus or Key.Add:
                // In GP: '+' makes duration shorter (quicker note) and '-' makes duration longer
                Mutate(() => Document.StepDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, +1), "Shortened note duration");
                e.Handled = true;
                break;
            case Key.OemMinus or Key.Subtract:
                Mutate(() => Document.StepDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, -1), "Lengthened note duration");
                e.Handled = true;
                break;
            case Key.OemPeriod or Key.Decimal:
                {
                    var curDots = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].Dots;
                    int next = curDots == 0 ? 1 : 0;
                    Mutate(() => Document.SetBeatDots(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, next), next == 1 ? "Dotted beat" : "Cleared dot");
                    e.Handled = true;
                    break;
                }
            case Key.OemQuestion or Key.Divide:
                {
                    var curTup = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].TupletNumerator;
                    bool en = curTup != 3;
                    Mutate(() => Document.SetBeatTuplet(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, en ? 3 : 1, en ? 2 : 1), en ? "Triplet (3:2)" : "Cleared tuplet");
                    e.Handled = true;
                    break;
                }
            case Key.R:
                Mutate(() => Document.MakeRest(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats), "Rest");
                e.Handled = true;
                break;
            case Key.L when shift:
                State.IsLooping = !State.IsLooping;
                _toolbar.LoopToggle.IsChecked = State.IsLooping;
                _status.Text = State.IsLooping ? "Loop enabled" : "Loop disabled";
                e.Handled = true;
                break;
            case Key.L:
                Mutate(() => Document.ToggleTie(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex), "Toggled tie");
                e.Handled = true;
                break;
            case Key.M:
                State.MetronomeOn = !State.MetronomeOn;
                _toolbar.MetronomeToggle.IsChecked = State.MetronomeOn;
                _status.Text = State.MetronomeOn ? "Metronome enabled" : "Metronome disabled";
                e.Handled = true;
                break;
            case Key.P or Key.OemOpenBrackets:
                Mutate(() => Document.TogglePalmMute(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats), "Toggled palm mute");
                e.Handled = true;
                break;
            case Key.I:
                Mutate(() => Document.ToggleLetRing(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats), "Toggled let ring");
                e.Handled = true;
                break;
            case Key.X:
                Mutate(() => Document.ToggleDeadNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, State.StringIndex), "Toggled dead note");
                e.Handled = true;
                break;
            case Key.O:
                Mutate(() => Document.ToggleGhostNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, State.StringIndex), "Toggled ghost note");
                e.Handled = true;
                break;
            case Key.H:
                Mutate(() => Document.ToggleHammerPull(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, State.StringIndex), "Toggled hammer-on / pull-off");
                e.Handled = true;
                break;
            case Key.S:
                Mutate(() => Document.SetSlideOut(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, SlideOutType.Legato, State.StringIndex), "Toggled slide");
                e.Handled = true;
                break;
            case Key.B:
                OpenBendEditor();
                e.Handled = true;
                break;
            case Key.V:
                Mutate(() => Document.SetVibrato(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, VibratoType.Slight, State.StringIndex), "Toggled vibrato");
                e.Handled = true;
                break;
            case Key.Y:
                Mutate(() => Document.SetHarmonic(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, HarmonicType.Natural, State.StringIndex), "Toggled natural harmonic");
                e.Handled = true;
                break;
            case Key.T:
                Mutate(() => Document.ToggleTap(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats), "Toggled tap");
                e.Handled = true;
                break;
            case Key.A:
                OpenChordEditor();
                e.Handled = true;
                break;
            case Key.OemSemicolon:
                Mutate(() => Document.SetAccent(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, selectedBeats, AccentuationType.Normal, State.StringIndex), "Toggled accent");
                e.Handled = true;
                break;
            case Key.Delete or Key.Back:
                {
                    var existing = Document.GetNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex);
                    var v = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex);
                    if (existing != null)
                        Mutate(() => Document.ClearStringFret(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex), "Cleared note");
                    else if (v.Beats.Count > 1)
                        Mutate(() => Document.RemoveBeat(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex), "Removed beat");
                    e.Handled = true;
                    break;
                }
            case Key.Insert when shift:
                OpenSectionEditor();
                e.Handled = true;
                break;
            case Key.Insert:
                Mutate(() => { Document.AddBeat(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex); State.BeatIndex++; }, "Inserted beat");
                e.Handled = true;
                break;
            case Key.Escape:
                State.ClearSelection();
                State.ClearPendingDigit();
                RefreshSelectionOnly();
                e.Handled = true;
                break;
        }
    }

    // -------------------------------------------------------------------------
    // Helpers & Dialog Actions
    // -------------------------------------------------------------------------

    private void Mutate(Action action, string statusMessage)
    {
        if (Document == null) return;
        try
        {
            action();
            RefreshAll(forceRender: false);
            _status.Text = statusMessage + (Document.Dirty ? " · Unsaved changes (Ctrl+S to save)" : "");
        }
        catch (Exception error)
        {
            _status.Text = error.Message;
        }
    }

    private void RefreshAll(bool forceRender)
    {
        if (Document == null) return;
        State.Clamp(Document);
        _toolbar.UpdateLcd(Document, State);
        _palette.Sync(Document, State);
        _inspector.Sync(Document, State);
        _globalView.Refresh(Document, State);
        if (State.ShowFretboard) _fretboard.Sync(Document, State);
        _canvas.Bind(Document, State);
        if (forceRender) _canvas.InvalidateAndRender(force: true);
    }

    private void RefreshSelectionOnly()
    {
        if (Document == null) return;
        State.Clamp(Document);
        _toolbar.UpdateLcd(Document, State);
        _palette.Sync(Document, State);
        _inspector.Sync(Document, State);
        _globalView.Refresh(Document, State);
        if (State.ShowFretboard) _fretboard.Sync(Document, State);
        _canvas.RedrawOverlay();
    }

    private void AuditionCurrentNote()
    {
        if (!State.AuditionOnEdit || Document == null) return;
        var note = Document.GetNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex);
        if (note != null) AuditionNoteRequested?.Invoke(note);
    }

    private void RequestPlayback(bool fromCursor)
    {
        if (Document == null) return;
        double startTick = 0;
        double? loopStart = null, loopEnd = null;
        if (fromCursor)
        {
            var v = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex);
            var b = v.Beats[Math.Clamp(State.BeatIndex, 0, v.Beats.Count - 1)];
            startTick = b.AbsolutePlaybackStart;
        }
        if (State.IsLooping)
        {
            var mb = Document.Score.MasterBars[State.BarIndex];
            loopStart = mb.Start;
            loopEnd = mb.Start + mb.CalculateDuration(false);
        }
        PlayRequested?.Invoke(new EditorPlaybackRequest(Document.Score, startTick, loopStart, loopEnd, State.PlaybackSpeed, State.IsLooping, State.MetronomeOn, State.CountInOn));
    }

    private void SetSpeed(double speed)
    {
        State.PlaybackSpeed = Math.Clamp(Math.Round(speed * 10) / 10, 0.25, 1.5);
        if (Document != null) _toolbar.UpdateLcd(Document, State);
    }

    private void SetZoom(double zoom)
    {
        State.Zoom = Math.Clamp(Math.Round(zoom * 10) / 10, 0.5, 1.8);
        if (Document != null) _toolbar.UpdateLcd(Document, State);
        _canvas.InvalidateAndRender(force: true);
    }

    private void History(bool redo)
    {
        if (Document == null) return;
        State.ClearPendingDigit();
        if (redo) Document.Redo(); else Document.Undo();
        RefreshAll(forceRender: false);
        _status.Text = redo ? "Redone" : "Undone";
    }

    private void CopySelection()
    {
        if (Document == null) return;
        var sel = State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);
        State.Clipboard = Document.CopyBeats(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel);
        _status.Text = $"Copied {State.Clipboard.Length} beat(s)";
    }

    private void CutSelection()
    {
        if (Document == null) return;
        CopySelection();
        var sel = State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);
        Mutate(() => Document.MakeRest(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel), $"Cut {State.Clipboard.Length} beat(s)");
    }

    private void PasteSelection(bool insert)
    {
        if (Document == null || State.Clipboard.Length == 0) return;
        Mutate(() => Document.PasteBeats(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.Clipboard, insert), $"Pasted {State.Clipboard.Length} beat(s)");
    }

    private void SelectAllInCurrentBar()
    {
        if (Document == null) return;
        var count = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count;
        if (count <= 0) return;
        State.SelectionAnchorBar = State.BarIndex;
        State.SelectionAnchorBeat = 0;
        State.BeatIndex = count - 1;
        RefreshSelectionOnly();
    }

    private void OpenBendEditor()
    {
        if (Document == null) return;
        var note = Document.GetNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex);
        if (note == null) { _status.Text = "Place a note on this string first before adding a bend."; return; }
        var existing = (note.BendPoints ?? []).Select(p => ((int)p.Offset, (int)p.Value)).ToArray();
        var pts = EditorDialogs.ShowBendDialog(Window.GetWindow(this), existing);
        if (pts != null)
            Mutate(() => Document.SetBend(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex, pts), pts.Length >= 2 ? "Applied bend" : "Cleared bend");
    }

    private void OpenChordEditor()
    {
        if (Document == null) return;
        var staff = Document.Score.Tracks[State.TrackIndex].Staves[State.StaffIndex];
        var beat = Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex];
        var res = EditorDialogs.ShowChordDialog(Window.GetWindow(this), Math.Max(4, staff.Tuning.Count), beat.Chord?.Name);
        if (res.HasValue)
            Mutate(() => Document.SetBeatChord(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, res.Value.Name, res.Value.Strings, res.Value.FirstFret), string.IsNullOrWhiteSpace(res.Value.Name) ? "Cleared chord" : $"Set chord {res.Value.Name}");
    }

    private void OpenSectionEditor()
    {
        if (Document == null) return;
        var sec = Document.Score.MasterBars[State.BarIndex].Section;
        var res = EditorDialogs.ShowSectionDialog(Window.GetWindow(this), sec?.Marker, sec?.Text);
        if (res.HasValue)
            Mutate(() => Document.SetSection(State.BarIndex, res.Value.Marker, res.Value.Text), string.IsNullOrWhiteSpace(res.Value.Text) ? "Cleared section marker" : $"Section: {res.Value.Text}");
    }

    private void OpenBarTempoEditor()
    {
        if (Document == null) return;
        var cur = Document.Score.MasterBars[State.BarIndex].TempoAutomations.FirstOrDefault()?.Value ?? Document.Score.Tempo;
        var ans = EditorDialogs.ShowPromptDialog(Window.GetWindow(this), "Bar Tempo Change", $"Tempo (30–320 BPM) at measure {State.BarIndex + 1} (blank clears):", cur.ToString("0"));
        if (ans == null) return;
        if (string.IsNullOrWhiteSpace(ans)) Mutate(() => Document.SetMeasureTempo(State.BarIndex, null), "Cleared bar tempo change");
        else if (int.TryParse(ans, out var bpm)) Mutate(() => Document.SetMeasureTempo(State.BarIndex, bpm), $"Bar {State.BarIndex + 1} tempo = {bpm} BPM");
    }

    private void OpenAddTrackDialog()
    {
        if (Document == null) return;
        var tpl = EditorDialogs.ShowAddTrackDialog(Window.GetWindow(this));
        if (tpl == null) return;
        Mutate(() =>
        {
            int idx = Document.AddTrack(tpl);
            State.TrackIndex = idx;
            State.StaffIndex = 0;
            State.VoiceIndex = 0;
            State.BeatIndex = 0;
        }, $"Added track '{tpl.Name}'");
    }

    private void ConfirmDeleteMeasure()
    {
        if (Document == null) return;
        if (MessageBox.Show(Window.GetWindow(this), "Delete this measure from every track? You can undo this change.", "Delete measure", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Mutate(() => Document.RemoveMeasure(State.BarIndex), "Deleted measure");
    }

    private void Export()
    {
        if (Document == null || _entry == null) return;
        try
        {
            Document.ValidateRhythm();
            var name = string.Concat(Document.Score.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var picker = new SaveFileDialog
            {
                Title = "Export score",
                FileName = name + ".gp",
                DefaultExt = ".gp",
                Filter = "Guitar Pro 7 score (*.gp)|*.gp|TuxGuitar-compatible Guitar Pro score (*.gp)|*.gp",
                AddExtension = true
            };
            if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
            if (string.Equals(Path.GetFullPath(picker.FileName), Path.GetFullPath(_entry.Path), StringComparison.OrdinalIgnoreCase)) { Save(); return; }
            _library.Export(Document.Score, picker.FileName);
            _status.Text = "Exported for Guitar Pro / TuxGuitar · " + picker.FileName;
        }
        catch (Exception error)
        {
            _status.Text = "Could not export: " + error.Message;
        }
    }

    private IReadOnlyList<EditorCommand> BuildCommands()
    {
        int[] sel = Document == null ? [] : State.SelectedBeatIndicesInCurrentBar(Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats.Count);
        return
        [
            new("File", "Save score locally", "Ctrl+S", () => Save()),
            new("File", "Export Guitar Pro (.gp)", "", Export),
            new("Edit", "Undo", "Ctrl+Z", () => History(false)),
            new("Edit", "Redo", "Ctrl+Y", () => History(true)),
            new("Edit", "Copy beats", "Ctrl+C", CopySelection),
            new("Edit", "Cut beats", "Ctrl+X", CutSelection),
            new("Edit", "Paste beats (overwrite)", "Ctrl+V", () => PasteSelection(false)),
            new("Edit", "Paste beats (insert)", "Ctrl+Shift+V", () => PasteSelection(true)),
            new("Duration", "Whole note (1)", "", () => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 1), "Whole note")),
            new("Duration", "Half note (1/2)", "", () => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 2), "Half note")),
            new("Duration", "Quarter note (1/4)", "", () => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 4), "Quarter note")),
            new("Duration", "Eighth note (1/8)", "", () => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 8), "Eighth note")),
            new("Duration", "Sixteenth note (1/16)", "", () => Mutate(() => Document!.SetBeatDuration(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 16), "Sixteenth note")),
            new("Duration", "Toggle Dotted", ".", () => Mutate(() => Document!.SetBeatDots(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, Document.Voice(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex).Beats[State.BeatIndex].Dots == 1 ? 0 : 1), "Toggled dot")),
            new("Duration", "Toggle Triplet (3:2)", "/", () => Mutate(() => Document!.SetBeatTuplet(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, 3, 2), "Triplet")),
            new("Duration", "Convert to Rest", "R", () => Mutate(() => Document!.MakeRest(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel), "Rest")),
            new("Duration", "Tie Note", "L", () => Mutate(() => Document!.ToggleTie(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, State.BeatIndex, State.StringIndex), "Toggled tie")),
            new("Technique", "Palm Mute", "P", () => Mutate(() => Document!.TogglePalmMute(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel), "Palm mute")),
            new("Technique", "Let Ring", "I", () => Mutate(() => Document!.ToggleLetRing(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel), "Let ring")),
            new("Technique", "Dead Note (X)", "X", () => Mutate(() => Document!.ToggleDeadNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, State.StringIndex), "Dead note")),
            new("Technique", "Ghost Note", "O", () => Mutate(() => Document!.ToggleGhostNote(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, State.StringIndex), "Ghost note")),
            new("Technique", "Hammer-On / Pull-Off", "H", () => Mutate(() => Document!.ToggleHammerPull(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, State.StringIndex), "Hammer-on/Pull-off")),
            new("Technique", "Legato Slide Out", "S", () => Mutate(() => Document!.SetSlideOut(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, SlideOutType.Legato, State.StringIndex), "Slide")),
            new("Technique", "Bend Editor", "B", OpenBendEditor),
            new("Technique", "Vibrato", "V", () => Mutate(() => Document!.SetVibrato(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, VibratoType.Slight, State.StringIndex), "Vibrato")),
            new("Technique", "Natural Harmonic", "Y", () => Mutate(() => Document!.SetHarmonic(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, HarmonicType.Natural, State.StringIndex), "Natural harmonic")),
            new("Technique", "Pinch Harmonic", "Alt+Y", () => Mutate(() => Document!.SetHarmonic(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel, HarmonicType.Pinch, State.StringIndex), "Pinch harmonic")),
            new("Technique", "Tapping", "T", () => Mutate(() => Document!.ToggleTap(State.TrackIndex, State.StaffIndex, State.BarIndex, State.VoiceIndex, sel), "Tap")),
            new("Technique", "Chord Diagram", "A", OpenChordEditor),
            new("Bar", "Insert Measure After", "Ctrl+Ins", () => Mutate(() => { Document!.InsertMeasure(State.BarIndex + 1); State.BarIndex++; State.BeatIndex = 0; }, "Inserted measure")),
            new("Bar", "Duplicate Measure", "Ctrl+D", () => Mutate(() => { Document!.DuplicateMeasure(State.BarIndex); State.BarIndex++; State.BeatIndex = 0; }, "Duplicated measure")),
            new("Bar", "Delete Measure", "Ctrl+Del", ConfirmDeleteMeasure),
            new("Bar", "Section Marker", "Shift+Ins", OpenSectionEditor),
            new("Bar", "Bar Tempo Change", "Alt+T", OpenBarTempoEditor),
            new("Bar", "Toggle Repeat Start", "", () => Mutate(() => Document!.ToggleRepeatStart(State.BarIndex), "Toggled repeat start")),
            new("Track", "Add New Track", "", OpenAddTrackDialog),
            new("View", "Toggle Edition Palette", "F2", TogglePalettePanel),
            new("View", "Song Inspector", "F5", () => ToggleInspectorPanel(0)),
            new("View", "Track Inspector", "F6", () => ToggleInspectorPanel(1)),
            new("View", "Toggle Virtual Fretboard", "Ctrl+F6", ToggleFretboardPanel),
            new("View", "Toggle Global View", "F8", ToggleGlobalViewPanel),
            new("View", "Toggle Multi-Track View", "", () => { State.MultiTrackView = !State.MultiTrackView; _toolbar.MultiTrackToggle.IsChecked = State.MultiTrackView; _canvas.InvalidateAndRender(true); }),
            new("View", "Toggle Horizontal Layout", "", () => { State.HorizontalLayout = !State.HorizontalLayout; _toolbar.LayoutToggle.IsChecked = State.HorizontalLayout; _canvas.InvalidateAndRender(true); }),
        ];
    }
}
