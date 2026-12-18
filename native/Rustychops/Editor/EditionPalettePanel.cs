using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AlphaTab.Model;

namespace Rustychops.Editor;

/// <summary>Guitar Pro-style left-docked Edition Palette (F2) with grouped voices, durations, techniques, dynamics, and bar tools.</summary>
public sealed class EditionPalettePanel : Border
{
    private bool _syncing;

    private readonly ToggleButton[] _voices = new ToggleButton[4];
    private readonly Dictionary<int, ToggleButton> _durations = new();
    private readonly ToggleButton _dot1, _dot2, _triplet, _rest, _tie;
    private readonly ToggleButton _palmMute, _letRing, _dead, _ghost, _hp, _slideOut, _slideIn, _bend, _vibrato, _harmonic, _pinch, _tap, _trill, _tremolo, _pickDown, _pickUp, _brush;
    private readonly Dictionary<DynamicValue, ToggleButton> _dynamics = new();
    private readonly ToggleButton _accent, _heavyAccent, _staccato, _grace, _cresc, _decresc;
    private readonly ToggleButton _repeatStart, _repeatEnd, _doubleBar;

    public event Action<int>? VoiceSelected;
    public event Action<int>? DurationSelected;
    public event Action<int>? DotsToggled;
    public event Action? TripletToggled;
    public event Action? RestRequested;
    public event Action? TieToggled;

    public event Action? PalmMuteToggled;
    public event Action? LetRingToggled;
    public event Action? DeadNoteToggled;
    public event Action? GhostNoteToggled;
    public event Action? HammerPullToggled;
    public event Action? SlideOutToggled;
    public event Action? SlideInToggled;
    public event Action? BendRequested;
    public event Action? VibratoToggled;
    public event Action<HarmonicType>? HarmonicToggled;
    public event Action? TapToggled;
    public event Action? TrillRequested;
    public event Action? TremoloToggled;
    public event Action<PickStroke>? PickStrokeToggled;
    public event Action? BrushToggled;

    public event Action<DynamicValue>? DynamicSelected;
    public event Action<AccentuationType>? AccentToggled;
    public event Action? StaccatoToggled;
    public event Action? GraceToggled;
    public event Action<CrescendoType>? CrescendoToggled;

    public event Action? RepeatStartToggled;
    public event Action? RepeatEndRequested;
    public event Action? DoubleBarToggled;
    public event Action? SectionRequested;
    public event Action? TempoRequested;
    public event Action? ChordRequested;
    public event Action? BeatTextRequested;
    public event Action? LyricsRequested;
    public event Action? AddBeatRequested;
    public event Action? RemoveBeatRequested;
    public event Action? InsertBarRequested;
    public event Action? DuplicateBarRequested;
    public event Action? DeleteBarRequested;

    public EditionPalettePanel()
    {
        Width = 178;
        Background = StudioTheme.BgPanel;
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(7, 8, 7, 8);
        Margin = new Thickness(0, 0, 8, 0);

        var stack = new StackPanel();

        // Header
        stack.Children.Add(new TextBlock
        {
            Text = "EDITION PALETTE",
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.Accent,
            Margin = new Thickness(3, 0, 3, 6)
        });

        // 1. Voices
        var voiceGrid = MakeGrid(4);
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var btn = MakeToggle($"V{i + 1}", $"Voice {i + 1}");
            btn.Click += (_, _) => { if (!_syncing) VoiceSelected?.Invoke(idx); };
            _voices[i] = btn;
            voiceGrid.Children.Add(btn);
        }
        stack.Children.Add(Section("VOICES", voiceGrid));

        // 2. Durations & Rhythm
        var durGrid = MakeGrid(4);
        foreach (var (dur, label, tip) in new (int, string, string)[]
        {
            (1, "1", "Whole note"),
            (2, "½", "Half note"),
            (4, "¼", "Quarter note"),
            (8, "⅛", "Eighth note"),
            (16, "16", "Sixteenth note"),
            (32, "32", "Thirty-second note"),
            (64, "64", "Sixty-fourth note"),
        })
        {
            int d = dur;
            var btn = MakeToggle(label, $"{tip} (+ / −)");
            btn.Click += (_, _) => { if (!_syncing) DurationSelected?.Invoke(d); };
            _durations[dur] = btn;
            durGrid.Children.Add(btn);
        }
        _rest = MakeToggle("R", "Rest (R)");
        _rest.Click += (_, _) => { if (!_syncing) RestRequested?.Invoke(); };
        durGrid.Children.Add(_rest);

        _dot1 = MakeToggle("•", "Dotted (.)");
        _dot1.Click += (_, _) => { if (!_syncing) DotsToggled?.Invoke(1); };
        _dot2 = MakeToggle("••", "Double dotted");
        _dot2.Click += (_, _) => { if (!_syncing) DotsToggled?.Invoke(2); };
        _triplet = MakeToggle("3", "Triplet (/)");
        _triplet.Click += (_, _) => { if (!_syncing) TripletToggled?.Invoke(); };
        _tie = MakeToggle("⌒", "Tie note (L)");
        _tie.Click += (_, _) => { if (!_syncing) TieToggled?.Invoke(); };

        durGrid.Children.Add(_dot1);
        durGrid.Children.Add(_dot2);
        durGrid.Children.Add(_triplet);
        durGrid.Children.Add(_tie);
        stack.Children.Add(Section("NOTE DURATION", durGrid));

        // 3. Guitar Techniques & Effects
        var techGrid = MakeGrid(4);
        _palmMute = MakeToggle("PM", "Palm mute (P)"); _palmMute.Click += (_, _) => { if (!_syncing) PalmMuteToggled?.Invoke(); };
        _letRing = MakeToggle("LR", "Let ring (I)"); _letRing.Click += (_, _) => { if (!_syncing) LetRingToggled?.Invoke(); };
        _dead = MakeToggle("X", "Dead note (X)"); _dead.Click += (_, _) => { if (!_syncing) DeadNoteToggled?.Invoke(); };
        _ghost = MakeToggle("(n)", "Ghost note (O)"); _ghost.Click += (_, _) => { if (!_syncing) GhostNoteToggled?.Invoke(); };

        _hp = MakeToggle("H/P", "Hammer-on / Pull-off (H)"); _hp.Click += (_, _) => { if (!_syncing) HammerPullToggled?.Invoke(); };
        _slideOut = MakeToggle("S/", "Legato slide out (S)"); _slideOut.Click += (_, _) => { if (!_syncing) SlideOutToggled?.Invoke(); };
        _slideIn = MakeToggle("/S", "Slide in from below"); _slideIn.Click += (_, _) => { if (!_syncing) SlideInToggled?.Invoke(); };
        _bend = MakeToggle("⤴", "Bend editor (B)"); _bend.Click += (_, _) => { if (!_syncing) BendRequested?.Invoke(); };

        _vibrato = MakeToggle("~~~", "Vibrato (V)"); _vibrato.Click += (_, _) => { if (!_syncing) VibratoToggled?.Invoke(); };
        _harmonic = MakeToggle("◇", "Natural harmonic (Y)"); _harmonic.Click += (_, _) => { if (!_syncing) HarmonicToggled?.Invoke(HarmonicType.Natural); };
        _pinch = MakeToggle("P.H", "Pinch harmonic (Alt+Y)"); _pinch.Click += (_, _) => { if (!_syncing) HarmonicToggled?.Invoke(HarmonicType.Pinch); };
        _tap = MakeToggle("T", "Tapping (T)"); _tap.Click += (_, _) => { if (!_syncing) TapToggled?.Invoke(); };

        _trill = MakeToggle("tr", "Trill"); _trill.Click += (_, _) => { if (!_syncing) TrillRequested?.Invoke(); };
        _tremolo = MakeToggle("///", "Tremolo picking"); _tremolo.Click += (_, _) => { if (!_syncing) TremoloToggled?.Invoke(); };
        _pickDown = MakeToggle("⊓", "Downstroke pick"); _pickDown.Click += (_, _) => { if (!_syncing) PickStrokeToggled?.Invoke(PickStroke.Down); };
        _pickUp = MakeToggle("∨", "Upstroke pick"); _pickUp.Click += (_, _) => { if (!_syncing) PickStrokeToggled?.Invoke(PickStroke.Up); };

        _brush = MakeToggle("↕", "Brush / Arpeggio"); _brush.Click += (_, _) => { if (!_syncing) BrushToggled?.Invoke(); };
        _grace = MakeToggle("♪", "Grace note"); _grace.Click += (_, _) => { if (!_syncing) GraceToggled?.Invoke(); };
        _accent = MakeToggle(">", "Accentuated (;)"); _accent.Click += (_, _) => { if (!_syncing) AccentToggled?.Invoke(AccentuationType.Normal); };
        _heavyAccent = MakeToggle("^", "Heavy accent"); _heavyAccent.Click += (_, _) => { if (!_syncing) AccentToggled?.Invoke(AccentuationType.Heavy); };

        foreach (var b in new[] { _palmMute, _letRing, _dead, _ghost, _hp, _slideOut, _slideIn, _bend, _vibrato, _harmonic, _pinch, _tap, _trill, _tremolo, _pickDown, _pickUp, _brush, _grace, _accent, _heavyAccent })
            techGrid.Children.Add(b);
        stack.Children.Add(Section("TECHNIQUES", techGrid));

        // 4. Dynamics & Articulation
        var dynGrid = MakeGrid(4);
        foreach (var (dyn, label) in new (DynamicValue, string)[]
        {
            (DynamicValue.PP, "pp"),
            (DynamicValue.P, "p"),
            (DynamicValue.MP, "mp"),
            (DynamicValue.MF, "mf"),
            (DynamicValue.F, "f"),
            (DynamicValue.FF, "ff"),
        })
        {
            var d = dyn;
            var btn = MakeToggle(label, $"Dynamic {label}");
            btn.Click += (_, _) => { if (!_syncing) DynamicSelected?.Invoke(d); };
            _dynamics[d] = btn;
            dynGrid.Children.Add(btn);
        }
        _staccato = MakeToggle("st.", "Staccato"); _staccato.Click += (_, _) => { if (!_syncing) StaccatoToggled?.Invoke(); };
        _cresc = MakeToggle("<", "Crescendo"); _cresc.Click += (_, _) => { if (!_syncing) CrescendoToggled?.Invoke(CrescendoType.Crescendo); };
        _decresc = MakeToggle(">", "Decrescendo"); _decresc.Click += (_, _) => { if (!_syncing) CrescendoToggled?.Invoke(CrescendoType.Decrescendo); };
        var chordBtn = MakeAction("Am", "Chord diagram (A)", () => ChordRequested?.Invoke());
        var textBtn = MakeAction("Txt", "Beat annotation", () => BeatTextRequested?.Invoke());
        var lyricBtn = MakeAction("Lyr", "Beat lyrics", () => LyricsRequested?.Invoke());

        dynGrid.Children.Add(_staccato);
        dynGrid.Children.Add(_cresc);
        dynGrid.Children.Add(_decresc);
        dynGrid.Children.Add(chordBtn);
        dynGrid.Children.Add(textBtn);
        dynGrid.Children.Add(lyricBtn);
        stack.Children.Add(Section("DYNAMICS & TEXT", dynGrid));

        // 5. Bar & Structure
        var barGrid = MakeGrid(3);
        _repeatStart = MakeToggle("|:", "Repeat open"); _repeatStart.Click += (_, _) => { if (!_syncing) RepeatStartToggled?.Invoke(); };
        _repeatEnd = MakeToggle(":|", "Repeat close & count"); _repeatEnd.Click += (_, _) => { if (!_syncing) RepeatEndRequested?.Invoke(); };
        _doubleBar = MakeToggle("||", "Double barline"); _doubleBar.Click += (_, _) => { if (!_syncing) DoubleBarToggled?.Invoke(); };

        barGrid.Children.Add(_repeatStart);
        barGrid.Children.Add(_repeatEnd);
        barGrid.Children.Add(_doubleBar);
        barGrid.Children.Add(MakeAction("§ Sec", "Section marker (Shift+Ins)", () => SectionRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("♩=", "Bar tempo change (Alt+T)", () => TempoRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("+Beat", "Insert beat (Ins)", () => AddBeatRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("−Beat", "Delete beat", () => RemoveBeatRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("+Bar", "Insert measure (Ctrl+Ins)", () => InsertBarRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("Dup", "Duplicate measure (Ctrl+D)", () => DuplicateBarRequested?.Invoke()));
        barGrid.Children.Add(MakeAction("−Bar", "Delete measure (Ctrl+Del)", () => DeleteBarRequested?.Invoke()));
        stack.Children.Add(Section("BAR & STRUCTURE", barGrid));

        Child = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }

    public void Sync(ScoreDocument doc, EditorState state)
    {
        _syncing = true;
        try
        {
            for (int i = 0; i < 4; i++) _voices[i].IsChecked = state.VoiceIndex == i;

            var voice = doc.Voice(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex);
            var beat = voice.Beats[Math.Clamp(state.BeatIndex, 0, voice.Beats.Count - 1)];
            var note = doc.GetNote(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex, state.BeatIndex, state.StringIndex);
            var master = doc.Score.MasterBars[state.BarIndex];
            var bar = doc.Score.Tracks[state.TrackIndex].Staves[state.StaffIndex].Bars[state.BarIndex];

            foreach (var (d, btn) in _durations) btn.IsChecked = (int)beat.Duration == d;
            _dot1.IsChecked = beat.Dots == 1;
            _dot2.IsChecked = beat.Dots == 2;
            _triplet.IsChecked = beat.TupletNumerator == 3;
            _rest.IsChecked = beat.IsRest;
            _tie.IsChecked = note?.IsTieDestination == true;

            _palmMute.IsChecked = beat.IsPalmMute || note?.IsPalmMute == true;
            _letRing.IsChecked = beat.IsLetRing || note?.IsLetRing == true;
            _dead.IsChecked = note?.IsDead == true;
            _ghost.IsChecked = note?.IsGhost == true;
            _hp.IsChecked = note?.IsHammerPullOrigin == true;
            _slideOut.IsChecked = note != null && note.SlideOutType != SlideOutType.None;
            _slideIn.IsChecked = note != null && note.SlideInType != SlideInType.None;
            _bend.IsChecked = note?.HasBend == true;
            _vibrato.IsChecked = note != null && note.Vibrato != VibratoType.None;
            _harmonic.IsChecked = note?.HarmonicType == HarmonicType.Natural;
            _pinch.IsChecked = note?.HarmonicType == HarmonicType.Pinch;
            _tap.IsChecked = beat.Tap;
            _trill.IsChecked = note?.IsTrill == true;
            _tremolo.IsChecked = beat.IsTremolo;
            _pickDown.IsChecked = beat.PickStroke == PickStroke.Down;
            _pickUp.IsChecked = beat.PickStroke == PickStroke.Up;
            _brush.IsChecked = beat.BrushType != BrushType.None;

            foreach (var (dyn, btn) in _dynamics) btn.IsChecked = beat.Dynamics == dyn;
            _accent.IsChecked = note?.Accentuated == AccentuationType.Normal;
            _heavyAccent.IsChecked = note?.Accentuated == AccentuationType.Heavy;
            _staccato.IsChecked = note?.IsStaccato == true;
            _grace.IsChecked = beat.GraceType != GraceType.None;
            _cresc.IsChecked = beat.Crescendo == CrescendoType.Crescendo;
            _decresc.IsChecked = beat.Crescendo == CrescendoType.Decrescendo;

            _repeatStart.IsChecked = master.IsRepeatStart;
            _repeatEnd.IsChecked = master.IsRepeatEnd;
            _doubleBar.IsChecked = bar.BarLineRight == BarLineStyle.LightLight;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static UniformGrid MakeGrid(int cols) => new() { Columns = cols };

    private static StackPanel Section(string title, UIElement content)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        sp.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextDim,
            Margin = new Thickness(3, 2, 3, 3)
        });
        sp.Children.Add(content);
        return sp;
    }

    private static ToggleButton MakeToggle(string label, string tooltip)
    {
        var tb = new ToggleButton { Content = label, ToolTip = tooltip };
        tb.SetResourceReference(StyleProperty, "PaletteToggle");
        return tb;
    }

    private static Button MakeAction(string label, string tooltip, Action onClick)
    {
        var btn = new Button { Content = label, ToolTip = tooltip };
        btn.SetResourceReference(StyleProperty, "PaletteAction");
        btn.Click += (_, _) => onClick();
        return btn;
    }
}
