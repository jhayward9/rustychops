using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AlphaTab.Model;

namespace Rustychops.Editor;

/// <summary>Guitar Pro-style right-docked Inspector with Song (F5), Track (F6), and Bar/Beat tabs styled with StudioTheme.</summary>
public sealed class EditorInspectorPanel : Border
{
    public readonly TabControl Tabs;

    // Song tab (F5)
    private readonly TextBox _title = DarkBox(), _subTitle = DarkBox(), _artist = DarkBox(), _album = DarkBox(), _words = DarkBox(), _music = DarkBox(), _copyright = DarkBox(), _tempo = DarkBox();

    // Track tab (F6)
    private readonly TextBox _trackName = DarkBox(), _trackShort = DarkBox();
    private readonly ComboBox _instrument = DarkCombo();
    private readonly ComboBox _tuningPreset = DarkCombo();
    private readonly ComboBox _capo = DarkCombo();
    private readonly CheckBox _showStandard = DarkCheck("Standard notation");
    private readonly CheckBox _showTab = DarkCheck("Tablature");
    private readonly CheckBox _showSlash = DarkCheck("Slash rhythm");
    private readonly Slider _volumeSlider = new() { Minimum = 0, Maximum = 16, Value = 15, IsSnapToTickEnabled = true, TickFrequency = 1 };
    private readonly TextBlock _volumeValue = new() { FontSize = 11, FontFamily = StudioTheme.MonoFont, Foreground = StudioTheme.TextMuted };
    private readonly CheckBox _trackMute = DarkCheck("Mute");
    private readonly CheckBox _trackSolo = DarkCheck("Solo");
    private readonly StackPanel _tuningStringsPanel = new();

    // Bar / Beat tab
    private readonly ComboBox _numerator = DarkCombo(), _denominator = DarkCombo(), _key = DarkCombo(), _mode = DarkCombo(), _tripletFeel = DarkCombo();
    private readonly TextBox _barTempo = DarkBox(), _sectionText = DarkBox(), _beatText = DarkBox();
    private readonly TextBlock _rhythmSummary = new() { FontSize = 11.5, Foreground = StudioTheme.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
    private readonly WrapPanel _quickFretPanel = new();
    private readonly List<TextBox> _quickFrets = [];

    private bool _loading;

    private static readonly (string Label, int Program)[] Instruments =
    [
        ("Acoustic Guitar · Steel", 25),
        ("Acoustic Guitar · Nylon", 24),
        ("Electric Guitar · Clean", 27),
        ("Electric Guitar · Jazz", 26),
        ("Electric Guitar · Muted", 28),
        ("Electric Guitar · Overdrive", 29),
        ("Electric Guitar · Distortion", 30),
        ("Electric Bass · Finger", 33),
        ("Electric Bass · Pick", 34),
        ("Acoustic Grand Piano", 0),
        ("String Ensemble", 48),
        ("Synth Lead", 80),
    ];

    public event Action<string, string, string, string, string, string, string, int>? SongMetadataApplied;
    public event Action<string, string, int, int, bool, bool>? TrackSettingsApplied;
    public event Action<bool, bool, bool>? StaffDisplayApplied;
    public event Action<int[], int>? StaffTuningApplied;
    public event Action? AddTrackRequested;
    public event Action? RemoveTrackRequested;
    public event Action<int, int, int, bool, TripletFeel, int?, string>? BarSettingsApplied;
    public event Action<int, int>? QuickFretChanged;
    public event Action<string>? BeatTextChanged;
    public event Action? SplitRestRequested;

    public EditorInspectorPanel()
    {
        Width = 264;
        Background = StudioTheme.BgPanel;
        BorderBrush = StudioTheme.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(10, 8, 10, 10);
        Margin = new Thickness(8, 0, 0, 0);

        Tabs = new TabControl();
        Tabs.SetResourceReference(StyleProperty, "DarkTabControl");

        Tabs.Items.Add(MakeTab("Song", BuildSongTab()));
        Tabs.Items.Add(MakeTab("Track", BuildTrackTab()));
        Tabs.Items.Add(MakeTab("Bar", BuildBarTab()));

        Child = Tabs;
    }

    public void SelectSongTab() => Tabs.SelectedIndex = 0;
    public void SelectTrackTab() => Tabs.SelectedIndex = 1;
    public void SelectBarTab() => Tabs.SelectedIndex = 2;

    private UIElement BuildSongTab()
    {
        var sp = new StackPanel();
        sp.Children.Add(SectionTitle("SONG INFORMATION (F5)"));
        sp.Children.Add(Field("Title", _title));
        sp.Children.Add(Field("Subtitle", _subTitle));
        sp.Children.Add(Field("Artist", _artist));
        sp.Children.Add(Field("Album", _album));
        sp.Children.Add(Field("Initial Tempo (BPM)", _tempo));
        sp.Children.Add(Field("Words", _words));
        sp.Children.Add(Field("Music", _music));
        sp.Children.Add(Field("Copyright", _copyright));

        var apply = new Button { Content = "Apply Song Details", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(10, 7, 10, 7) };
        apply.SetResourceReference(StyleProperty, "AccentButton");
        apply.Click += (_, _) =>
        {
            if (int.TryParse(_tempo.Text, out var bpm))
                SongMetadataApplied?.Invoke(_title.Text, _subTitle.Text, _artist.Text, _album.Text, _words.Text, _music.Text, _copyright.Text, bpm);
        };
        sp.Children.Add(apply);

        return WrapScroll(sp);
    }

    private UIElement BuildTrackTab()
    {
        var sp = new StackPanel();
        sp.Children.Add(SectionTitle("TRACK PROPERTIES (F6)"));
        sp.Children.Add(Field("Track name", _trackName));
        sp.Children.Add(Field("Short name", _trackShort));

        _instrument.ItemsSource = Instruments.Select(i => i.Label).ToArray();
        sp.Children.Add(Field("Instrument / Sound", _instrument));

        var volHeader = new DockPanel { Margin = new Thickness(0, 4, 0, 2) };
        DockPanel.SetDock(_volumeValue, Dock.Right);
        volHeader.Children.Add(_volumeValue);
        volHeader.Children.Add(new TextBlock { Text = "Volume", FontSize = 11, Foreground = StudioTheme.TextMuted });
        sp.Children.Add(volHeader);
        _volumeSlider.SetResourceReference(StyleProperty, "StudioSlider");
        _volumeSlider.ValueChanged += (_, _) => _volumeValue.Text = $"{(int)_volumeSlider.Value}/16";
        sp.Children.Add(_volumeSlider);

        var msRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        msRow.Children.Add(_trackMute);
        _trackSolo.Margin = new Thickness(16, 0, 0, 0);
        msRow.Children.Add(_trackSolo);
        sp.Children.Add(msRow);

        var applyTrack = new Button { Content = "Apply Track Sound", Margin = new Thickness(0, 2, 0, 10), Padding = new Thickness(10, 6, 10, 6) };
        applyTrack.SetResourceReference(StyleProperty, "AccentButton");
        applyTrack.Click += (_, _) =>
        {
            int program = _instrument.SelectedIndex >= 0 ? Instruments[_instrument.SelectedIndex].Program : 25;
            TrackSettingsApplied?.Invoke(_trackName.Text, _trackShort.Text, program, (int)_volumeSlider.Value, _trackMute.IsChecked == true, _trackSolo.IsChecked == true);
        };
        sp.Children.Add(applyTrack);

        sp.Children.Add(Divider());
        sp.Children.Add(SectionTitle("TUNING & CAPO"));
        _tuningPreset.ItemsSource = ScoreLibrary.Tunings.Keys.ToArray();
        sp.Children.Add(Field("Tuning preset", _tuningPreset));
        _capo.ItemsSource = Enumerable.Range(0, 13).Select(c => c == 0 ? "No capo" : $"Capo · Fret {c}").ToArray();
        sp.Children.Add(Field("Capo", _capo));
        sp.Children.Add(_tuningStringsPanel);

        var applyTuning = new Button { Content = "Apply Tuning & Capo", Margin = new Thickness(0, 6, 0, 10), Padding = new Thickness(10, 6, 10, 6) };
        applyTuning.Click += (_, _) =>
        {
            if (_tuningPreset.SelectedItem is string key && ScoreLibrary.Tunings.TryGetValue(key, out var tuning))
                StaffTuningApplied?.Invoke(tuning, Math.Max(0, _capo.SelectedIndex));
        };
        sp.Children.Add(applyTuning);

        sp.Children.Add(Divider());
        sp.Children.Add(SectionTitle("NOTATION DISPLAY"));
        sp.Children.Add(_showStandard);
        sp.Children.Add(_showTab);
        sp.Children.Add(_showSlash);
        foreach (var cb in new[] { _showStandard, _showTab, _showSlash })
            cb.Click += (_, _) => { if (!_loading) StaffDisplayApplied?.Invoke(_showStandard.IsChecked == true, _showTab.IsChecked == true, _showSlash.IsChecked == true); };

        sp.Children.Add(Divider());
        sp.Children.Add(SectionTitle("MANAGE TRACKS"));
        var trackActions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 4) };
        var addTrack = new Button { Content = "+ Add Track", Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(6, 6, 6, 6) };
        addTrack.Click += (_, _) => AddTrackRequested?.Invoke();
        var remTrack = new Button { Content = "Remove Track", Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(6, 6, 6, 6) };
        remTrack.Click += (_, _) => RemoveTrackRequested?.Invoke();
        trackActions.Children.Add(addTrack);
        trackActions.Children.Add(remTrack);
        sp.Children.Add(trackActions);

        return WrapScroll(sp);
    }

    private UIElement BuildBarTab()
    {
        var sp = new StackPanel();
        sp.Children.Add(SectionTitle("MEASURE SETTINGS"));
        sp.Children.Add(_rhythmSummary);

        var sigGrid = new UniformGrid { Columns = 2 };
        _numerator.ItemsSource = Enumerable.Range(1, 16).ToArray();
        _denominator.ItemsSource = new[] { 2, 4, 8, 16 };
        var numField = Field("Time num.", _numerator); numField.Margin = new Thickness(0, 0, 4, 6);
        var denField = Field("Time den.", _denominator); denField.Margin = new Thickness(4, 0, 0, 6);
        sigGrid.Children.Add(numField);
        sigGrid.Children.Add(denField);
        sp.Children.Add(sigGrid);

        _key.ItemsSource = Enumerable.Range(-7, 15).Select(k => $"{ScoreInfo.MajorKeys[k + 7]} maj / {ScoreInfo.MinorKeys[k + 7]} min").ToArray();
        _mode.ItemsSource = new[] { "Major", "Minor" };
        _tripletFeel.ItemsSource = new[] { "Straight", "Triplet 8th (Swing)", "Triplet 16th", "Dotted 8th", "Dotted 16th" };
        sp.Children.Add(Field("Key signature", _key));
        sp.Children.Add(Field("Key mode", _mode));
        sp.Children.Add(Field("Triplet / Swing feel", _tripletFeel));
        sp.Children.Add(Field("Bar tempo override (blank = inherit)", _barTempo));
        sp.Children.Add(Field("Section marker name", _sectionText));

        var applyBar = new Button { Content = "Apply Measure Settings", Margin = new Thickness(0, 4, 0, 8), Padding = new Thickness(10, 6, 10, 6) };
        applyBar.SetResourceReference(StyleProperty, "AccentButton");
        applyBar.Click += (_, _) =>
        {
            if (_numerator.SelectedItem is int num && _denominator.SelectedItem is int den && _key.SelectedIndex >= 0)
            {
                var feel = _tripletFeel.SelectedIndex switch
                {
                    1 => TripletFeel.Triplet8th,
                    2 => TripletFeel.Triplet16th,
                    3 => TripletFeel.Dotted8th,
                    4 => TripletFeel.Dotted16th,
                    _ => TripletFeel.NoTripletFeel
                };
                int? barBpm = int.TryParse(_barTempo.Text, out var parsed) ? parsed : null;
                BarSettingsApplied?.Invoke(num, den, _key.SelectedIndex - 7, _mode.SelectedIndex == 1, feel, barBpm, _sectionText.Text);
            }
        };
        sp.Children.Add(applyBar);

        var splitBtn = new Button { Content = "Split full-measure rest", Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(8, 5, 8, 5) };
        splitBtn.Click += (_, _) => SplitRestRequested?.Invoke();
        sp.Children.Add(splitBtn);

        sp.Children.Add(Divider());
        sp.Children.Add(SectionTitle("SELECTED BEAT"));
        sp.Children.Add(Field("Beat annotation", _beatText));
        var applyText = new Button { Content = "Set Beat Text", Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(8, 5, 8, 5) };
        applyText.Click += (_, _) => BeatTextChanged?.Invoke(_beatText.Text);
        sp.Children.Add(applyText);

        sp.Children.Add(new TextBlock
        {
            Text = "Quick fret grid (or type 0–9 directly on tab)",
            FontSize = 10.5,
            Foreground = StudioTheme.TextDim,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 4)
        });
        sp.Children.Add(_quickFretPanel);

        return WrapScroll(sp);
    }

    public void Sync(ScoreDocument doc, EditorState state)
    {
        _loading = true;
        try
        {
            var score = doc.Score;
            var track = score.Tracks[state.TrackIndex];
            var staff = track.Staves[state.StaffIndex];
            var bar = staff.Bars[state.BarIndex];
            var master = score.MasterBars[state.BarIndex];
            var voice = doc.Voice(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex);
            var beat = voice.Beats[Math.Clamp(state.BeatIndex, 0, voice.Beats.Count - 1)];

            // Song tab
            _title.Text = score.Title ?? "";
            _subTitle.Text = score.SubTitle ?? "";
            _artist.Text = score.Artist ?? "";
            _album.Text = score.Album ?? "";
            _words.Text = score.Words ?? "";
            _music.Text = score.Music ?? "";
            _copyright.Text = score.Copyright ?? "";
            _tempo.Text = score.Tempo.ToString("0");

            // Track tab
            _trackName.Text = track.Name ?? "";
            _trackShort.Text = track.ShortName ?? "";
            int progIdx = Array.FindIndex(Instruments, i => i.Program == (int)track.PlaybackInfo.Program);
            _instrument.SelectedIndex = progIdx >= 0 ? progIdx : 0;
            _volumeSlider.Value = Math.Clamp((int)track.PlaybackInfo.Volume, 0, 16);
            _volumeValue.Text = $"{(int)_volumeSlider.Value}/16";
            _trackMute.IsChecked = track.PlaybackInfo.IsMute;
            _trackSolo.IsChecked = track.PlaybackInfo.IsSolo;

            _showStandard.IsChecked = staff.ShowStandardNotation;
            _showTab.IsChecked = staff.ShowTablature;
            _showSlash.IsChecked = staff.ShowSlash;

            var currentTuning = staff.Tuning.Select(t => (int)t).ToArray();
            var matchedPreset = ScoreLibrary.Tunings.FirstOrDefault(kv => kv.Value.SequenceEqual(currentTuning)).Key;
            _tuningPreset.SelectedItem = matchedPreset ?? ScoreLibrary.Tunings.Keys.First();
            _capo.SelectedIndex = Math.Clamp((int)staff.Capo, 0, 12);

            _tuningStringsPanel.Children.Clear();
            if (currentTuning.Length > 0)
            {
                var names = string.Join(" · ", currentTuning.Select((midi, i) => $"{i + 1}:{PitchDetector.Describe(440 * Math.Pow(2, (midi - 69) / 12.0)).Name}"));
                _tuningStringsPanel.Children.Add(new TextBlock
                {
                    Text = $"Strings (high→low): {names}",
                    FontSize = 10.5,
                    FontFamily = StudioTheme.MonoFont,
                    Foreground = StudioTheme.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }

            // Bar tab
            var rhythmState = doc.GetBarRhythmState(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex);
            _rhythmSummary.Text = doc.RhythmSummary(state.TrackIndex, state.StaffIndex, state.BarIndex, state.VoiceIndex);
            _rhythmSummary.Foreground = rhythmState switch
            {
                BarRhythmState.Overfull => StudioTheme.Rose,
                BarRhythmState.Incomplete => StudioTheme.Amber,
                _ => StudioTheme.Emerald
            };

            _numerator.SelectedItem = (int)master.TimeSignatureNumerator;
            _denominator.SelectedItem = (int)master.TimeSignatureDenominator;
            _key.SelectedIndex = Math.Clamp((int)bar.KeySignature + 7, 0, 14);
            _mode.SelectedIndex = bar.KeySignatureType == KeySignatureType.Minor ? 1 : 0;
            _tripletFeel.SelectedIndex = master.TripletFeel switch
            {
                TripletFeel.Triplet8th => 1,
                TripletFeel.Triplet16th => 2,
                TripletFeel.Dotted8th => 3,
                TripletFeel.Dotted16th => 4,
                _ => 0
            };
            var barTempoAuto = master.TempoAutomations.FirstOrDefault();
            _barTempo.Text = barTempoAuto != null ? barTempoAuto.Value.ToString("0") : "";
            _sectionText.Text = master.Section?.Text ?? "";
            _beatText.Text = beat.Text ?? "";

            // Quick fret grid (accessible fallback + immediate sync)
            _quickFretPanel.Children.Clear();
            _quickFrets.Clear();
            for (int i = 0; i < staff.Tuning.Count; i++)
            {
                int uiString = i;
                int internalStr = staff.Tuning.Count - i;
                var note = beat.Notes.FirstOrDefault(n => (int)n.String == internalStr);
                var box = DarkBox();
                box.Width = 42;
                box.Text = note != null ? note.Fret.ToString("0") : "";
                box.ToolTip = $"String {i + 1}: fret 0–36, blank clears";
                box.LostFocus += (_, _) =>
                {
                    if (_loading) return;
                    if (string.IsNullOrWhiteSpace(box.Text)) QuickFretChanged?.Invoke(uiString, -1);
                    else if (int.TryParse(box.Text, out var f) && f is >= 0 and <= 36) QuickFretChanged?.Invoke(uiString, f);
                };
                _quickFrets.Add(box);
                var noteName = PitchDetector.Describe(440 * Math.Pow(2, (staff.Tuning[i] - 69) / 12.0)).Name;
                var cell = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };
                cell.Children.Add(new TextBlock { Text = $"{i + 1}·{noteName}", FontSize = 10, Foreground = uiString == state.StringIndex ? StudioTheme.Accent : StudioTheme.TextMuted });
                cell.Children.Add(box);
                _quickFretPanel.Children.Add(cell);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private static TabItem MakeTab(string header, UIElement content)
    {
        var tab = new TabItem { Header = header, Content = content };
        tab.SetResourceReference(StyleProperty, "DarkTabItem");
        return tab;
    }

    private static ScrollViewer WrapScroll(UIElement child) => new()
    {
        Content = child,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Padding = new Thickness(0, 2, 4, 2)
    };

    private static TextBlock SectionTitle(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = FontWeights.Bold,
        Foreground = StudioTheme.Accent,
        Margin = new Thickness(0, 2, 0, 6)
    };

    private static Border Divider() => new() { Height = 1, Background = StudioTheme.BorderSubtle, Margin = new Thickness(0, 8, 0, 8) };

    private static StackPanel Field(string label, UIElement input)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = StudioTheme.TextMuted, Margin = new Thickness(0, 0, 0, 3) });
        sp.Children.Add(input);
        return sp;
    }

    private static TextBox DarkBox()
    {
        var tb = new TextBox { Height = 28 };
        tb.SetResourceReference(StyleProperty, "DarkTextBox");
        return tb;
    }

    private static ComboBox DarkCombo()
    {
        var cb = new ComboBox { Height = 28 };
        cb.SetResourceReference(StyleProperty, "DarkComboBox");
        return cb;
    }

    private static CheckBox DarkCheck(string label) => new()
    {
        Content = label,
        Foreground = StudioTheme.TextSecondary,
        FontSize = 12,
        Margin = new Thickness(0, 3, 0, 3),
        Cursor = System.Windows.Input.Cursors.Hand
    };
}
