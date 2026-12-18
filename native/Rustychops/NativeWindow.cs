using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Synth;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using ScoreView = AlphaTab.Wpf.AlphaTab;

namespace Rustychops;

/// <summary>The application uses WPF controls throughout, including native score rendering.</summary>
public sealed class NativeWindow : Window
{
    private static readonly Brush BackgroundBrush = StudioTheme.BgBase;
    private static readonly Brush PanelBrush = StudioTheme.BgPanel;
    private static readonly Brush Accent = StudioTheme.Accent;
    private static readonly Brush Muted = StudioTheme.TextMuted;

    private readonly PracticeStore _store;
    private readonly string? _storePath;
    private readonly ScoreLibrary _scoreLibrary;
    private readonly ScoreEditorPage _editor;
    private readonly Rustychops.Editor.NoteAuditionSynth _auditionSynth = new();
    private readonly LearnPage _learn;
    private Score? _beforeLesson;
    private Action? _restoreLessonPlayback;
    private int _lessonPlaybackVersion;
    private readonly AudioInput _audio = new();
    private readonly ScoreView _score = new();
    private readonly Grid _practice = new(), _settings = new(), _libraryPage = new();
    private readonly NewScorePage _newScorePage = new();

    // Sidebar & navigation elements
    private ColumnDefinition _sidebarColumn = null!;
    private bool _sidebarCollapsed;
    private readonly List<FrameworkElement> _sidebarLabels = [];
    private Button _collapseBtn = null!;
    private Button _navPractice = null!, _navLibraryHeader = null!, _navLearn = null!, _navProfile = null!, _navSettings = null!;
    private TextBlock _libraryCountBadge = null!;
    private Ellipse _sidebarAudioDot = null!;
    private TextBlock _sidebarAudioLabel = null!;
    private readonly Expander _libraryMenu = new();

    // Top utility header elements
    private TextBlock _headerEyebrow = null!, _headerTitle = null!;
    private Ellipse _statusDot = null!;
    private readonly TextBlock _status = new() { Text = "Loading…", FontSize = 11, Foreground = StudioTheme.TextMuted, VerticalAlignment = VerticalAlignment.Center };

    // Practice metadata & score toolbar elements
    private TextBlock _metaTuning = null!, _metaBpm = null!, _metaTimeSig = null!, _metaBars = null!;
    private Border _rangePill = null!;
    private TextBlock _rangePillText = null!;
    private Button _saveRegionBtn = null!, _clearRangeBtn = null!, _quickSaveRegionBtn = null!;
    private Button _themeDarkBtn = null!, _themePaperBtn = null!;
    private TextBlock _zoomReadout = null!;
    private bool _scoreDarkTheme = true;
    private int _scoreZoomPercent = 100;

    // Transport elements
    private readonly Button _play = new();
    private readonly TextBlock _timeCurrent = new() { Text = "0:00", FontSize = 13, FontWeight = FontWeights.Medium, Foreground = Brushes.White, FontFamily = StudioTheme.MonoFont };
    private readonly TextBlock _timeTotal = new() { Text = " / 0:12", FontSize = 13, Foreground = StudioTheme.TextDim, FontFamily = StudioTheme.MonoFont };
    private readonly TextBlock _barBeat = new() { Text = "Bar 1 · Beat 1", FontSize = 10, Foreground = StudioTheme.TextMuted, FontFamily = StudioTheme.MonoFont };
    private readonly TextBlock _speedText = new() { Text = "75%", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, FontFamily = StudioTheme.MonoFont, Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _effectiveBpm = new() { Text = "75 BPM eff.", FontSize = 10, Foreground = StudioTheme.TextDim, FontFamily = StudioTheme.MonoFont };
    private readonly Slider _speed = new() { Minimum = 25, Maximum = 150, Value = 75, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly Dictionary<int, Button> _speedPresets = [];
    private ToggleButton? _loopToggle, _metronomeToggle, _countInToggle;

    // Mixer & regions elements
    private readonly StackPanel _recent = new(), _tracks = new(), _regions = new();
    private TextBlock _trackCountLabel = null!;

    // Library & audio settings elements
    private readonly StackPanel _libraryEntries = new();
    private readonly TextBlock _libraryStatus = Text("Scores you add or create are saved locally.", 12, StudioTheme.TextMuted);
    private readonly TextBlock _audioStatus = Text("Connecting your guitar audio input…", 12, StudioTheme.TextMuted);
    private readonly TextBlock _meterText = Text("No signal", 14);
    private readonly TextBlock _note = Text("—", 64);
    private readonly TextBlock _tuning = Text("Waiting for guitar input", 14);
    private readonly TextBlock _frequency = Text("", 12, StudioTheme.TextMuted);
    private readonly ComboBox _input = new(), _output = new(), _channel = new(), _reference = new();
    private readonly ProgressBar _meter = new() { Minimum = -60, Maximum = 0, Value = -60, Height = 24, Foreground = StudioTheme.Accent };
    private readonly Slider _tuner = new() { Minimum = -50, Maximum = 50, Value = 0, IsHitTestVisible = false, Focusable = false };

    // Overlays (Shortcuts modal & toast)
    private Grid _shortcutsModal = null!;
    private Border _toastBorder = null!;
    private TextBlock _toastText = null!;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(2400) };

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private string _currentPath = "sample";
    private string _currentSongTitle = "Getting Started — C Major Run";
    private int _baseTempo = 100;
    private bool _initialized, _refreshing;
    private bool _settingsVisible;
    private bool _outputRestored;
    private bool _countInEnabled = true;
    private bool _isPlaying;
    private int _devicePollTicks;
    private int _editorPlaybackVersion;
    private bool? _sidebarWasCollapsedBeforeEditor;
    private string _deviceSignature = "";

    public bool ScoreReady => _score.Api?.IsReadyForPlayback == true;
    public string CurrentStatus => _status.Text;
    public bool GuitarConnected => _audio.Running;
    public int GuitarConnectionVersion => _audio.SessionVersion;
    public AlphaTabApiBase<ScoreView> PracticeApi => _score.Api ?? throw new InvalidOperationException("Score engine is not ready.");

    public NativeWindow(PracticeStore? store = null, string? storePath = null)
    {
        _storePath = storePath;
        _store = store ?? PracticeStore.Load();
        _scoreLibrary = new ScoreLibrary(_store, storePath);
        _editor = new ScoreEditorPage(_scoreLibrary);
        _learn = new LearnPage(storePath == null ? null : System.IO.Path.ChangeExtension(System.IO.Path.GetFullPath(storePath), ".learn.json"));

        Title = "Rustychops — Desktop Practice Lab";
        // WPF dimensions use logical pixels. Keep restored bounds inside the desktop
        // work area so display scaling cannot place the title bar off screen.
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(1440, workArea.Width);
        Height = Math.Min(940, workArea.Height);
        MinWidth = Math.Min(1000, workArea.Width);
        MinHeight = Math.Min(720, workArea.Height);
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = BackgroundBrush;
        Foreground = StudioTheme.TextPrimary;
        FontFamily = StudioTheme.SansFont;

        Resources.MergedDictionaries.Add(StudioTheme.CreateResources());

        // Root container holds the main shell plus modal & toast overlays
        var root = new Grid();
        var shell = new Grid();
        _sidebarColumn = new ColumnDefinition { Width = new GridLength(256) };
        shell.ColumnDefinitions.Add(_sidebarColumn);
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        shell.Children.Add(BuildSidebar());

        // Right column: Top Utility Header + Dynamic Page Workspace
        var rightColumn = new Grid();
        rightColumn.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rightColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(rightColumn, 1);

        var header = BuildTopHeader();
        rightColumn.Children.Add(header);

        var workspace = new Grid { Margin = new Thickness(24, 16, 24, 18) };
        Grid.SetRow(workspace, 1);
        rightColumn.Children.Add(workspace);

        BuildPractice();
        BuildSettings();
        BuildLibrary();

        workspace.Children.Add(_practice);
        workspace.Children.Add(_settings);
        workspace.Children.Add(_libraryPage);
        workspace.Children.Add(_newScorePage);
        workspace.Children.Add(_editor);
        workspace.Children.Add(_learn);

        _settings.Visibility = _libraryPage.Visibility = _newScorePage.Visibility = _editor.Visibility = _learn.Visibility = Visibility.Collapsed;

        shell.Children.Add(rightColumn);
        root.Children.Add(shell);
        root.Children.Add(BuildShortcutsModal());
        root.Children.Add(BuildToastHost());
        Content = root;

        WireLearnAndEditorEvents();

        _audio.Stopped += message =>
        {
            var version = _audio.SessionVersion;
            Dispatcher.BeginInvoke(() =>
            {
                if (version != _audio.SessionVersion) return;
                _audio.Stop();
                _audioStatus.Text = $"{message} Retrying the guitar connection automatically.";
                UpdateSidebarAudioStatus();
            });
        };

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toastBorder.Visibility = Visibility.Collapsed; };
        PreviewKeyDown += HandleKeyDown;
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) _learn.PausePractice(); };
        Loaded += (_, _) => { RefreshDevices(); StartInput(); };
        _timer.Tick += (_, _) => ReadAudio();
        _timer.Start();
        Closing += (_, args) =>
        {
            if (!CanLeaveEditor()) { args.Cancel = true; return; }
            _learn.Shutdown();
            _timer.Stop();
            _toastTimer.Stop();
            _audio.Dispose();
            _auditionSynth.Dispose();
            // alphaTab 1.8.4 throws from its worker cancellation on Destroy. Release native
            // playback explicitly; its background worker exits with the application process.
            _score.Api?.Stop();
            _score.Api?.Player?.Output.Destroy();
            Save();
        };

        SetActiveNav("practice");
        RefreshRecent();
        UpdateLibraryBadge();
        UpdateSidebarAudioStatus();
    }

    private Border BuildSidebar()
    {
        var sidebarGrid = new Grid();
        sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top scrollable content: Brand + Primary Nav + Divider + Recent Scores
        var topStack = new StackPanel();

        // Brand Header
        var brandRow = new DockPanel { Margin = new Thickness(14, 16, 12, 14) };
        _collapseBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            ToolTip = "Toggle sidebar",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.PanelClose, 15)
        };
        _collapseBtn.Click += (_, _) => ToggleSidebarCollapse();
        DockPanel.SetDock(_collapseBtn, Dock.Right);
        brandRow.Children.Add(_collapseBtn);

        var brandLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var brandBadge = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(8),
            Background = StudioTheme.AccentMuted,
            BorderBrush = StudioTheme.AccentBorder,
            BorderThickness = new Thickness(1),
            Child = StudioTheme.Icon(StudioTheme.Icons.BrandNote, 16, StudioTheme.Accent, 2.2)
        };
        _sidebarLabels.Add(brandBadge);
        brandLeft.Children.Add(brandBadge);

        var brandTitles = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brandTitles.Children.Add(new TextBlock
        {
            Text = "Rustychops",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.Accent
        });
        brandTitles.Children.Add(new TextBlock
        {
            Text = "Desktop Practice Lab",
            FontSize = 11,
            Foreground = StudioTheme.TextMuted
        });
        _sidebarLabels.Add(brandTitles);
        brandLeft.Children.Add(brandTitles);
        brandRow.Children.Add(brandLeft);
        topStack.Children.Add(brandRow);

        // Primary Navigation
        var navStack = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };

        _navPractice = CreateNavButton(StudioTheme.Icons.Music, "Practice", () => ShowSettings(false));
        navStack.Children.Add(_navPractice);

        // Library Expander (keeps Expander with Button header for Rustychops.Checks compatibility)
        _libraryCountBadge = new TextBlock
        {
            Text = "0",
            FontSize = 10,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextMuted
        };
        var countPill = new Border
        {
            Background = StudioTheme.Hex("#0DFFFFFF"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(0, 0, 20, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _libraryCountBadge
        };
        _sidebarLabels.Add(countPill);

        _navLibraryHeader = CreateNavButton(StudioTheme.Icons.Library, "Library", () =>
        {
            if (ShowLibrary()) _libraryMenu.IsExpanded = true;
        }, countPill);

        var libraryOptions = new StackPanel { Margin = new Thickness(26, 2, 4, 4) };
        libraryOptions.Children.Add(CreateSubNavButton("Open score", OpenScore));
        libraryOptions.Children.Add(CreateSubNavButton("Add score", AddScore));
        libraryOptions.Children.Add(CreateSubNavButton("New score", ShowNewScore));
        _sidebarLabels.Add(libraryOptions);

        _libraryMenu.Style = (Style)Resources["SidebarExpander"];
        _libraryMenu.Header = _navLibraryHeader;
        _libraryMenu.Content = libraryOptions;
        _libraryMenu.Expanded += (_, _) => ShowLibrary();
        navStack.Children.Add(_libraryMenu);

        _navLearn = CreateNavButton(StudioTheme.Icons.GraduationCap, "Learn", () => ShowLearn(false));
        navStack.Children.Add(_navLearn);

        _navProfile = CreateNavButton(StudioTheme.Icons.User, "Profile", () => ShowLearn(true));
        navStack.Children.Add(_navProfile);

        topStack.Children.Add(navStack);

        // Divider
        var divider = new Border { Height = 1, Background = StudioTheme.BorderSubtle, Margin = new Thickness(14, 14, 14, 12) };
        topStack.Children.Add(divider);

        // Recent Scores section
        var recentContainer = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
        var recentHeader = new DockPanel { Margin = new Thickness(6, 0, 6, 6) };
        var viewAll = new Button
        {
            Style = (Style)Resources["LinkButton"],
            Content = "View all",
            VerticalAlignment = VerticalAlignment.Center
        };
        viewAll.Click += (_, _) => ShowLibrary();
        DockPanel.SetDock(viewAll, Dock.Right);
        recentHeader.Children.Add(viewAll);
        recentHeader.Children.Add(new TextBlock
        {
            Text = "RECENT SCORES",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        });
        recentContainer.Children.Add(recentHeader);
        recentContainer.Children.Add(_recent);
        _sidebarLabels.Add(recentContainer);
        topStack.Children.Add(recentContainer);

        var topScroll = new ScrollViewer
        {
            Content = topStack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        sidebarGrid.Children.Add(topScroll);

        // Bottom Audio & Privacy Footer
        var footerBorder = new Border
        {
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(10, 10, 10, 12)
        };
        var footerStack = new StackPanel();

        // Guitar & Audio footer button
        var audioCardContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var audioIconBadge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(6),
            Background = StudioTheme.EmeraldBg,
            BorderBrush = StudioTheme.EmeraldBorder,
            BorderThickness = new Thickness(1),
            Child = StudioTheme.Icon(StudioTheme.Icons.Sliders, 14, StudioTheme.Emerald, 1.9)
        };
        audioCardContent.Children.Add(audioIconBadge);

        var audioLabels = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        audioLabels.Children.Add(new TextBlock
        {
            Text = "Guitar & Audio",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = StudioTheme.TextPrimary
        });
        var audioSub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 0) };
        _sidebarAudioDot = new Ellipse { Width = 6, Height = 6, Fill = StudioTheme.Emerald, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
        _sidebarAudioLabel = new TextBlock { Text = "WASAPI · 48 kHz", FontSize = 10, Foreground = StudioTheme.TextMuted };
        audioSub.Children.Add(_sidebarAudioDot);
        audioSub.Children.Add(_sidebarAudioLabel);
        audioLabels.Children.Add(audioSub);
        _sidebarLabels.Add(audioLabels);
        audioCardContent.Children.Add(audioLabels);

        _navSettings = new Button
        {
            Style = (Style)Resources["PanelButton"],
            Padding = new Thickness(9, 8, 9, 8),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            ToolTip = "Configure Guitar & Audio Settings",
            Content = audioCardContent
        };
        _navSettings.Click += (_, _) => ShowSettings(true);
        footerStack.Children.Add(_navSettings);

        // Local-only privacy line
        var privacyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 9, 4, 0) };
        privacyRow.Children.Add(StudioTheme.Icon(StudioTheme.Icons.ShieldCheck, 13, StudioTheme.TextDim, 1.8));
        privacyRow.Children.Add(new TextBlock
        {
            Text = "Local only · No uploads · Native audio",
            FontSize = 10,
            Foreground = StudioTheme.TextDim,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        _sidebarLabels.Add(privacyRow);
        footerStack.Children.Add(privacyRow);

        footerBorder.Child = footerStack;
        Grid.SetRow(footerBorder, 1);
        sidebarGrid.Children.Add(footerBorder);

        return new Border
        {
            Background = StudioTheme.BgSidebar,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = sidebarGrid
        };
    }

    private Border BuildTopHeader()
    {
        var bar = new DockPanel { Margin = new Thickness(24, 11, 24, 11) };

        // Right utility buttons
        var rightActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var shortcutsBtn = new Button
        {
            Style = (Style)Resources["PanelButton"],
            Padding = new Thickness(11, 6, 11, 6),
            Margin = new Thickness(0, 0, 8, 0),
            Content = IconLabel(StudioTheme.Icons.Keyboard, "Shortcuts", 13)
        };
        shortcutsBtn.Click += (_, _) => ToggleShortcutsModal(true);
        rightActions.Children.Add(shortcutsBtn);

        var openBtn = new Button
        {
            Style = (Style)Resources["AccentButton"],
            Padding = new Thickness(13, 6, 13, 6),
            Content = IconLabel(StudioTheme.Icons.FolderOpen, "Open Score", 13, StudioTheme.BgBase)
        };
        openBtn.Click += (_, _) => OpenScore();
        rightActions.Children.Add(openBtn);
        DockPanel.SetDock(rightActions, Dock.Right);
        bar.Children.Add(rightActions);

        // Left eyebrow + status + title
        var leftStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _headerEyebrow = new TextBlock
        {
            Text = "NOW PRACTICING",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.Accent,
            VerticalAlignment = VerticalAlignment.Center
        };
        metaRow.Children.Add(_headerEyebrow);
        metaRow.Children.Add(new TextBlock
        {
            Text = "•",
            FontSize = 11,
            Foreground = StudioTheme.TextDim,
            Margin = new Thickness(7, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        _statusDot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = StudioTheme.Amber,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        metaRow.Children.Add(_statusDot);
        metaRow.Children.Add(_status);
        leftStack.Children.Add(metaRow);

        _headerTitle = new TextBlock
        {
            Text = _currentSongTitle,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0)
        };
        leftStack.Children.Add(_headerTitle);
        bar.Children.Add(leftStack);

        return new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = bar
        };
    }

    private void BuildPractice()
    {
        _practice.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Metadata strip
        _practice.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Score card
        _practice.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Transport dock
        _practice.RowDefinitions.Add(new RowDefinition { Height = new GridLength(224) }); // Mixer + Regions

        // --- Row 0: Score Metadata Strip ---
        var metaStrip = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var metaRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        metaRight.Children.Add(new TextBlock
        {
            Text = "Click or drag across bars to select a loop",
            FontSize = 11,
            Foreground = StudioTheme.TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        });
        metaRight.Children.Add(new TextBlock
        {
            Text = "|",
            FontSize = 11,
            Foreground = StudioTheme.TextDim,
            Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        metaRight.Children.Add(new TextBlock
        {
            Text = "alphaTab Renderer",
            FontSize = 10,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        });
        DockPanel.SetDock(metaRight, Dock.Right);
        metaStrip.Children.Add(metaRight);

        var metaBadges = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        _metaTuning = new TextBlock { Text = "Standard E", FontSize = 11, FontWeight = FontWeights.Medium, Foreground = StudioTheme.TextSecondary };
        _metaBpm = new TextBlock { Text = "100 BPM", FontSize = 11, FontWeight = FontWeights.Medium, Foreground = StudioTheme.TextSecondary, FontFamily = StudioTheme.MonoFont };
        _metaTimeSig = new TextBlock { Text = "4/4", FontSize = 11, FontWeight = FontWeights.Medium, Foreground = StudioTheme.TextSecondary, FontFamily = StudioTheme.MonoFont };
        _metaBars = new TextBlock { Text = "4 bars", FontSize = 11, FontWeight = FontWeights.Medium, Foreground = StudioTheme.TextSecondary, FontFamily = StudioTheme.MonoFont };
        metaBadges.Children.Add(MetaBadge(StudioTheme.Icons.Music, _metaTuning, StudioTheme.Accent));
        metaBadges.Children.Add(MetaBadge(StudioTheme.Icons.Gauge, _metaBpm, StudioTheme.TextMuted));
        metaBadges.Children.Add(MetaBadge(null, _metaTimeSig, null));
        metaBadges.Children.Add(MetaBadge(null, _metaBars, null));
        metaStrip.Children.Add(metaBadges);
        _practice.Children.Add(metaStrip);

        // --- Row 1: Score Surface Card ---
        var scoreContainer = new DockPanel();

        // Score toolbar
        var toolbarInner = new DockPanel { Margin = new Thickness(14, 9, 14, 9) };

        // Right toolbar controls: Dark/Paper toggle + Zoom
        var rightToolbar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // Dark / Paper segmented switch
        var themeSwitchPanel = new StackPanel { Orientation = Orientation.Horizontal };
        _themeDarkBtn = new Button
        {
            Style = (Style)Resources["SegmentButtonActive"],
            Content = IconLabel(StudioTheme.Icons.Moon, "Dark", 12)
        };
        _themeDarkBtn.Click += (_, _) => SetScoreTheme(dark: true);
        _themePaperBtn = new Button
        {
            Style = (Style)Resources["SegmentButton"],
            Content = IconLabel(StudioTheme.Icons.Sun, "Paper", 12)
        };
        _themePaperBtn.Click += (_, _) => SetScoreTheme(dark: false);
        themeSwitchPanel.Children.Add(_themeDarkBtn);
        themeSwitchPanel.Children.Add(_themePaperBtn);
        rightToolbar.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(2),
            Margin = new Thickness(0, 0, 8, 0),
            Child = themeSwitchPanel
        });

        // Zoom control
        var zoomPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var zoomOutBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            ToolTip = "Zoom out",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Minus, 11)
        };
        zoomOutBtn.Click += (_, _) => SetScoreZoom(_scoreZoomPercent - 10);
        _zoomReadout = new TextBlock
        {
            Text = "100%",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextSecondary,
            Width = 38,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var zoomInBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            ToolTip = "Zoom in",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Plus, 11)
        };
        zoomInBtn.Click += (_, _) => SetScoreZoom(_scoreZoomPercent + 10);
        zoomPanel.Children.Add(zoomOutBtn);
        zoomPanel.Children.Add(_zoomReadout);
        zoomPanel.Children.Add(zoomInBtn);
        rightToolbar.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(3, 2, 3, 2),
            Child = zoomPanel
        });

        DockPanel.SetDock(rightToolbar, Dock.Right);
        toolbarInner.Children.Add(rightToolbar);

        // Left toolbar controls: Interactive Score + Range Pill + Save/Clear
        var leftToolbar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftToolbar.Children.Add(StudioTheme.Icon(StudioTheme.Icons.FileMusic, 14, StudioTheme.Accent, 1.9));
        leftToolbar.Children.Add(new TextBlock
        {
            Text = "Interactive Score",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = StudioTheme.TextPrimary,
            Margin = new Thickness(7, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });

        _rangePillText = new TextBlock
        {
            Text = "Bar 1",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.Accent
        };
        _rangePill = new Border
        {
            Background = StudioTheme.AccentMuted,
            BorderBrush = StudioTheme.AccentBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(0, 0, 8, 0),
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _rangePillText
        };
        leftToolbar.Children.Add(_rangePill);

        leftToolbar.Children.Add(new Border
        {
            Width = 1,
            Height = 16,
            Background = StudioTheme.BorderSubtle,
            Margin = new Thickness(2, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });

        _saveRegionBtn = new Button
        {
            Style = (Style)Resources["ElevatedButton"],
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0),
            IsEnabled = false,
            Content = IconLabel(StudioTheme.Icons.BookmarkPlus, "Save region", 13, StudioTheme.Accent)
        };
        _saveRegionBtn.Click += (_, _) => SaveRegion();
        leftToolbar.Children.Add(_saveRegionBtn);

        _clearRangeBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Padding = new Thickness(9, 5, 9, 5),
            IsEnabled = false,
            Content = "Clear range"
        };
        _clearRangeBtn.Click += (_, _) => ClearRange();
        leftToolbar.Children.Add(_clearRangeBtn);

        toolbarInner.Children.Add(leftToolbar);

        var toolbarBorder = new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(14, 14, 0, 0),
            Child = toolbarInner
        };
        DockPanel.SetDock(toolbarBorder, Dock.Top);
        scoreContainer.Children.Add(toolbarBorder);

        // Configure AlphaTab score control
        var settings = new Settings();
        settings.Core.Engine = "skia";
        settings.Core.UseWorkers = false;
        // The WPF facade attaches its canvas asynchronously. Enable cursors after that attachment.
        settings.Player.PlayerMode = PlayerMode.Disabled;
        settings.Player.EnableUserInteraction = false;
        settings.Player.EnableCursor = false;
        settings.Display.Scale = 1.0;
        settings.Display.JustifyLastSystem = true;
#pragma warning disable CS0618 // Compatibility setting matches the existing alphaTab 1.8 tablature view.
        settings.Display.StaveProfile = StaveProfile.Tab;
#pragma warning restore CS0618
        ApplyAlphaTabPalette(settings, _scoreDarkTheme);
        _score.Settings = settings;
        ApplyScoreControlSurface(_scoreDarkTheme);
        _score.Loaded += (_, _) => Dispatcher.BeginInvoke(InitializeScore, DispatcherPriority.ContextIdle);

        var scoreSurface = new Border
        {
            CornerRadius = new CornerRadius(0, 0, 14, 14),
            ClipToBounds = true,
            Child = _score
        };
        scoreContainer.Children.Add(scoreSurface);

        var scoreCard = new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = scoreContainer
        };
        Grid.SetRow(scoreCard, 1);
        _practice.Children.Add(scoreCard);

        // --- Row 2: Studio Transport Dock ---
        var transportGrid = new Grid();
        transportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        transportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        transportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Left: Transport buttons + Timecode
        var transportLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var restartBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            ToolTip = "Restart (Home)",
            Margin = new Thickness(0, 0, 6, 0),
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.SkipBack, 15)
        };
        restartBtn.Click += (_, _) => RestartPlayback();
        transportLeft.Children.Add(restartBtn);

        var stopBtn = new Button
        {
            Style = (Style)Resources["ElevatedButton"],
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            ToolTip = "Stop",
            Margin = new Thickness(0, 0, 6, 0),
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Square, 12, filled: true)
        };
        stopBtn.Click += (_, _) => _score.Api?.Stop();
        transportLeft.Children.Add(stopBtn);

        _play.Style = (Style)Resources["AccentButton"];
        _play.Height = 36;
        _play.Padding = new Thickness(16, 0, 16, 0);
        _play.ToolTip = "Play / Pause (Space)";
        _play.IsEnabled = false;
        _play.Content = IconLabel(StudioTheme.Icons.Play, "Play", 13, StudioTheme.BgBase, filled: true);
        _play.Click += (_, _) => _score.Api?.PlayPause();
        transportLeft.Children.Add(_play);

        transportLeft.Children.Add(new Border
        {
            Width = 1,
            Height = 28,
            Background = StudioTheme.BorderSubtle,
            Margin = new Thickness(14, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        });

        var timeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var timeTop = new StackPanel { Orientation = Orientation.Horizontal };
        timeTop.Children.Add(_timeCurrent);
        timeTop.Children.Add(_timeTotal);
        timeStack.Children.Add(timeTop);
        _barBeat.Margin = new Thickness(0, 2, 0, 0);
        timeStack.Children.Add(_barBeat);
        transportLeft.Children.Add(timeStack);

        transportGrid.Children.Add(transportLeft);

        // Middle: Speed Control
        var speedContainer = new Grid
        {
            MaxWidth = 420,
            Margin = new Thickness(24, 0, 24, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        speedContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        speedContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        speedContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        speedContainer.Children.Add(new TextBlock
        {
            Text = "SPEED",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        });

        var speedStepPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var speedDownBtn = new Button
        {
            Style = (Style)Resources["ElevatedButton"],
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            ToolTip = "Decrease speed ([)",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Minus, 13)
        };
        speedDownBtn.Click += (_, _) => SetSpeed(_speed.Value - 5);
        var speedUpBtn = new Button
        {
            Style = (Style)Resources["ElevatedButton"],
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            ToolTip = "Increase speed (])",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Plus, 13)
        };
        speedUpBtn.Click += (_, _) => SetSpeed(_speed.Value + 5);
        speedStepPanel.Children.Add(speedDownBtn);
        speedStepPanel.Children.Add(_speedText);
        speedStepPanel.Children.Add(speedUpBtn);
        Grid.SetColumn(speedStepPanel, 1);
        speedContainer.Children.Add(speedStepPanel);

        var speedSliderStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _speed.Style = (Style)Resources["StudioSlider"];
        _speed.ValueChanged += (_, _) => OnSpeedChanged();
        speedSliderStack.Children.Add(_speed);

        var speedSubRow = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        var presetPanel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int preset in new[] { 50, 75, 100 })
        {
            var btn = new Button
            {
                Style = (Style)Resources["LinkButton"],
                Content = $"{preset}%",
                FontSize = 10,
                FontFamily = StudioTheme.MonoFont,
                Margin = new Thickness(6, 0, 0, 0)
            };
            int captured = preset;
            btn.Click += (_, _) => SetSpeed(captured);
            _speedPresets[preset] = btn;
            presetPanel.Children.Add(btn);
        }
        DockPanel.SetDock(presetPanel, Dock.Right);
        speedSubRow.Children.Add(presetPanel);
        speedSubRow.Children.Add(_effectiveBpm);
        speedSliderStack.Children.Add(speedSubRow);

        Grid.SetColumn(speedSliderStack, 2);
        speedContainer.Children.Add(speedSliderStack);
        Grid.SetColumn(speedContainer, 1);
        transportGrid.Children.Add(speedContainer);

        // Right: Mode Toggle Chips
        var modePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _loopToggle = CreateModeChip(StudioTheme.Icons.Repeat, "Loop", false, value =>
        {
            if (_score.Api != null) _score.Api.IsLooping = value;
        });
        _metronomeToggle = CreateModeChip(StudioTheme.Icons.Timer, "Metronome", true, value =>
        {
            if (_score.Api != null) _score.Api.MetronomeVolume = value ? 0.8 : 0;
        });
        _countInToggle = CreateModeChip(StudioTheme.Icons.Hash, "Count-in", true, value =>
        {
            _countInEnabled = value;
            if (_score.Api != null) _score.Api.CountInVolume = value ? 0.8 : 0;
        });
        _loopToggle.Margin = new Thickness(0, 0, 6, 0);
        _metronomeToggle.Margin = new Thickness(0, 0, 6, 0);
        modePanel.Children.Add(_loopToggle);
        modePanel.Children.Add(_metronomeToggle);
        modePanel.Children.Add(_countInToggle);
        Grid.SetColumn(modePanel, 2);
        transportGrid.Children.Add(modePanel);

        var transportDock = new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 11, 16, 11),
            Margin = new Thickness(0, 14, 0, 0),
            Child = transportGrid
        };
        Grid.SetRow(transportDock, 2);
        _practice.Children.Add(transportDock);

        // --- Row 3: Two-Column Bottom Studio Grid (Mixer 7* + Focus Regions 5*) ---
        var lower = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });

        // Mixer card
        _trackCountLabel = new TextBlock
        {
            Text = "0 active tracks",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        };
        var mixerCard = BuildStudioCard("MIXER", "Tracks", _trackCountLabel,
            new ScrollViewer { Content = _tracks, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        lower.Children.Add(mixerCard);

        // Focus / Practice regions card
        _quickSaveRegionBtn = new Button
        {
            Style = (Style)Resources["LinkButton"],
            Foreground = StudioTheme.Accent,
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            IsEnabled = false,
            Content = IconLabel(StudioTheme.Icons.Plus, "Save selection", 12, StudioTheme.Accent)
        };
        _quickSaveRegionBtn.Click += (_, _) => SaveRegion();
        var regionsCard = BuildStudioCard("FOCUS", "Practice regions", _quickSaveRegionBtn,
            new ScrollViewer { Content = _regions, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(regionsCard, 2);
        lower.Children.Add(regionsCard);

        Grid.SetRow(lower, 3);
        _practice.Children.Add(lower);

        UpdateSpeedVisuals();
    }

    private void InitializeScore()
    {
        if (_initialized || _score.Api == null) return;
        _initialized = true;
        var api = _score.Api;

        api.ScoreLoaded.On(score => Ui(() =>
        {
            foreach (var track in score.Tracks)
                foreach (var staff in track.Staves)
                {
                    staff.ShowStandardNotation = false;
                    staff.ShowTablature = true;
                }

            _currentSongTitle = string.IsNullOrWhiteSpace(score.Title) ? "Untitled score" : score.Title;
            if (_practice.Visibility == Visibility.Visible)
                _headerTitle.Text = _currentSongTitle;

            UpdateScoreMetadata(score);
            BuildTracks(score);
            RefreshRegions();
            UpdateSelectionUI(null);
        }));

        api.PlayerReady.On(() => Ui(async () =>
        {
            _play.IsEnabled = true;
            SetStatus("Ready", StudioTheme.Emerald);
            _timeTotal.Text = $" / {Time(api.EndTime)}";
            if (!_outputRestored && !string.IsNullOrEmpty(_store.OutputDevice))
            {
                _outputRestored = true;
                try { await SetPlaybackOutput(_store.OutputDevice); }
                catch { SetStatus("Saved output unavailable", StudioTheme.Amber); }
            }
        }));

        api.PlayerStateChanged.On(args => Ui(() =>
        {
            _isPlaying = args.State == PlayerState.Playing;
            _play.Content = _isPlaying
                ? IconLabel(StudioTheme.Icons.Pause, "Pause", 13, StudioTheme.BgBase, filled: true)
                : IconLabel(StudioTheme.Icons.Play, "Play", 13, StudioTheme.BgBase, filled: true);
            SetStatus(_isPlaying ? "Playing" : "Ready", _isPlaying ? StudioTheme.Accent : StudioTheme.Emerald);
            _editor.SetPlaying(_isPlaying);
        }));

        api.PlayerPositionChanged.On(args => Ui(() =>
        {
            _timeCurrent.Text = Time(args.CurrentTime);
            _timeTotal.Text = $" / {Time(args.EndTime)}";
            UpdateBarBeat(args.CurrentTick);
            if (_editor.Visibility == Visibility.Visible)
                _editor.UpdatePlaybackPosition(args.CurrentTick, args.CurrentTime, args.EndTime);
        }));

        api.Error.On(error => Ui(() => SetStatus($"Score error: {error.Message}", StudioTheme.Rose)));

        api.PlaybackRangeChanged.On(args => Ui(() =>
        {
            UpdateSelectionUI(args.PlaybackRange);
            if (args.PlaybackRange == null)
                SetStatus(_isPlaying ? "Playing" : "Ready", _isPlaying ? StudioTheme.Accent : StudioTheme.Emerald);
            else
                SetStatus("Range selected", StudioTheme.Accent);
        }));

        api.Settings.Player.PlayerMode = PlayerMode.EnabledSynthesizer;
        api.Settings.Player.EnableUserInteraction = true;
        api.Settings.Player.EnableCursor = true;
        api.UpdateSettings();
        api.PlaybackSpeed = 0.75;
        api.MetronomeVolume = 0.8;
        api.CountInVolume = 0.8;
        api.LoadSoundFont(File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "sonivox.sf2")), false);
        api.Tex(SampleScore, null!);
    }

    private void UpdateScoreMetadata(Score score)
    {
        _baseTempo = score.Tempo > 0 ? (int)Math.Round(score.Tempo) : 100;
        _metaBpm.Text = $"{_baseTempo} BPM";

        int bars = score.MasterBars.Count;
        _metaBars.Text = bars == 1 ? "1 bar" : $"{bars} bars";

        if (bars > 0)
        {
            var first = score.MasterBars[0];
            _metaTimeSig.Text = $"{first.TimeSignatureNumerator}/{first.TimeSignatureDenominator}";
        }
        else
        {
            _metaTimeSig.Text = "4/4";
        }

        _metaTuning.Text = DescribeTuning(score);
        UpdateSpeedVisuals();
    }

    private static string DescribeTuning(Score score)
    {
        var staff = score.Tracks.FirstOrDefault()?.Staves.FirstOrDefault();
        if (staff == null) return "Standard E";
        if (staff.Tuning is { Count: 6 })
        {
            var t = staff.Tuning.Select(n => (int)Math.Round(n)).ToArray();
            if (t.SequenceEqual([64, 59, 55, 50, 45, 40])) return "Standard E";
            if (t.SequenceEqual([64, 59, 55, 50, 45, 38])) return "Drop D";
            if (t.SequenceEqual([63, 58, 54, 49, 44, 39])) return "E♭ Standard";
            if (t.SequenceEqual([62, 57, 53, 48, 43, 38])) return "D Standard";
            if (t.SequenceEqual([62, 57, 53, 48, 43, 36])) return "Drop C";
        }
        if (!string.IsNullOrWhiteSpace(staff.TuningName))
            return staff.TuningName.Equals("Guitar Standard Tuning", StringComparison.OrdinalIgnoreCase) ? "Standard E" : staff.TuningName;
        return "Standard E";
    }

    private void UpdateBarBeat(double currentTick)
    {
        var score = _score.Api?.Score;
        if (score == null || score.MasterBars.Count == 0)
        {
            _barBeat.Text = "Bar 1 · Beat 1";
            return;
        }

        int barIdx = 0;
        for (int i = 0; i < score.MasterBars.Count; i++)
        {
            if (score.MasterBars[i].Start <= currentTick) barIdx = i;
            else break;
        }
        var bar = score.MasterBars[barIdx];
        double ticksPerBeat = bar.TimeSignatureDenominator > 0 ? 960.0 * (4.0 / bar.TimeSignatureDenominator) : 960.0;
        int beat = Math.Clamp((int)Math.Floor(Math.Max(0, currentTick - bar.Start) / Math.Max(1, ticksPerBeat)) + 1, 1, Math.Max(1, (int)bar.TimeSignatureNumerator));
        _barBeat.Text = $"Bar {barIdx + 1} · Beat {beat}";
    }

    private string FormatTickRangeLabel(double startTick, double endTick)
    {
        var score = _score.Api?.Score;
        if (score == null || score.MasterBars.Count == 0) return "Selection";
        int startBar = 0, endBar = 0;
        for (int i = 0; i < score.MasterBars.Count; i++)
        {
            if (score.MasterBars[i].Start <= startTick) startBar = i;
            if (score.MasterBars[i].Start < endTick) endBar = i;
        }
        return startBar == endBar ? $"Bar {startBar + 1}" : $"Bars {startBar + 1}–{endBar + 1}";
    }

    private void UpdateSelectionUI(PlaybackRange? range)
    {
        bool hasRange = range != null && range.EndTick > range.StartTick;
        _saveRegionBtn.IsEnabled = hasRange;
        _clearRangeBtn.IsEnabled = hasRange;
        _quickSaveRegionBtn.IsEnabled = hasRange;
        if (hasRange)
        {
            _rangePillText.Text = FormatTickRangeLabel(range!.StartTick, range.EndTick);
            _rangePill.Visibility = Visibility.Visible;
        }
        else
        {
            _rangePill.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearRange()
    {
        if (_score.Api == null) return;
        _score.Api.PlaybackRange = null!;
        _score.Api.ClearPlaybackRangeHighlight();
        UpdateSelectionUI(null);
    }

    private void RestartPlayback()
    {
        if (_score.Api == null) return;
        double start = _score.Api.PlaybackRange?.StartTick ?? 0;
        _score.Api.TickPosition = start;
        UpdateBarBeat(start);
    }

    private void SetSpeed(double value)
    {
        _speed.Value = Math.Clamp(Math.Round(value / 5.0) * 5.0, 25, 150);
    }

    private void OnSpeedChanged()
    {
        if (_score.Api != null) _score.Api.PlaybackSpeed = _speed.Value / 100.0;
        UpdateSpeedVisuals();
    }

    private void UpdateSpeedVisuals()
    {
        int pct = (int)Math.Round(_speed.Value);
        _speedText.Text = $"{pct}%";
        int eff = Math.Max(1, (int)Math.Round(_baseTempo * pct / 100.0));
        _effectiveBpm.Text = $"{eff} BPM eff.";
        foreach (var (preset, btn) in _speedPresets)
        {
            bool active = preset == pct;
            btn.Foreground = active ? StudioTheme.Accent : StudioTheme.TextDim;
            btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void SetScoreTheme(bool dark)
    {
        _scoreDarkTheme = dark;
        _themeDarkBtn.Style = (Style)Resources[dark ? "SegmentButtonActive" : "SegmentButton"];
        _themePaperBtn.Style = (Style)Resources[dark ? "SegmentButton" : "SegmentButtonActive"];
        ApplyScoreControlSurface(dark);
        if (_score.Api != null)
        {
            ApplyAlphaTabPalette(_score.Api.Settings, dark);
            _score.Api.UpdateSettings();
            _score.Api.Render(null!);
        }
    }

    private void ApplyScoreControlSurface(bool dark)
    {
        _score.Background = dark ? StudioTheme.ScoreDarkBg : StudioTheme.ScorePaperBg;
        _score.Foreground = dark ? StudioTheme.TextPrimary : Brushes.Black;
        _score.SelectionFill = dark ? StudioTheme.Hex("#28C8E84E") : StudioTheme.Hex("#42EAB308");
        _score.BarCursorFill = dark ? StudioTheme.Hex("#18C8E84E") : StudioTheme.Hex("#26EAB308");
        _score.BeatCursorFill = dark ? StudioTheme.Accent : StudioTheme.Hex("#15803D");
    }

    private static void ApplyAlphaTabPalette(Settings settings, bool dark)
    {
        var r = settings.Display.Resources;
        if (dark)
        {
            r.StaffLineColor = new AlphaTab.Model.Color(255, 255, 255, 58);
            r.BarSeparatorColor = new AlphaTab.Model.Color(255, 255, 255, 105);
            r.BarNumberColor = new AlphaTab.Model.Color(200, 232, 78, 255);
            r.MainGlyphColor = new AlphaTab.Model.Color(241, 245, 249, 255);
            r.SecondaryGlyphColor = new AlphaTab.Model.Color(148, 163, 184, 255);
            r.ScoreInfoColor = new AlphaTab.Model.Color(241, 245, 249, 255);
        }
        else
        {
            r.StaffLineColor = new AlphaTab.Model.Color(30, 35, 42, 95);
            r.BarSeparatorColor = new AlphaTab.Model.Color(20, 24, 30, 185);
            r.BarNumberColor = new AlphaTab.Model.Color(185, 28, 28, 255);
            r.MainGlyphColor = new AlphaTab.Model.Color(26, 29, 33, 255);
            r.SecondaryGlyphColor = new AlphaTab.Model.Color(91, 100, 112, 255);
            r.ScoreInfoColor = new AlphaTab.Model.Color(26, 29, 33, 255);
        }
    }

    private void SetScoreZoom(int percent)
    {
        _scoreZoomPercent = Math.Clamp(percent, 70, 140);
        _zoomReadout.Text = $"{_scoreZoomPercent}%";
        if (_score.Api != null)
        {
            _score.Api.Settings.Display.Scale = _scoreZoomPercent / 100.0;
            _score.Api.UpdateSettings();
            _score.Api.Render(null!);
        }
    }

    private void ToggleSidebarCollapse() => SetSidebarCollapsed(!_sidebarCollapsed);

    private void SetSidebarCollapsed(bool collapsed)
    {
        if (_sidebarCollapsed == collapsed) return;
        _sidebarCollapsed = collapsed;
        _sidebarColumn.Width = new GridLength(_sidebarCollapsed ? 68 : 256);
        foreach (var el in _sidebarLabels)
            el.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
        if (_sidebarCollapsed) _libraryMenu.IsExpanded = false;
        _collapseBtn.Content = StudioTheme.InheritIcon(_sidebarCollapsed ? StudioTheme.Icons.PanelOpen : StudioTheme.Icons.PanelClose, 15);
    }

    private void SetActiveNav(string navId)
    {
        _navPractice.Style = (Style)Resources[navId == "practice" ? "NavButtonActive" : "NavButton"];
        _navLibraryHeader.Style = (Style)Resources[navId == "library" ? "NavButtonActive" : "NavButton"];
        _navLearn.Style = (Style)Resources[navId == "learn" ? "NavButtonActive" : "NavButton"];
        _navProfile.Style = (Style)Resources[navId == "profile" ? "NavButtonActive" : "NavButton"];
        _navSettings.BorderBrush = navId == "settings" ? StudioTheme.AccentBorder : StudioTheme.BorderSubtle;
        _navSettings.Background = navId == "settings" ? StudioTheme.BgElevated : StudioTheme.BgPanel;

        switch (navId)
        {
            case "practice":
                _headerEyebrow.Text = "NOW PRACTICING";
                _headerTitle.Text = _currentSongTitle;
                break;
            case "library":
                _headerEyebrow.Text = "LOCAL STORAGE";
                _headerTitle.Text = "Score Library";
                break;
            case "learn":
                _headerEyebrow.Text = "GUIDED DRILLS";
                _headerTitle.Text = "Learn & Build Speed";
                break;
            case "profile":
                _headerEyebrow.Text = "OFFLINE ACCOUNT";
                _headerTitle.Text = "Practice Profile";
                break;
            case "settings":
                _headerEyebrow.Text = "SYSTEM ROUTING";
                _headerTitle.Text = "Guitar & Audio Settings";
                break;
            case "editor":
                _headerEyebrow.Text = "SCORE WORKSPACE";
                _headerTitle.Text = "Score Editor";
                break;
            case "new-score":
                _headerEyebrow.Text = "SCORE WORKSPACE";
                _headerTitle.Text = "New Score";
                break;
        }
    }

    private void SetStatus(string text, Brush dotBrush)
    {
        _status.Text = text;
        _statusDot.Fill = dotBrush;
    }

    private void ShowToast(string message)
    {
        _toastText.Text = message;
        _toastBorder.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OpenScore()
    {
        var picker = new OpenFileDialog { Filter = "Scores|*.gp;*.gpx;*.gp3;*.gp4;*.gp5;*.xml;*.musicxml;*.capx;*.tex|All files|*.*" };
        if (picker.ShowDialog(this) == true) LoadScore(picker.FileName);
    }

    public void LoadScore(string path)
    {
        if (!CanLeaveEditor()) return;
        LeaveLearn();
        try
        {
            if (_score.Api == null) throw new InvalidOperationException("Score engine is starting. Try again shortly.");
            _score.Api.Stop();
            var bytes = File.ReadAllBytes(path);
            // Parse before replacing the current practice session, so failed imports leave it intact.
            if (System.IO.Path.GetExtension(path).Equals(".tex", StringComparison.OrdinalIgnoreCase))
            {
                _currentPath = System.IO.Path.GetFullPath(path);
                _score.Api.Tex(System.Text.Encoding.UTF8.GetString(bytes), null!);
            }
            else
            {
                var score = AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(bytes, _score.Settings);
                _currentPath = System.IO.Path.GetFullPath(path);
                _score.Api.RenderScore(score, null!, null!);
            }
            _store.Recent.RemoveAll(item => item.Path.Equals(_currentPath, StringComparison.OrdinalIgnoreCase));
            _store.Recent.Insert(0, new RecentScore(_currentPath, DateTime.Now));
            _store.Recent = _store.Recent.Take(8).ToList();
            Save();
            RefreshRecent();
            ShowSettings(false);
        }
        catch (Exception error) { SetStatus($"Could not open score: {error.Message}", StudioTheme.Rose); }
    }

    private void BuildTracks(Score score)
    {
        _tracks.Children.Clear();
        int count = score.Tracks.Count;
        _trackCountLabel.Text = count == 1 ? "1 active track" : $"{count} active tracks";

        foreach (var track in score.Tracks)
        {
            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });

            // Left: Waveform icon + Track name/subtitle
            var nameContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameContent.Children.Add(new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(7),
                Background = StudioTheme.AccentMuted,
                BorderBrush = StudioTheme.AccentBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                Child = StudioTheme.Icon(StudioTheme.Icons.Waveform, 15, StudioTheme.Accent, 1.9)
            });

            var trackTitle = string.IsNullOrWhiteSpace(track.Name) ? $"Track {track.Index + 1}" : track.Name;
            var trackSub = string.IsNullOrWhiteSpace(track.ShortName) ? "Center · Click to focus" : $"{track.ShortName} · Click to focus";
            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = trackTitle,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = trackSub,
                FontSize = 10,
                Foreground = StudioTheme.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            nameContent.Children.Add(titleStack);

            var trackBtn = new Button
            {
                Style = (Style)Resources["GhostButton"],
                Padding = new Thickness(4, 2, 8, 2),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                ToolTip = "Show only this track",
                Content = nameContent
            };
            var capturedTrack = track;
            trackBtn.Click += (_, _) =>
            {
                _score.Api?.RenderTracks([capturedTrack], null!);
                ShowToast($"Focused {trackTitle}");
            };
            rowGrid.Children.Add(trackBtn);

            // Middle: M / S toggle chips
            var msPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
            var volLabel = new TextBlock
            {
                Text = "100%",
                FontSize = 11,
                FontFamily = StudioTheme.MonoFont,
                Foreground = StudioTheme.TextSecondary,
                Width = 38,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            var volIconHost = new ContentControl
            {
                Content = StudioTheme.Icon(StudioTheme.Icons.Volume2, 14, StudioTheme.TextMuted, 1.8),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var volume = new Slider
            {
                Style = (Style)Resources["StudioSlider"],
                Minimum = 0,
                Maximum = 150,
                Value = 100,
                MinWidth = 90,
                ToolTip = $"{trackTitle} volume"
            };

            var muteBtn = new ToggleButton
            {
                Style = (Style)Resources["MuteChip"],
                Content = "M",
                ToolTip = "Mute track",
                Margin = new Thickness(0, 0, 5, 0)
            };
            muteBtn.Click += (_, _) =>
            {
                bool muted = muteBtn.IsChecked == true;
                _score.Api?.ChangeTrackMute([capturedTrack], muted);
                volIconHost.Content = StudioTheme.Icon(muted ? StudioTheme.Icons.VolumeX : StudioTheme.Icons.Volume2, 14, StudioTheme.TextMuted, 1.8);
                volLabel.Text = muted ? "0%" : $"{volume.Value:0}%";
            };
            var soloBtn = new ToggleButton
            {
                Style = (Style)Resources["SoloChip"],
                Content = "S",
                ToolTip = "Solo track"
            };
            soloBtn.Click += (_, _) => _score.Api?.ChangeTrackSolo([capturedTrack], soloBtn.IsChecked == true);
            msPanel.Children.Add(muteBtn);
            msPanel.Children.Add(soloBtn);
            Grid.SetColumn(msPanel, 1);
            rowGrid.Children.Add(msPanel);

            // Right: Volume icon + Slider + Percent
            var volGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            volGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            volGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            volume.ValueChanged += (_, _) =>
            {
                _score.Api?.ChangeTrackVolume([capturedTrack], volume.Value / 100.0);
                if (muteBtn.IsChecked == true && volume.Value > 0)
                {
                    muteBtn.IsChecked = false;
                    _score.Api?.ChangeTrackMute([capturedTrack], false);
                    volIconHost.Content = StudioTheme.Icon(StudioTheme.Icons.Volume2, 14, StudioTheme.TextMuted, 1.8);
                }
                volLabel.Text = $"{volume.Value:0}%";
            };
            volGrid.Children.Add(volIconHost);
            Grid.SetColumn(volume, 1);
            volGrid.Children.Add(volume);
            Grid.SetColumn(volLabel, 2);
            volGrid.Children.Add(volLabel);
            Grid.SetColumn(volGrid, 2);
            rowGrid.Children.Add(volGrid);

            _tracks.Children.Add(new Border
            {
                Background = StudioTheme.BgElevated,
                BorderBrush = StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Child = rowGrid
            });
        }
    }

    private void SaveRegion()
    {
        var range = _score.Api?.PlaybackRange;
        if (range == null)
        {
            ShowToast("Drag across the score to select a range first.");
            return;
        }
        var dialog = new Window
        {
            Title = "Name practice region",
            Owner = this,
            Width = 380,
            Height = 175,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = PanelBrush,
            Foreground = StudioTheme.TextPrimary,
            FontFamily = StudioTheme.SansFont
        };
        dialog.Resources.MergedDictionaries.Add(StudioTheme.CreateResources());
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Region name", FontSize = 12, Foreground = StudioTheme.TextMuted, Margin = new Thickness(0, 0, 0, 6) });
        var name = new TextBox
        {
            Text = $"Focus Loop #{_store.Regions.Count(item => item.Path == _currentPath) + 1}",
            Background = StudioTheme.BgBase,
            Foreground = Brushes.White,
            BorderBrush = StudioTheme.BorderStrong,
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 14)
        };
        panel.Children.Add(name);
        var save = new Button
        {
            Style = (Style)dialog.Resources["AccentButton"],
            Content = "Save region",
            Padding = new Thickness(14, 8, 14, 8),
            IsDefault = true
        };
        save.Click += (_, _) => dialog.DialogResult = true;
        panel.Children.Add(save);
        dialog.Content = panel;

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(name.Text))
        {
            _store.Regions.Insert(0, new PracticeRegion(Guid.NewGuid().ToString(), _currentPath, name.Text.Trim(), range.StartTick, range.EndTick, _speed.Value));
            Save();
            RefreshRegions();
            ShowToast($"Saved \"{name.Text.Trim()}\" to Practice regions");
        }
    }

    private void RefreshRecent()
    {
        _recent.Children.Clear();
        if (_store.Recent.Count == 0)
        {
            _recent.Children.Add(new TextBlock
            {
                Text = "Files you open will appear here.",
                FontSize = 11,
                Foreground = StudioTheme.TextDim,
                Margin = new Thickness(6, 2, 6, 4),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (var recent in _store.Recent)
        {
            var entry = _store.Library.FirstOrDefault(item => item.Path.Equals(recent.Path, StringComparison.OrdinalIgnoreCase));
            string displayTitle = entry?.Title ?? System.IO.Path.GetFileNameWithoutExtension(recent.Path);
            string ext = System.IO.Path.GetExtension(recent.Path).TrimStart('.').ToUpperInvariant();
            bool isActive = recent.Path.Equals(_currentPath, StringComparison.OrdinalIgnoreCase);

            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = displayTitle,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = isActive ? Brushes.White : StudioTheme.TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var subRow = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var dateBlock = new TextBlock { Text = recent.OpenedAt.ToString("MMM d"), FontSize = 10, Foreground = StudioTheme.TextDim };
            DockPanel.SetDock(dateBlock, Dock.Right);
            subRow.Children.Add(dateBlock);
            subRow.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(ext) ? "Local score" : ext, FontSize = 10, FontFamily = StudioTheme.MonoFont, Foreground = StudioTheme.TextDim });
            content.Children.Add(subRow);

            var btn = new Button
            {
                Style = (Style)Resources["NavButton"],
                Padding = new Thickness(9, 7, 9, 7),
                Background = isActive ? StudioTheme.BgElevated : Brushes.Transparent,
                BorderBrush = isActive ? StudioTheme.BorderStrong : Brushes.Transparent,
                ToolTip = recent.Path,
                Content = content
            };
            var path = recent.Path;
            btn.Click += (_, _) => LoadScore(path);
            _recent.Children.Add(btn);
        }
    }

    private void RefreshRegions()
    {
        _regions.Children.Clear();
        var items = _store.Regions.Where(item => item.Path == _currentPath).ToList();

        if (items.Count == 0)
        {
            // Dashed empty-state container matching the studio design
            var emptyHost = new Grid { Margin = new Thickness(0, 2, 0, 0), MinHeight = 132 };
            emptyHost.Children.Add(new Border
            {
                Background = StudioTheme.Hex("#660B0D11"),
                CornerRadius = new CornerRadius(10)
            });
            emptyHost.Children.Add(new Rectangle
            {
                Stroke = StudioTheme.BorderStrong,
                StrokeThickness = 1,
                StrokeDashArray = [4, 3],
                RadiusX = 10,
                RadiusY = 10,
                IsHitTestVisible = false
            });

            var emptyStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16)
            };
            emptyStack.Children.Add(new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = StudioTheme.BgElevated,
                BorderBrush = StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8),
                Child = StudioTheme.Icon(StudioTheme.Icons.Repeat, 15, StudioTheme.TextMuted, 1.8)
            });
            emptyStack.Children.Add(new TextBlock
            {
                Text = "No saved regions yet",
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = StudioTheme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            emptyStack.Children.Add(new TextBlock
            {
                Text = "Drag across measures on the score above, then click Save region to loop it anytime.",
                FontSize = 11,
                Foreground = StudioTheme.TextMuted,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 240,
                Margin = new Thickness(0, 3, 0, 0)
            });
            emptyHost.Children.Add(emptyStack);
            _regions.Children.Add(emptyHost);
            return;
        }

        foreach (var region in items)
        {
            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var jumpContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            jumpContent.Children.Add(new Border
            {
                Background = StudioTheme.AccentMuted,
                BorderBrush = StudioTheme.AccentBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = $"{FormatTickRangeLabel(region.StartTick, region.EndTick)} · {region.Speed:0}%",
                    FontSize = 10,
                    FontFamily = StudioTheme.MonoFont,
                    Foreground = StudioTheme.Accent
                }
            });
            jumpContent.Children.Add(new TextBlock
            {
                Text = region.Name,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = StudioTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var jumpBtn = new Button
            {
                Style = (Style)Resources["GhostButton"],
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4, 4, 6, 4),
                Content = jumpContent
            };
            var captured = region;
            jumpBtn.Click += (_, _) =>
            {
                if (_score.Api is not { } api) return;
                api.PlaybackRange = new PlaybackRange { StartTick = captured.StartTick, EndTick = captured.EndTick };
                api.IsLooping = true;
                if (_loopToggle != null) _loopToggle.IsChecked = true;
                _speed.Value = captured.Speed;
                UpdateSelectionUI(api.PlaybackRange);
                ShowToast($"Loaded loop: {captured.Name}");
            };
            rowGrid.Children.Add(jumpBtn);

            var delBtn = new Button
            {
                Style = (Style)Resources["GhostButton"],
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                ToolTip = "Delete region",
                Content = StudioTheme.Icon(StudioTheme.Icons.Trash, 13, StudioTheme.TextDim, 1.8)
            };
            delBtn.Click += (_, _) =>
            {
                _store.Regions.RemoveAll(r => r.Id == captured.Id);
                Save();
                RefreshRegions();
            };
            Grid.SetColumn(delBtn, 1);
            rowGrid.Children.Add(delBtn);

            _regions.Children.Add(new Border
            {
                Background = StudioTheme.BgElevated,
                BorderBrush = StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 6),
                Child = rowGrid
            });
        }
    }

    private void BuildSettings()
    {
        var content = new StackPanel { MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left };
        _settings.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        content.Children.Add(Text("Native Windows devices · Continuous guitar audio capture", 13, StudioTheme.TextMuted));

        var deviceBody = new StackPanel();
        deviceBody.Children.Add(_audioStatus);
        var selectors = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        selectors.ColumnDefinitions.Add(new ColumnDefinition());
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        selectors.ColumnDefinitions.Add(new ColumnDefinition());
        var inputPanel = new StackPanel();
        inputPanel.Children.Add(Text("Guitar audio input", 12, StudioTheme.TextSecondary));
        inputPanel.Children.Add(_input);
        selectors.Children.Add(inputPanel);
        var outputPanel = new StackPanel();
        outputPanel.Children.Add(Text("Playback audio output", 12, StudioTheme.TextSecondary));
        outputPanel.Children.Add(_output);
        Grid.SetColumn(outputPanel, 2);
        selectors.Children.Add(outputPanel);
        deviceBody.Children.Add(selectors);
        deviceBody.Children.Add(Text("Input channel", 12, StudioTheme.TextSecondary));
        deviceBody.Children.Add(_channel);
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        actions.Children.Add(ActionButton("Refresh devices", RefreshDevices));
        deviceBody.Children.Add(actions);
        deviceBody.Children.Add(Text("Your guitar input stays connected across all screens until Rustychops closes.", 12, Muted));
        deviceBody.Children.Add(Text("Use a clean guitar tone for tuning. Input is analysed locally and is not sent to speakers.", 12, Muted));
        content.Children.Add(Section("AUDIO", "Audio devices", deviceBody));

        _input.SelectionChanged += (_, _) => { if (_refreshing) return; _store.InputDevice = (_input.SelectedItem as AudioDevice)?.Id; Save(); StartInput(); };
        _channel.SelectionChanged += (_, _) => { if (_refreshing) return; _store.InputChannel = Math.Max(0, _channel.SelectedIndex); _audio.ResetChannel(_store.InputChannel); Save(); };
        _output.SelectionChanged += async (_, _) =>
        {
            if (_refreshing || _score.Api == null) return;
            try
            {
                string? id = (_output.SelectedItem as AudioDevice)?.Id;
                await SetPlaybackOutput(id);
                _store.OutputDevice = id;
                Save();
                _audioStatus.Text = "Playback output updated.";
                ShowToast("Playback output updated");
            }
            catch (Exception error) { _audioStatus.Text = $"Output error: {error.Message}"; }
        };

        var meterBody = new StackPanel();
        meterBody.Children.Add(_meter);
        meterBody.Children.Add(_meterText);
        meterBody.Children.Add(Text("−60 dBFS → 0 dBFS · Adjust gain on your interface.", 12, Muted));
        content.Children.Add(Section("SIGNAL", "Input volume", meterBody));

        var tunerBody = new StackPanel();
        _note.Foreground = Accent;
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        tunerBody.Children.Add(_note);
        _frequency.HorizontalAlignment = HorizontalAlignment.Center;
        tunerBody.Children.Add(_frequency);
        tunerBody.Children.Add(_tuner);
        _tuning.HorizontalAlignment = HorizontalAlignment.Center;
        tunerBody.Children.Add(_tuning);
        tunerBody.Children.Add(Text("Flat                       In tune                       Sharp", 12, Muted));
        tunerBody.Children.Add(Text("Standard tuning: E2 · A2 · D3 · G3 · B3 · E4", 13, StudioTheme.TextSecondary));
        _reference.ItemsSource = new[] { 432d, 440d, 442d };
        _reference.SelectedItem = _store.TunerReference;
        _reference.SelectionChanged += (_, _) => { if (_reference.SelectedItem is double reference) { _store.TunerReference = reference; Save(); } };
        tunerBody.Children.Add(Text("Reference pitch (A4 Hz)", 12, StudioTheme.TextSecondary));
        tunerBody.Children.Add(_reference);
        content.Children.Add(Section("TUNE", "Guitar tuner", tunerBody));
    }

    public void ShowSettings(bool settings)
    {
        if (!CanLeaveEditor()) return;
        LeaveLearn();
        _editor.Visibility = Visibility.Collapsed;
        _libraryPage.Visibility = _newScorePage.Visibility = Visibility.Collapsed;
        _settingsVisible = settings;
        _settings.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        _practice.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        SetActiveNav(settings ? "settings" : "practice");
        if (settings)
        {
            _score.Api?.Stop();
            SetStatus("Ready", StudioTheme.Emerald);
            RefreshDevices();
        }
        else if (_score.Api != null)
        {
            _score.Api.PlaybackSpeed = _speed.Value / 100.0;
            _score.Api.IsLooping = _loopToggle?.IsChecked == true;
            _score.Api.CountInVolume = _countInEnabled ? 0.8 : 0;
        }
    }

    public void ShowLearn(bool profile = false)
    {
        if (!CanLeaveEditor()) return;
        _score.Api?.Stop();
        SetStatus("Ready", StudioTheme.Emerald);
        _settingsVisible = false;
        _practice.Visibility = _settings.Visibility = _libraryPage.Visibility = _newScorePage.Visibility = _editor.Visibility = Visibility.Collapsed;
        _learn.Visibility = Visibility.Visible;
        SetActiveNav(profile ? "profile" : "learn");
        if (profile) _learn.ShowProfile(); else _learn.ShowHome();
    }

    private void LeaveLearn()
    {
        if (_learn.Visibility != Visibility.Visible) return;
        _learn.PausePractice();
        _learn.Visibility = Visibility.Collapsed;
        if (_beforeLesson != null && _score.Api != null)
        {
            _score.Api.RenderScore(_beforeLesson, null!, null!);
            _beforeLesson = null;
            _restoreLessonPlayback?.Invoke();
            _restoreLessonPlayback = null;
        }
    }

    private void BuildLibrary()
    {
        var content = new StackPanel();
        var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(ActionButton("Add score", AddScore));
        actions.Children.Add(ActionButton("New score", ShowNewScore));
        DockPanel.SetDock(actions, Dock.Right);
        topRow.Children.Add(actions);
        var headingStack = new StackPanel();
        headingStack.Children.Add(Text("Local Score Library", 18));
        headingStack.Children.Add(_libraryStatus);
        topRow.Children.Add(headingStack);
        content.Children.Add(topRow);
        content.Children.Add(_libraryEntries);
        _libraryPage.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        RefreshLibrary();
    }

    private void UpdateLibraryBadge()
    {
        if (_libraryCountBadge != null) _libraryCountBadge.Text = _store.Library.Count.ToString();
    }

    private void RefreshLibrary()
    {
        UpdateLibraryBadge();
        _libraryEntries.Children.Clear();
        if (_store.Library.Count == 0)
        {
            _libraryEntries.Children.Add(Card(Text("Your library is empty. Add an existing score or create a new one.", 13, Muted)));
            return;
        }
        foreach (var entry in _store.Library)
        {
            var row = new DockPanel();
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var view = ActionButton("View", () => LoadScore(entry.Path));
            var edit = ActionButton("Edit", () => ShowEditor(entry));
            var info = ActionButton("Info", () => ShowScoreInfo(entry));
            var delete = ActionButton("Delete", () => DeleteScore(entry));
            view.IsEnabled = edit.IsEnabled = info.IsEnabled = File.Exists(entry.Path);
            actions.Children.Add(view);
            actions.Children.Add(edit);
            actions.Children.Add(info);
            actions.Children.Add(delete);
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);

            var detail = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            detail.Children.Add(new TextBlock { Text = entry.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            detail.Children.Add(new TextBlock
            {
                Text = $"{System.IO.Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant()} · Added {entry.AddedAt:d}" + (File.Exists(entry.Path) ? "" : " · File unavailable"),
                FontSize = 11,
                Foreground = StudioTheme.TextMuted,
                Margin = new Thickness(0, 3, 0, 0)
            });
            row.Children.Add(detail);
            _libraryEntries.Children.Add(Card(row));
        }
    }

    private bool CanLeaveEditor()
    {
        if (_editor.Visibility != Visibility.Visible) return true;
        if (!_editor.TryLeave()) return false;
        _editorPlaybackVersion++;
        _score.Api?.Stop();
        if (_sidebarWasCollapsedBeforeEditor.HasValue)
        {
            SetSidebarCollapsed(_sidebarWasCollapsedBeforeEditor.Value);
            _sidebarWasCollapsedBeforeEditor = null;
        }
        return true;
    }

    public void ShowEditor(LibraryScore entry)
    {
        if (!CanLeaveEditor()) return;
        LeaveLearn();
        try
        {
            _editor.Load(entry);
            _score.Api?.Stop();
            _settingsVisible = false;
            _practice.Visibility = _settings.Visibility = _newScorePage.Visibility = _libraryPage.Visibility = Visibility.Collapsed;
            _editor.Visibility = Visibility.Visible;
            if (!_sidebarWasCollapsedBeforeEditor.HasValue) _sidebarWasCollapsedBeforeEditor = _sidebarCollapsed;
            SetSidebarCollapsed(true);
            SetActiveNav("editor");
        }
        catch (Exception error) { _libraryStatus.Text = "Could not edit score: " + error.Message; }
    }

    private void ShowScoreInfo(LibraryScore entry)
    {
        try { new ScoreInfoWindow(this, _scoreLibrary, entry).ShowDialog(); RefreshLibrary(); }
        catch (Exception error) { _libraryStatus.Text = "Could not load score info: " + error.Message; }
    }

    private void DeleteScore(LibraryScore entry)
    {
        if (MessageBox.Show(this, $"Delete ‘{entry.Title}’ and its notes from your local library? Your original imported file and exports will be kept.", "Delete score", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { _scoreLibrary.Delete(entry); _libraryStatus.Text = "Deleted from your local library."; RefreshLibrary(); RefreshRecent(); }
        catch (Exception error) { _libraryStatus.Text = "Could not delete score: " + error.Message; }
    }

    public bool ShowLibrary()
    {
        if (!CanLeaveEditor()) return false;
        LeaveLearn();
        _editor.Visibility = Visibility.Collapsed;
        _score.Api?.Stop();
        SetStatus("Ready", StudioTheme.Emerald);
        _settingsVisible = false;
        _practice.Visibility = _settings.Visibility = _newScorePage.Visibility = Visibility.Collapsed;
        _libraryPage.Visibility = Visibility.Visible;
        SetActiveNav("library");
        RefreshLibrary();
        return true;
    }

    public void ShowNewScore()
    {
        if (!CanLeaveEditor()) return;
        LeaveLearn();
        _editor.Visibility = Visibility.Collapsed;
        _score.Api?.Stop();
        _settingsVisible = false;
        _practice.Visibility = _settings.Visibility = _libraryPage.Visibility = Visibility.Collapsed;
        _newScorePage.Visibility = Visibility.Visible;
        SetActiveNav("new-score");
    }

    private void AddScore()
    {
        var picker = new OpenFileDialog { Title = "Add scores to Library", Multiselect = true, Filter = "Guitar Pro and MusicXML scores|*.gp;*.gpx;*.gp3;*.gp4;*.gp5;*.xml;*.musicxml;*.capx" };
        if (picker.ShowDialog(this) != true) return;
        int added = 0;
        var failures = new List<string>();
        foreach (var path in picker.FileNames)
        {
            try { int previous = _store.Library.Count; _scoreLibrary.Add(path); if (_store.Library.Count > previous) added++; }
            catch (Exception error) { failures.Add($"{System.IO.Path.GetFileName(path)}: {error.Message}"); }
        }
        _libraryStatus.Text = $"Added {added} score(s). Identical files already in the library are skipped." + (failures.Count == 0 ? "" : "\n" + string.Join("\n", failures));
        ShowLibrary();
    }

    private void WireLearnAndEditorEvents()
    {
        _learn.ProfileRequested += () => ShowLearn(true);
        _learn.LearnViewRequested += () => SetActiveNav("learn");
        _learn.ToastRequested += ShowToast;
        _learn.SettingsRequested += () => ShowSettings(true);
        _learn.StopRequested += () => { _lessonPlaybackVersion++; _score.Api?.Stop(); };
        _learn.TransportChanged += (speed, loop) => { if (_beforeLesson != null && _score.Api != null) { _score.Api.PlaybackSpeed = speed; _score.Api.IsLooping = loop; } };
        _learn.ListenRequested += async text =>
        {
            int version = ++_lessonPlaybackVersion;
            try
            {
                var api = PracticeApi;
                if (_beforeLesson == null)
                {
                    _beforeLesson = api.Score;
                    var range = api.PlaybackRange;
                    var speed = api.PlaybackSpeed;
                    var loop = api.IsLooping;
                    var countIn = api.CountInVolume;
                    _restoreLessonPlayback = () => { api.PlaybackRange = range; api.PlaybackSpeed = speed; api.IsLooping = loop; api.CountInVolume = countIn; };
                }
                api.Stop();
                api.PlaybackRange = null!;
                api.IsLooping = _learn.ExampleLoop;
                api.PlaybackSpeed = _learn.ExampleSpeed;
                api.CountInVolume = 0.8;
                api.Tex(text, null!);
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    await Task.Delay(100);
                    if (version != _lessonPlaybackVersion || _learn.Visibility != Visibility.Visible) return;
                    if (api.IsReadyForPlayback) { api.Play(); return; }
                }
                MessageBox.Show(this, "Example is still loading. Try Listen again.", "Learn");
            }
            catch (Exception error) { MessageBox.Show(this, "Could not play example: " + error.Message, "Learn"); }
        };

        _newScorePage.CreateRequested += options => { var entry = _scoreLibrary.Create(options); RefreshLibrary(); ShowEditor(entry); };
        _editor.Saved += _ => { RefreshLibrary(); RefreshRecent(); };
        _editor.ViewRequested += entry => LoadScore(entry.Path);
        _editor.LibraryRequested += () => ShowLibrary();
        _newScorePage.CancelRequested += () => ShowLibrary();
        _editor.PlayRequested += async request =>
        {
            int version = ++_editorPlaybackVersion;
            try
            {
                var api = PracticeApi;
                api.Stop();
                api.PlaybackSpeed = request.Speed;
                api.IsLooping = request.Loop;
                api.MetronomeVolume = request.Metronome ? 0.8 : 0;
                api.CountInVolume = request.CountIn ? 0.8 : 0;
                api.PlaybackRange = request.Loop && request.LoopStartTick.HasValue && request.LoopEndTick.HasValue
                    ? new AlphaTab.Synth.PlaybackRange { StartTick = request.LoopStartTick.Value, EndTick = request.LoopEndTick.Value }
                    : null!;
                var preview = AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(ScoreLibrary.Encode(request.Score), api.Settings);
                api.RenderScore(preview, null!, null!);
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    await Task.Delay(100);
                    if (version != _editorPlaybackVersion || _editor.Visibility != Visibility.Visible) return;
                    if (!api.IsReadyForPlayback) continue;
                    if (request.StartTick > 0) api.TickPosition = request.StartTick;
                    api.Play();
                    _editor.SetStatus("Playing from cursor · Save (Ctrl+S) to keep edits locally.");
                    return;
                }
                _editor.SetStatus("Playback is still loading. Try Play again.");
            }
            catch (Exception error) { _editor.SetStatus("Playback error: " + error.Message); }
        };
        _editor.StopRequested += () => { _editorPlaybackVersion++; _score.Api?.Stop(); _editor.SetStatus("Playback stopped."); };
        _editor.AuditionNoteRequested += note =>
        {
            int midi = (int)Math.Round(note.RealValue);
            if (midi > 0) _auditionSynth.PlayMidiNote(midi, note.IsPalmMute || note.IsDead);
        };
    }

    private void RefreshDevices()
    {
        try
        {
            _refreshing = true;
            var inputs = new[] { new AudioDevice("", "System default input") }.Concat(AudioInput.Devices(DataFlow.Capture)).ToList();
            if (!string.IsNullOrEmpty(_store.InputDevice) && inputs.All(item => item.Id != _store.InputDevice))
                inputs.Add(new AudioDevice(_store.InputDevice, "Saved guitar input (disconnected)"));
            var outputs = new[] { new AudioDevice("", "System default output") }.Concat(AudioInput.Devices(DataFlow.Render)).ToList();
            _input.ItemsSource = inputs;
            _input.SelectedItem = inputs.FirstOrDefault(item => item.Id == _store.InputDevice) ?? inputs[0];
            _output.ItemsSource = outputs;
            _output.SelectedItem = outputs.FirstOrDefault(item => item.Id == _store.OutputDevice) ?? outputs[0];
            _channel.ItemsSource = Enumerable.Range(1, _audio.ChannelCount).Select(index => $"Channel {index}").ToList();
            _channel.SelectedIndex = Math.Min(_store.InputChannel, _audio.ChannelCount - 1);
            _deviceSignature = string.Join('|', inputs.Concat(outputs).Select(item => item.Id));
        }
        catch (Exception error) { _audioStatus.Text = $"Device discovery failed: {error.Message}"; }
        finally { _refreshing = false; }
    }

    private void StartInput()
    {
        try
        {
            _audio.Start((_input.SelectedItem as AudioDevice)?.Id);
            _audio.ResetChannel(_store.InputChannel);
            _refreshing = true;
            _channel.ItemsSource = Enumerable.Range(1, _audio.ChannelCount).Select(index => $"Channel {index}").ToList();
            _channel.SelectedIndex = Math.Min(_store.InputChannel, _audio.ChannelCount - 1);
            _refreshing = false;
            _audioStatus.Text = "Listening through Windows WASAPI. Pluck one string and let it ring.";
            UpdateSidebarAudioStatus();
        }
        catch (Exception error)
        {
            _refreshing = false;
            _audio.Stop();
            _audioStatus.Text = $"Could not open input: {error.Message} Retrying automatically.";
            UpdateSidebarAudioStatus();
        }
    }

    private void UpdateSidebarAudioStatus()
    {
        if (_sidebarAudioDot == null || _sidebarAudioLabel == null) return;
        double khz = _audio.SampleRate / 1000.0;
        string rateText = Math.Abs(khz - Math.Round(khz)) < 0.05 ? $"{khz:0} kHz" : $"{khz:0.0} kHz";
        _sidebarAudioDot.Fill = _audio.Running ? StudioTheme.Emerald : StudioTheme.Amber;
        _sidebarAudioLabel.Text = _audio.Running ? $"WASAPI · {rateText}" : "WASAPI · Reconnecting";
    }

    private void ReadAudio()
    {
        if (++_devicePollTicks >= 25)
        {
            _devicePollTicks = 0;
            try
            {
                var endpoints = new[] { new AudioDevice("", "") }.Concat(AudioInput.Devices(DataFlow.Capture)).Concat(new[] { new AudioDevice("", "") }).Concat(AudioInput.Devices(DataFlow.Render));
                if (string.Join('|', endpoints.Select(item => item.Id)) != _deviceSignature) RefreshDevices();
            }
            catch (Exception error) { _audioStatus.Text = $"Device update failed: {error.Message}"; }
            if (!_audio.Running) StartInput();
        }
        if (!_settingsVisible) return;
        var reading = _audio.Read();
        _meter.Value = reading.Decibels;
        _meterText.Text = reading.Clipping ? "Clipping — lower your interface gain" : reading.Decibels <= -60 ? "No signal" : $"{reading.Decibels:0.0} dBFS";
        if (reading.Frequency is double frequency)
        {
            var pitch = PitchDetector.Describe(frequency, _store.TunerReference);
            _note.Text = pitch.Name;
            _frequency.Text = $"{frequency:0.0} Hz";
            _tuner.Value = Math.Clamp(pitch.Cents, -50, 50);
            _tuning.Text = Math.Abs(pitch.Cents) <= 5 ? "In tune" : $"{Math.Abs(pitch.Cents):0} cents {(pitch.Cents < 0 ? "flat" : "sharp")}";
        }
        else
        {
            _note.Text = "—";
            _frequency.Text = "";
            _tuner.Value = 0;
            _tuning.Text = _audio.Running ? "Pluck one string and let it ring" : "Waiting for guitar input to reconnect";
        }
    }

    private void HandleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _shortcutsModal.Visibility == Visibility.Visible)
        {
            ToggleShortcutsModal(false);
            e.Handled = true;
            return;
        }
        if (_shortcutsModal.Visibility == Visibility.Visible) return;
        if (_learn.Visibility == Visibility.Visible && _learn.HandleProfileKeyDown(e)) return;
        if (_practice.Visibility != Visibility.Visible) return;
        if (Keyboard.FocusedElement is TextBoxBase or ComboBox) return;

        switch (e.Key)
        {
            case Key.Space:
                if (_play.IsEnabled) _score.Api?.PlayPause();
                e.Handled = true;
                break;
            case Key.Home:
                RestartPlayback();
                e.Handled = true;
                break;
            case Key.L:
                if (_loopToggle != null)
                {
                    _loopToggle.IsChecked = _loopToggle.IsChecked != true;
                    if (_score.Api != null) _score.Api.IsLooping = _loopToggle.IsChecked == true;
                }
                e.Handled = true;
                break;
            case Key.M:
                if (_metronomeToggle != null)
                {
                    _metronomeToggle.IsChecked = _metronomeToggle.IsChecked != true;
                    if (_score.Api != null) _score.Api.MetronomeVolume = _metronomeToggle.IsChecked == true ? 0.8 : 0;
                }
                e.Handled = true;
                break;
            case Key.OemOpenBrackets:
                SetSpeed(_speed.Value - 5);
                e.Handled = true;
                break;
            case Key.OemCloseBrackets:
                SetSpeed(_speed.Value + 5);
                e.Handled = true;
                break;
        }
    }

    private Grid BuildShortcutsModal()
    {
        _shortcutsModal = new Grid
        {
            Background = StudioTheme.Hex("#A6000000"),
            Visibility = Visibility.Collapsed
        };
        _shortcutsModal.MouseDown += (s, e) => { if (ReferenceEquals(e.OriginalSource, _shortcutsModal)) ToggleShortcutsModal(false); };

        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var closeBtn = new Button
        {
            Style = (Style)Resources["GhostButton"],
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Close, 14)
        };
        closeBtn.Click += (_, _) => ToggleShortcutsModal(false);
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        header.Children.Add(new TextBlock
        {
            Text = "Keyboard Shortcuts",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        var sections = new (string Heading, (string Desc, string[] Keys)[] Items)[]
        {
            ("PRACTICE & PROFILE", [
                ("Play / Pause", ["Space"]),
                ("Restart from beginning", ["Home"]),
                ("Toggle loop playback", ["L"]),
                ("Toggle metronome", ["M"]),
                ("Speed −5% / +5%", ["[", "]"]),
                ("Profile: Focus drill search / Switch tabs", ["/", "1–3"])
            ]),
            ("SCORE EDITOR (GUITAR PRO)", [
                ("Enter fret directly on active string", ["0–9"]),
                ("Move beat / move string", ["← →", "↑ ↓"]),
                ("Jump bar / extend selection", ["Tab", "Shift+←→"]),
                ("Duration shorter / longer · Dot · Triplet", ["+", "−", ".", "/"]),
                ("Rest · Tie · Palm Mute · Let Ring", ["R", "L", "P", "I"]),
                ("Dead · Ghost · H/P · Slide · Bend · Vib · Harm", ["X", "O", "H", "S", "B", "V", "Y"]),
                ("Cut / Copy / Paste · Duplicate Bar", ["Ctrl+X/C/V", "Ctrl+D"]),
                ("Command Palette · Palette · Inspectors · Global · Fretboard", ["Ctrl+E", "F2", "F5/F6", "F8", "Ctrl+F6"])
            ])
        };

        foreach (var (sectionHeading, items) in sections)
        {
            stack.Children.Add(new TextBlock
            {
                Text = sectionHeading,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = StudioTheme.Accent,
                Margin = new Thickness(0, 6, 0, 8)
            });
            foreach (var (desc, keys) in items)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                var keyPanel = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var k in keys)
                {
                    keyPanel.Children.Add(new Border
                    {
                        Background = StudioTheme.BgElevated,
                        BorderBrush = StudioTheme.BorderSubtle,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(7, 2, 7, 2),
                        Margin = new Thickness(4, 0, 0, 0),
                        Child = new TextBlock { Text = k, FontSize = 10.5, FontFamily = StudioTheme.MonoFont, Foreground = StudioTheme.TextPrimary }
                    });
                }
                DockPanel.SetDock(keyPanel, Dock.Right);
                row.Children.Add(keyPanel);
                row.Children.Add(new TextBlock { Text = desc, FontSize = 12, Foreground = StudioTheme.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
                stack.Children.Add(row);
            }
        }

        var modalCard = new Border
        {
            Width = 560,
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = stack
        };
        _shortcutsModal.Children.Add(modalCard);
        return _shortcutsModal;
    }

    private void ToggleShortcutsModal(bool show)
    {
        _shortcutsModal.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private Border BuildToastHost()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = StudioTheme.Accent, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        _toastText = new TextBlock { FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brushes.White };
        row.Children.Add(_toastText);

        _toastBorder = new Border
        {
            Background = StudioTheme.BgElevated,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 9, 14, 9),
            Margin = new Thickness(0, 0, 20, 20),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = row
        };
        return _toastBorder;
    }

    private void Save() { try { _store.Save(_storePath); } catch (Exception error) { SetStatus($"Could not save settings: {error.Message}", StudioTheme.Rose); } }

    public static bool OutputIdsMatch(string playbackId, string? endpointId) =>
        endpointId != null && (playbackId == endpointId || Guid.TryParse(endpointId.Split('{').Last().TrimEnd('}'), out var id) && playbackId.Equals(id.ToString("N"), StringComparison.OrdinalIgnoreCase));

    public async Task SetPlaybackOutput(string? id)
    {
        var api = PracticeApi;
        var devices = await api.EnumerateOutputDevices();
        var selected = devices.FirstOrDefault(device => OutputIdsMatch(device.DeviceId, id));
        if (!string.IsNullOrEmpty(id) && selected == null) throw new InvalidOperationException("The playback engine cannot use that output. Refresh devices or choose the system default.");
        await api.SetOutputDevice(selected!);
    }

    public async Task<IReadOnlyList<string>> PlaybackDevices() =>
        _score.Api == null ? [] : (await _score.Api.EnumerateOutputDevices()).Select(device => $"{device.DeviceId}: {device.Label}").ToList();

    private void Ui(Action action) { if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(action); }
    private static string Time(double milliseconds) => TimeSpan.FromMilliseconds(Math.Max(0, milliseconds)).ToString(@"m\:ss");

    private Button CreateNavButton(string iconPath, string label, Action onClick, UIElement? trailing = null)
    {
        var dock = new DockPanel();
        if (trailing != null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            dock.Children.Add(trailing);
        }
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(StudioTheme.InheritIcon(iconPath, 15));
        var text = new TextBlock { Text = label, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _sidebarLabels.Add(text);
        left.Children.Add(text);
        dock.Children.Add(left);

        var btn = new Button
        {
            Style = (Style)Resources["NavButton"],
            ToolTip = label,
            Content = dock
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private Button CreateSubNavButton(string label, Action onClick)
    {
        var btn = new Button
        {
            Style = (Style)Resources["SubNavButton"],
            Content = label
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private ToggleButton CreateModeChip(string iconPath, string label, bool initial, Action<bool> onToggle)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(StudioTheme.InheritIcon(iconPath, 13));
        row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var chip = new ToggleButton
        {
            Style = (Style)Resources["ModeChip"],
            IsChecked = initial,
            Content = row
        };
        chip.Click += (_, _) => onToggle(chip.IsChecked == true);
        return chip;
    }

    private static StackPanel IconLabel(string iconPath, string label, double iconSize, Brush? fixedIconBrush = null, bool filled = false)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(fixedIconBrush != null
            ? StudioTheme.Icon(iconPath, iconSize, fixedIconBrush, 1.9, filled)
            : StudioTheme.InheritIcon(iconPath, iconSize, 1.9, filled));
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    private static Border MetaBadge(string? iconPath, TextBlock label, Brush? iconBrush)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (iconPath != null)
        {
            row.Children.Add(StudioTheme.Icon(iconPath, 12, iconBrush ?? StudioTheme.TextMuted, 1.9));
            label.Margin = new Thickness(6, 0, 0, 0);
        }
        row.Children.Add(label);
        return new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(0, 0, 8, 0),
            Child = row
        };
    }

    private static Border BuildStudioCard(string eyebrow, string title, UIElement headerRight, UIElement body)
    {
        var dock = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(headerRight, Dock.Right);
        header.Children.Add(headerRight);

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = eyebrow, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = StudioTheme.Accent });
        titleStack.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 1, 0, 0) });
        header.Children.Add(titleStack);

        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(body);

        return new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 14, 18, 14),
            Child = dock
        };
    }

    private static TextBlock Text(string text, double size = 12, Brush? color = null) =>
        new() { Text = text, FontSize = size, Foreground = color ?? StudioTheme.TextPrimary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 5, 4, 7), VerticalAlignment = VerticalAlignment.Center };

    private static Button ActionButton(string title, Action action)
    {
        var button = new Button { Content = title };
        button.Click += (_, _) => action();
        return button;
    }

    private static Border Card(UIElement child) => new()
    {
        Child = child,
        Background = StudioTheme.BgPanel,
        BorderBrush = StudioTheme.BorderSubtle,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(16),
        Margin = new Thickness(0, 0, 0, 12)
    };

    private static Border Section(string eyebrow, string title, UIElement body)
    {
        var dock = new DockPanel();
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        heading.Children.Add(new TextBlock { Text = eyebrow, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = StudioTheme.Accent });
        heading.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 0) });
        DockPanel.SetDock(heading, Dock.Top);
        dock.Children.Add(heading);
        dock.Children.Add(body);
        return Card(dock);
    }

    private const string SampleScore = """
        \title "Getting Started — C Major Run"
        \subtitle "Guitar Standard Tuning · Alternate Picking Exercise"
        \tempo 100
        \ts 4 4
        .
        :8 5.6 7.6 8.6 5.5 7.5 8.5 10.5 7.4 |
        8.4 10.4 7.3 9.3 10.3 7.2 8.2 10.2 |
        10.2 8.2 7.2 10.3 9.3 7.3 10.4 8.4 |
        7.4 10.5 8.5 7.5 5.5 8.6 7.6 5.6 |
        """;
}
