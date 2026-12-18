using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Rustychops;

/// <summary>Redesigned Practice Profile view featuring KPI summary, skill track cards, interactive 12-key fretboard, achievements, and floating practice timer.</summary>
internal sealed class ProfilePage : Grid
{
    private static readonly string[] KeyShortNames = ["Fm", "F♯m", "Gm", "A♭m", "Am", "B♭m", "Bm", "Cm", "D♭m", "Dm", "E♭m", "Em"];
    private static readonly string[] KeyRootNames = ["F", "F♯", "G", "A♭", "A", "B♭", "B", "C", "D♭", "D", "E♭", "E"];
    private static readonly string[] KeyFullNames = ["F minor", "F♯ / G♭ minor", "G minor", "A♭ minor", "A minor", "B♭ minor", "B minor", "C minor", "D♭ minor", "D minor", "E♭ minor", "E minor"];
    private static readonly int[] InlayFrets = [3, 5, 7, 9, 12];

    private readonly LearnStore _store;
    private readonly Action _saveStore;
    private readonly Func<string?> _getWarning;

    private string _activeTab = "tracks"; // tracks | keys | achievements
    private string _filter = "all";       // all | todo | review | done
    private string _search = "";
    private int _selectedFret = 5;        // 1..12 (default A minor, fret 5)
    private readonly HashSet<string> _collapsedTracks = [];

    // Profile inline practice timer state
    private readonly DispatcherTimer _practiceTick = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _timerLessonId;
    private string? _timerPartId;
    private string _timerLabel = "";
    private int _timerElapsed;
    private bool _timerRunning;

    // Persistent layout controls
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _heroWarningHost = new();
    private readonly TextBlock _profileNameText = new();
    private readonly TextBlock _heroSubtitle = new();
    private readonly Button _continueBtn = new();
    private readonly TextBlock _continueBtnLabel = new();

    // KPI controls
    private readonly Grid _kpiRingHost = new();
    private readonly TextBlock _kpiPctText = new();
    private readonly TextBlock _kpiCompletedText = new();
    private readonly TextBlock _kpiTimeText = new();
    private readonly TextBlock _kpiReviewText = new();
    private readonly TextBlock _kpiAchievementsText = new();

    // Tab & filter toolbar controls
    private readonly Dictionary<string, Button> _tabButtons = [];
    private readonly StackPanel _filterControls = new();
    private readonly TextBox _searchBox = new();
    private readonly TextBlock _searchPlaceholder = new();
    private readonly Button _searchClearBtn = new();
    private readonly Dictionary<string, Button> _filterButtons = [];
    private readonly Button _toggleCollapseBtn = new();

    // Tab views
    private readonly StackPanel _viewTracks = new();
    private readonly Grid _tracksGrid = new();
    private readonly TextBlock _keysCountBadge = new();
    private readonly Border _keysProgressFill = new();
    private readonly TextBlock _keysTotalTimeText = new();
    private readonly Grid _keysCompactGrid = new();

    private readonly Border _viewKeys = new();
    private readonly StackPanel _selectedKeyActions = new();
    private readonly Border _fretboardHost = new();
    private readonly Grid _keysDetailedGrid = new();

    private readonly Border _viewAchievements = new();
    private readonly TextBlock _achievementsBadge = new();
    private readonly Grid _achievementsGrid = new();

    // Floating practice timer bar
    private readonly Border _timerBar;
    private readonly TextBlock _timerDrillName = new();
    private readonly TextBlock _timerClockText = new();
    private readonly Button _timerPauseBtn = new();

    // Modals
    private readonly Grid _renameModal;
    private readonly TextBox _renameInput = new();
    private readonly Grid _resetModal;

    public event Action<GuitarLesson, string?>? OpenLessonRequested;
    public event Action? LearnHomeRequested;
    public event Action<string>? ToastRequested;

    public bool IsTimerRunning => _timerRunning && _timerLessonId != null;

    public ProfilePage(LearnStore store, Action saveStore, Func<string?> getWarning)
    {
        _store = store;
        _saveStore = saveStore;
        _getWarning = getWarning;

        _practiceTick.Tick += (_, _) =>
        {
            if (!_timerRunning || _timerLessonId == null) return;
            _timerElapsed++;
            _timerClockText.Text = FormatClock(_timerElapsed);
        };

        var pageStack = new StackPanel
        {
            MaxWidth = 1160,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 96)
        };

        pageStack.Children.Add(BuildHeroCard());
        pageStack.Children.Add(BuildToolbar());
        pageStack.Children.Add(BuildTracksView());
        pageStack.Children.Add(BuildKeysMatrixView());
        pageStack.Children.Add(BuildAchievementsView());
        pageStack.Children.Add(BuildFooter());

        _scroll = new ScrollViewer
        {
            Content = pageStack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 0)
        };

        _timerBar = BuildTimerBar();
        _renameModal = BuildRenameModal();
        _resetModal = BuildResetModal();

        Children.Add(_scroll);
        Children.Add(_timerBar);
        Children.Add(_renameModal);
        Children.Add(_resetModal);

        SwitchTab("tracks");
        Refresh();
    }

    public void Refresh()
    {
        RenderWarning();
        RenderKPIs();
        RenderTracks();
        RenderKeysCompact();
        if (_activeTab == "keys") RenderKeysMatrixTab();
        if (_activeTab == "achievements") RenderAchievementsTab();
        UpdateCollapseButtonText();
        UpdateFilterButtonStyles();
    }

    public void PauseAndFlushTimer()
    {
        if (_timerLessonId == null || _timerPartId == null) return;
        _practiceTick.Stop();
        _timerRunning = false;
        if (_timerElapsed > 0)
        {
            var before = _store.Unlocked.Keys.ToHashSet();
            _store.AddTime(_timerLessonId, _timerPartId, _timerElapsed);
            _saveStore();
            NotifyNewAchievements(before);
        }
        _timerLessonId = null;
        _timerPartId = null;
        _timerElapsed = 0;
        _timerBar.Visibility = Visibility.Collapsed;
    }

    public bool HandleKeyDown(KeyEventArgs e)
    {
        if (_renameModal.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                _renameModal.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return true;
            }
            return false;
        }

        if (_resetModal.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                _resetModal.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return true;
            }
            return false;
        }

        if (Keyboard.FocusedElement is TextBoxBase)
        {
            if (e.Key == Key.Escape)
            {
                Keyboard.ClearFocus();
                e.Handled = true;
                return true;
            }
            return false;
        }

        switch (e.Key)
        {
            case Key.OemQuestion: // '/'
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    if (_activeTab != "tracks") SwitchTab("tracks");
                    _searchBox.Focus();
                    e.Handled = true;
                    return true;
                }
                break;
            case Key.D1:
            case Key.NumPad1:
                SwitchTab("tracks");
                e.Handled = true;
                return true;
            case Key.D2:
            case Key.NumPad2:
                SwitchTab("keys");
                e.Handled = true;
                return true;
            case Key.D3:
            case Key.NumPad3:
                SwitchTab("achievements");
                e.Handled = true;
                return true;
            case Key.Space:
                if (_timerLessonId != null)
                {
                    ToggleTimerPause();
                    e.Handled = true;
                    return true;
                }
                break;
        }

        return false;
    }

    // -------------------------------------------------------------------------
    // Hero Summary Card + 4-Column KPI Row
    // -------------------------------------------------------------------------

    private Border BuildHeroCard()
    {
        var outer = new StackPanel();

        // Top row: Player identity (left) + Actions (right)
        var topRow = new DockPanel();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var learnBtn = MakeSubtleButton("Learn", null, () => LearnHomeRequested?.Invoke());
        learnBtn.ToolTip = "Return to Learn home";
        learnBtn.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(learnBtn);

        var resetBtn = MakeSubtleButton("Reset", null, () => _resetModal.Visibility = Visibility.Visible);
        resetBtn.ToolTip = "Reset local practice progress back to 0s";
        resetBtn.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(resetBtn);

        var continueContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        continueContent.Children.Add(StudioTheme.InheritIcon(StudioTheme.Icons.Play, 14, 2.0, filled: true));
        _continueBtnLabel.Margin = new Thickness(8, 0, 0, 0);
        _continueBtnLabel.VerticalAlignment = VerticalAlignment.Center;
        _continueBtnLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        _continueBtnLabel.MaxWidth = 240;
        continueContent.Children.Add(_continueBtnLabel);

        _continueBtn.Content = continueContent;
        _continueBtn.Padding = new Thickness(15, 9, 15, 9);
        _continueBtn.FontSize = 13;
        _continueBtn.FontWeight = FontWeights.SemiBold;
        _continueBtn.Cursor = Cursors.Hand;
        _continueBtn.Template = CreateAccentPillButtonTemplate();
        _continueBtn.Click += (_, _) => StartNextSuggestedDrill();
        actions.Children.Add(_continueBtn);

        DockPanel.SetDock(actions, Dock.Right);
        topRow.Children.Add(actions);

        // Left: Avatar + Name + Tuning Pill + Subtitle
        var identityRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var avatarGrid = new Grid { Width = 56, Height = 56, Margin = new Thickness(0, 0, 16, 0) };
        avatarGrid.Children.Add(new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(14),
            Background = StudioTheme.AccentMuted,
            BorderBrush = StudioTheme.AccentBorder,
            BorderThickness = new Thickness(1),
            Child = StudioTheme.Icon(StudioTheme.Icons.Guitar, 26, StudioTheme.Accent, 1.8)
        });
        avatarGrid.Children.Add(new Ellipse
        {
            Width = 14,
            Height = 14,
            Fill = StudioTheme.Emerald,
            Stroke = StudioTheme.BgPanel,
            StrokeThickness = 2.2,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -2, -2),
            ToolTip = "Offline local profile ready"
        });
        identityRow.Children.Add(avatarGrid);

        var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var nameBtnContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _profileNameText.FontSize = 18;
        _profileNameText.FontWeight = FontWeights.SemiBold;
        _profileNameText.VerticalAlignment = VerticalAlignment.Center;
        nameBtnContent.Children.Add(_profileNameText);
        var pencil = StudioTheme.Icon(StudioTheme.Icons.Pencil, 13, StudioTheme.TextDim, 1.8);
        pencil.Margin = new Thickness(7, 1, 0, 0);
        nameBtnContent.Children.Add(pencil);

        var editNameBtn = new Button
        {
            Content = nameBtnContent,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = StudioTheme.TextPrimary,
            Padding = new Thickness(0, 2, 4, 2),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "Click to rename local profile",
            Template = CreateHoverAccentTextButtonTemplate()
        };
        editNameBtn.Click += (_, _) => OpenRenameModal();
        nameLine.Children.Add(editNameBtn);

        nameLine.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 2, 9, 2),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "Standard Tuning (E)",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = StudioTheme.TextMuted
            }
        });

        nameStack.Children.Add(nameLine);

        _heroSubtitle.FontSize = 12.5;
        _heroSubtitle.Foreground = StudioTheme.TextMuted;
        _heroSubtitle.Margin = new Thickness(0, 4, 0, 0);
        _heroSubtitle.TextWrapping = TextWrapping.Wrap;
        nameStack.Children.Add(_heroSubtitle);
        nameStack.Children.Add(_heroWarningHost);

        identityRow.Children.Add(nameStack);
        topRow.Children.Add(identityRow);
        outer.Children.Add(topRow);

        // Divider
        outer.Children.Add(new Border
        {
            Height = 1,
            Background = StudioTheme.BorderSubtle,
            Margin = new Thickness(0, 20, 0, 18)
        });

        // Compact 4-column KPI row
        var kpiGrid = new Grid();
        for (int i = 0; i < 4; i++)
        {
            if (i > 0) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // KPI 1: Completion with circular ring
        var kpi1Inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _kpiRingHost.Width = 46;
        _kpiRingHost.Height = 46;
        _kpiRingHost.Margin = new Thickness(0, 0, 12, 0);
        kpi1Inner.Children.Add(_kpiRingHost);

        var kpi1Labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        kpi1Labels.Children.Add(KpiEyebrow("COMPLETION"));
        _kpiCompletedText.FontSize = 17;
        _kpiCompletedText.FontWeight = FontWeights.SemiBold;
        _kpiCompletedText.FontFamily = StudioTheme.MonoFont;
        _kpiCompletedText.Foreground = StudioTheme.TextPrimary;
        _kpiCompletedText.Margin = new Thickness(0, 3, 0, 0);
        kpi1Labels.Children.Add(_kpiCompletedText);
        kpi1Inner.Children.Add(kpi1Labels);

        var kpi1 = KpiCard(kpi1Inner);
        Grid.SetColumn(kpi1, 0);
        kpiGrid.Children.Add(kpi1);

        // KPI 2: Practice Time
        var kpi2 = KpiStatCard("PRACTICE TIME", StudioTheme.Icons.Clock, StudioTheme.TextDim, _kpiTimeText, "Across all tracks");
        Grid.SetColumn(kpi2, 2);
        kpiGrid.Children.Add(kpi2);

        // KPI 3: In Review
        var kpi3 = KpiStatCard("IN REVIEW", StudioTheme.Icons.RotateCcw, StudioTheme.Amber, _kpiReviewText, "Items flagged");
        Grid.SetColumn(kpi3, 4);
        kpiGrid.Children.Add(kpi3);

        // KPI 4: Achievements (clickable)
        var kpi4Card = KpiStatCard("ACHIEVEMENTS", StudioTheme.Icons.Award, StudioTheme.Accent, _kpiAchievementsText, "Persistent unlocks");
        var kpi4Btn = new Button
        {
            Content = kpi4Card,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Cursor = Cursors.Hand,
            ToolTip = "View achievements",
            Template = CreateCardButtonTemplate(StudioTheme.BgBase, StudioTheme.BorderSubtle, StudioTheme.AccentBorder, 12)
        };
        kpi4Card.Background = Brushes.Transparent;
        kpi4Card.BorderThickness = new Thickness(0);
        kpi4Btn.Click += (_, _) => SwitchTab("achievements");
        Grid.SetColumn(kpi4Btn, 6);
        kpiGrid.Children.Add(kpi4Btn);

        outer.Children.Add(kpiGrid);

        return new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(22, 20, 22, 20),
            Child = outer
        };
    }

    // -------------------------------------------------------------------------
    // View Tabs + Search / Filter Toolbar
    // -------------------------------------------------------------------------

    private DockPanel BuildToolbar()
    {
        var row = new DockPanel { Margin = new Thickness(0, 20, 0, 16) };

        // Left: Primary View Tabs
        var tabPanel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, title) in new[] { ("tracks", "Skill Tracks"), ("keys", "12-Key Matrix"), ("achievements", "Achievements") })
        {
            var tabId = id;
            var btn = new Button
            {
                Content = title,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) => SwitchTab(tabId);
            _tabButtons[id] = btn;
            tabPanel.Children.Add(btn);
        }

        var tabContainer = new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = tabPanel
        };
        DockPanel.SetDock(tabContainer, Dock.Left);
        row.Children.Add(tabContainer);

        // Right: Search + Status Filter + Collapse All (visible on Skill Tracks)
        _filterControls.Orientation = Orientation.Horizontal;
        _filterControls.VerticalAlignment = VerticalAlignment.Center;
        _filterControls.HorizontalAlignment = HorizontalAlignment.Right;

        // Search Box
        var searchGrid = new Grid { Width = 210 };
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = StudioTheme.Icon(StudioTheme.Icons.Search, 13, StudioTheme.TextDim, 1.9);
        searchIcon.Margin = new Thickness(10, 0, 6, 0);
        searchGrid.Children.Add(searchIcon);

        _searchPlaceholder.Text = "Filter drills or keys...";
        _searchPlaceholder.FontSize = 12;
        _searchPlaceholder.Foreground = StudioTheme.TextDim;
        _searchPlaceholder.VerticalAlignment = VerticalAlignment.Center;
        _searchPlaceholder.IsHitTestVisible = false;
        Grid.SetColumn(_searchPlaceholder, 1);
        searchGrid.Children.Add(_searchPlaceholder);

        _searchBox.Background = Brushes.Transparent;
        _searchBox.BorderThickness = new Thickness(0);
        _searchBox.Foreground = StudioTheme.TextPrimary;
        _searchBox.CaretBrush = StudioTheme.Accent;
        _searchBox.FontSize = 12;
        _searchBox.Padding = new Thickness(0, 7, 4, 7);
        _searchBox.VerticalContentAlignment = VerticalAlignment.Center;
        _searchBox.TextChanged += (_, _) =>
        {
            _search = _searchBox.Text;
            bool hasText = !string.IsNullOrEmpty(_search);
            _searchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            _searchClearBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            RenderTracks();
            RenderKeysCompact();
        };
        Grid.SetColumn(_searchBox, 1);
        searchGrid.Children.Add(_searchBox);

        _searchClearBtn.Content = StudioTheme.Icon(StudioTheme.Icons.Close, 11, StudioTheme.TextMuted, 2.0);
        _searchClearBtn.Background = Brushes.Transparent;
        _searchClearBtn.BorderThickness = new Thickness(0);
        _searchClearBtn.Width = 22;
        _searchClearBtn.Height = 22;
        _searchClearBtn.Padding = new Thickness(0);
        _searchClearBtn.Margin = new Thickness(0, 0, 4, 0);
        _searchClearBtn.Cursor = Cursors.Hand;
        _searchClearBtn.Visibility = Visibility.Collapsed;
        _searchClearBtn.Template = CreateSimpleFlatButtonTemplate(Brushes.Transparent, StudioTheme.BgHover, 6);
        _searchClearBtn.Click += (_, _) => _searchBox.Text = "";
        Grid.SetColumn(_searchClearBtn, 2);
        searchGrid.Children.Add(_searchClearBtn);

        _filterControls.Children.Add(new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 0, 8, 0),
            Child = searchGrid
        });

        // Filter segmented pills
        var filterStack = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, label) in new[] { ("all", "All"), ("todo", "Unstarted"), ("review", "Review"), ("done", "Done") })
        {
            var filterId = id;
            var btn = new Button
            {
                Content = label,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) =>
            {
                _filter = filterId;
                UpdateFilterButtonStyles();
                RenderTracks();
                RenderKeysCompact();
            };
            _filterButtons[id] = btn;
            filterStack.Children.Add(btn);
        }

        _filterControls.Children.Add(new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(3),
            Margin = new Thickness(0, 0, 8, 0),
            Child = filterStack
        });

        // Collapse / Expand all button
        _toggleCollapseBtn.Content = "Collapse all";
        _toggleCollapseBtn.Padding = new Thickness(11, 7, 11, 7);
        _toggleCollapseBtn.Margin = new Thickness(0);
        _toggleCollapseBtn.FontSize = 11.5;
        _toggleCollapseBtn.FontWeight = FontWeights.Medium;
        _toggleCollapseBtn.Foreground = StudioTheme.TextSecondary;
        _toggleCollapseBtn.Cursor = Cursors.Hand;
        _toggleCollapseBtn.Template = CreateBorderedButtonTemplate(StudioTheme.BgPanel, StudioTheme.BgHover, StudioTheme.BorderSubtle, StudioTheme.BorderStrong, 9);
        _toggleCollapseBtn.Click += (_, _) =>
        {
            var coreLessons = CoreLessons();
            bool allCollapsed = coreLessons.All(l => _collapsedTracks.Contains(l.Id));
            if (allCollapsed) _collapsedTracks.Clear();
            else foreach (var l in coreLessons) _collapsedTracks.Add(l.Id);
            UpdateCollapseButtonText();
            RenderTracks();
        };
        _filterControls.Children.Add(_toggleCollapseBtn);

        DockPanel.SetDock(_filterControls, Dock.Right);
        row.Children.Add(_filterControls);

        return row;
    }

    // -------------------------------------------------------------------------
    // TAB 1: Skill Tracks + Compact 12-Key Matrix
    // -------------------------------------------------------------------------

    private StackPanel BuildTracksView()
    {
        _viewTracks.Children.Add(_tracksGrid);

        // Compact 12-Key Pentatonic Matrix Card
        var keysCardInner = new StackPanel();

        var keysHeader = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };

        var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var progressTrack = new Border
        {
            Width = 112,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = StudioTheme.BgBase,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _keysProgressFill.Height = 6;
        _keysProgressFill.Width = 0;
        _keysProgressFill.CornerRadius = new CornerRadius(3);
        _keysProgressFill.Background = StudioTheme.Accent;
        _keysProgressFill.HorizontalAlignment = HorizontalAlignment.Left;
        progressTrack.Child = _keysProgressFill;
        headerRight.Children.Add(progressTrack);

        _keysTotalTimeText.FontSize = 12;
        _keysTotalTimeText.FontFamily = StudioTheme.MonoFont;
        _keysTotalTimeText.Foreground = StudioTheme.TextMuted;
        _keysTotalTimeText.VerticalAlignment = VerticalAlignment.Center;
        _keysTotalTimeText.Margin = new Thickness(0, 0, 14, 0);
        headerRight.Children.Add(_keysTotalTimeText);

        var matrixLink = new Button
        {
            Content = "Fretboard view →",
            Foreground = StudioTheme.Accent,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 2, 4, 2),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            Template = CreateUnderlineLinkTemplate()
        };
        matrixLink.Click += (_, _) => SwitchTab("keys");
        headerRight.Children.Add(matrixLink);

        DockPanel.SetDock(headerRight, Dock.Right);
        keysHeader.Children.Add(headerRight);

        var headerLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerLeft.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 4, 11, 4),
            Child = new TextBlock
            {
                Text = LessonCatalog.Ladder.Title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = StudioTheme.TextPrimary
            }
        });
        _keysCountBadge.FontSize = 12;
        _keysCountBadge.FontFamily = StudioTheme.MonoFont;
        _keysCountBadge.Foreground = StudioTheme.TextDim;
        _keysCountBadge.VerticalAlignment = VerticalAlignment.Center;
        _keysCountBadge.Margin = new Thickness(12, 0, 0, 0);
        headerLeft.Children.Add(_keysCountBadge);
        keysHeader.Children.Add(headerLeft);

        keysCardInner.Children.Add(new Border
        {
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = keysHeader
        });

        _keysCompactGrid.Margin = new Thickness(14, 14, 14, 14);
        keysCardInner.Children.Add(_keysCompactGrid);

        _viewTracks.Children.Add(new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Margin = new Thickness(0, 18, 0, 0),
            Child = keysCardInner
        });

        return _viewTracks;
    }

    // -------------------------------------------------------------------------
    // TAB 2: 12-Key Matrix & Interactive Vector Fretboard
    // -------------------------------------------------------------------------

    private Border BuildKeysMatrixView()
    {
        var stack = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        _selectedKeyActions.Orientation = Orientation.Horizontal;
        _selectedKeyActions.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_selectedKeyActions, Dock.Right);
        header.Children.Add(_selectedKeyActions);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = LessonCatalog.Ladder.Title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Select any fret below to inspect the root position, log practice time, or toggle completion.",
            FontSize = 12,
            Foreground = StudioTheme.TextMuted,
            Margin = new Thickness(0, 3, 0, 0)
        });
        header.Children.Add(titleStack);
        stack.Children.Add(header);

        // Fretboard wood container
        var woodBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            [
                new GradientStop((Color)ColorConverter.ConvertFromString("#171512")!, 0.0),
                new GradientStop((Color)ColorConverter.ConvertFromString("#1D1914")!, 0.5),
                new GradientStop((Color)ColorConverter.ConvertFromString("#151310")!, 1.0)
            ]
        };
        woodBrush.Freeze();

        _fretboardHost.Background = woodBrush;
        _fretboardHost.BorderBrush = StudioTheme.BorderSubtle;
        _fretboardHost.BorderThickness = new Thickness(1);
        _fretboardHost.CornerRadius = new CornerRadius(12);
        _fretboardHost.Padding = new Thickness(14, 12, 14, 10);
        _fretboardHost.Margin = new Thickness(0, 0, 0, 18);
        stack.Children.Add(_fretboardHost);

        stack.Children.Add(_keysDetailedGrid);

        _viewKeys.Background = StudioTheme.BgPanel;
        _viewKeys.BorderBrush = StudioTheme.BorderSubtle;
        _viewKeys.BorderThickness = new Thickness(1);
        _viewKeys.CornerRadius = new CornerRadius(16);
        _viewKeys.Padding = new Thickness(20);
        _viewKeys.Child = stack;
        _viewKeys.Visibility = Visibility.Collapsed;
        return _viewKeys;
    }

    // -------------------------------------------------------------------------
    // TAB 3: Achievements
    // -------------------------------------------------------------------------

    private Border BuildAchievementsView()
    {
        var stack = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };

        _achievementsBadge.FontSize = 12;
        _achievementsBadge.FontFamily = StudioTheme.MonoFont;
        _achievementsBadge.Foreground = StudioTheme.Accent;
        var badgeBorder = new Border
        {
            Background = StudioTheme.AccentMuted,
            BorderBrush = StudioTheme.AccentBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 5, 12, 5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _achievementsBadge
        };
        DockPanel.SetDock(badgeBorder, Dock.Right);
        header.Children.Add(badgeBorder);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        titleStack.Children.Add(new TextBlock
        {
            Text = "Earned Achievements",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Achievements celebrate practice and self-reported completion. Earned achievements stay unlocked when you mark a part for review.",
            FontSize = 12,
            Foreground = StudioTheme.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });
        header.Children.Add(titleStack);
        stack.Children.Add(header);

        stack.Children.Add(_achievementsGrid);

        _viewAchievements.Background = StudioTheme.BgPanel;
        _viewAchievements.BorderBrush = StudioTheme.BorderSubtle;
        _viewAchievements.BorderThickness = new Thickness(1);
        _viewAchievements.CornerRadius = new CornerRadius(16);
        _viewAchievements.Padding = new Thickness(20);
        _viewAchievements.Child = stack;
        _viewAchievements.Visibility = Visibility.Collapsed;
        return _viewAchievements;
    }

    // -------------------------------------------------------------------------
    // Persistent Footer
    // -------------------------------------------------------------------------

    private static Border BuildFooter()
    {
        var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };

        var rightHint = new TextBlock
        {
            Text = "Click ○ to toggle: Todo → Done → Review",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(rightHint, Dock.Right);
        row.Children.Add(rightHint);

        row.Children.Add(new TextBlock
        {
            Text = "Achievements celebrate practice and self-reported completion. Earned achievements stay unlocked when you mark a part for review.",
            FontSize = 11.5,
            Foreground = StudioTheme.TextDim,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 16, 0)
        });

        return new Border
        {
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 22, 0, 0),
            Child = row
        };
    }

    // -------------------------------------------------------------------------
    // Floating Live Practice Timer Bar
    // -------------------------------------------------------------------------

    private Border BuildTimerBar()
    {
        var dock = new DockPanel();

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        _timerClockText.Text = "00:00";
        _timerClockText.FontSize = 16;
        _timerClockText.FontWeight = FontWeights.SemiBold;
        _timerClockText.FontFamily = StudioTheme.MonoFont;
        _timerClockText.Foreground = StudioTheme.TextPrimary;
        right.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _timerClockText
        });

        var plus30Btn = MakeSubtleButton("+30s", null, () =>
        {
            if (_timerLessonId == null) return;
            _timerElapsed += 30;
            _timerClockText.Text = FormatClock(_timerElapsed);
        });
        plus30Btn.ToolTip = "Quick-add 30 seconds";
        plus30Btn.Margin = new Thickness(0, 0, 8, 0);
        right.Children.Add(plus30Btn);

        _timerPauseBtn.Width = 34;
        _timerPauseBtn.Height = 34;
        _timerPauseBtn.Padding = new Thickness(0);
        _timerPauseBtn.Margin = new Thickness(0, 0, 8, 0);
        _timerPauseBtn.Cursor = Cursors.Hand;
        _timerPauseBtn.ToolTip = "Pause / Resume (Space)";
        _timerPauseBtn.Foreground = StudioTheme.TextPrimary;
        _timerPauseBtn.Template = CreateBorderedButtonTemplate(StudioTheme.BgBase, StudioTheme.BgHover, StudioTheme.BorderSubtle, StudioTheme.BorderStrong, 8);
        _timerPauseBtn.Content = StudioTheme.InheritIcon(StudioTheme.Icons.Pause, 14, 2.0, filled: true);
        _timerPauseBtn.Click += (_, _) => ToggleTimerPause();
        right.Children.Add(_timerPauseBtn);

        var saveContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        saveContent.Children.Add(StudioTheme.Icon(StudioTheme.Icons.Check, 14, StudioTheme.BgBase, 2.4));
        saveContent.Children.Add(new TextBlock { Text = "Save", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        var saveBtn = new Button
        {
            Content = saveContent,
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.BgBase,
            Cursor = Cursors.Hand,
            Template = CreateSolidAccentButtonTemplate()
        };
        saveBtn.Click += (_, _) => SaveAndStopTimer();
        right.Children.Add(saveBtn);

        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) };
        left.Children.Add(new Ellipse
        {
            Width = 9,
            Height = 9,
            Fill = StudioTheme.Accent,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock
        {
            Text = "PRACTICING NOW",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.Accent
        });
        _timerDrillName.FontSize = 13.5;
        _timerDrillName.FontWeight = FontWeights.Medium;
        _timerDrillName.Foreground = StudioTheme.TextPrimary;
        _timerDrillName.TextTrimming = TextTrimming.CharacterEllipsis;
        _timerDrillName.MaxWidth = 280;
        labels.Children.Add(_timerDrillName);
        left.Children.Add(labels);
        dock.Children.Add(left);

        return new Border
        {
            Background = StudioTheme.Hex("#F212161E"),
            BorderBrush = StudioTheme.AccentBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 12, 16, 12),
            MinWidth = 520,
            MaxWidth = 740,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 14),
            Visibility = Visibility.Collapsed,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Opacity = 0.65, Color = Colors.Black },
            Child = dock
        };
    }

    // -------------------------------------------------------------------------
    // Modals: Rename Local Profile & Reset Confirmation
    // -------------------------------------------------------------------------

    private Grid BuildRenameModal()
    {
        var backdrop = new Grid
        {
            Background = StudioTheme.Hex("#A6000000"),
            Visibility = Visibility.Collapsed
        };
        backdrop.MouseDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, backdrop)) backdrop.Visibility = Visibility.Collapsed; };

        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var closeBtn = MakeIconCloseButton(() => backdrop.Visibility = Visibility.Collapsed);
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        header.Children.Add(new TextBlock
        {
            Text = "Rename Local Profile",
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        _renameInput.MaxLength = 32;
        _renameInput.Background = StudioTheme.BgBase;
        _renameInput.Foreground = StudioTheme.TextPrimary;
        _renameInput.CaretBrush = StudioTheme.Accent;
        _renameInput.BorderBrush = StudioTheme.BorderStrong;
        _renameInput.BorderThickness = new Thickness(1);
        _renameInput.Padding = new Thickness(10, 8, 10, 8);
        _renameInput.FontSize = 13;
        _renameInput.Margin = new Thickness(0, 0, 0, 16);
        _renameInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitRename(); e.Handled = true; }
            else if (e.Key == Key.Escape) { backdrop.Visibility = Visibility.Collapsed; e.Handled = true; }
        };
        stack.Children.Add(_renameInput);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelBtn = MakeSubtleButton("Cancel", null, () => backdrop.Visibility = Visibility.Collapsed);
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(cancelBtn);

        var saveBtn = new Button
        {
            Content = "Save name",
            Padding = new Thickness(14, 7, 14, 7),
            Margin = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.BgBase,
            Cursor = Cursors.Hand,
            Template = CreateSolidAccentButtonTemplate()
        };
        saveBtn.Click += (_, _) => CommitRename();
        buttons.Children.Add(saveBtn);
        stack.Children.Add(buttons);

        backdrop.Children.Add(new Border
        {
            Width = 370,
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 10, Opacity = 0.65, Color = Colors.Black },
            Child = stack
        });

        return backdrop;
    }

    private Grid BuildResetModal()
    {
        var backdrop = new Grid
        {
            Background = StudioTheme.Hex("#A6000000"),
            Visibility = Visibility.Collapsed
        };
        backdrop.MouseDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, backdrop)) backdrop.Visibility = Visibility.Collapsed; };

        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var closeBtn = MakeIconCloseButton(() => backdrop.Visibility = Visibility.Collapsed);
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);
        header.Children.Add(new TextBlock
        {
            Text = "Reset Practice Progress?",
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        stack.Children.Add(new TextBlock
        {
            Text = "This clears all completed parts, review flags, logged practice durations, and unlocked achievements stored on this computer.",
            FontSize = 12.5,
            Foreground = StudioTheme.TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelBtn = MakeSubtleButton("Cancel", null, () => backdrop.Visibility = Visibility.Collapsed);
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(cancelBtn);

        var confirmBtn = new Button
        {
            Content = "Reset to 0s",
            Padding = new Thickness(14, 7, 14, 7),
            Margin = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.Rose,
            Cursor = Cursors.Hand,
            Template = CreateBorderedButtonTemplate(StudioTheme.RoseBg, StudioTheme.Hex("#30FB7185"), StudioTheme.RoseBorder, StudioTheme.Rose, 8)
        };
        confirmBtn.Click += (_, _) =>
        {
            backdrop.Visibility = Visibility.Collapsed;
            ResetAllProgress();
        };
        buttons.Children.Add(confirmBtn);
        stack.Children.Add(buttons);

        backdrop.Children.Add(new Border
        {
            Width = 390,
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 10, Opacity = 0.65, Color = Colors.Black },
            Child = stack
        });

        return backdrop;
    }

    // -------------------------------------------------------------------------
    // Dynamic Rendering
    // -------------------------------------------------------------------------

    private void RenderWarning()
    {
        _heroWarningHost.Children.Clear();
        var warning = _getWarning();
        if (string.IsNullOrWhiteSpace(warning)) return;
        _heroWarningHost.Children.Add(new TextBlock
        {
            Text = warning,
            FontSize = 11.5,
            Foreground = StudioTheme.Amber,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
    }

    private void RenderKPIs()
    {
        var allParts = AllParts().ToList();
        int total = allParts.Count;
        int done = allParts.Count(p => _store.StatusOf(p.Lesson.Id, p.Part.Id) == LessonPartStatus.Done);
        int review = allParts.Count(p => _store.StatusOf(p.Lesson.Id, p.Part.Id) == LessonPartStatus.Review);
        double totalSec = _store.TotalSeconds;
        int pct = total > 0 ? (int)Math.Round(done * 100.0 / total) : 0;

        _profileNameText.Text = string.IsNullOrWhiteSpace(_store.Name) ? "Guitarist" : _store.Name;
        _kpiCompletedText.Text = $"{done} / {total}";
        _kpiTimeText.Text = FormatDuration(totalSec);
        _kpiReviewText.Text = review.ToString();
        _kpiAchievementsText.Text = $"{_store.Unlocked.Count} / {_store.Achievements.Length}";

        RenderCompletionRing(pct);

        if (done == 0 && totalSec < 1)
        {
            _heroSubtitle.Text = "Ready to begin — click any circle to mark progress, or hit ▶ to time a drill.";
        }
        else
        {
            _heroSubtitle.Text = $"{done} completed · {review} flagged for review · {FormatDuration(totalSec)} logged locally.";
        }

        var next = NextSuggestedPart();
        if (next != null)
        {
            var status = _store.StatusOf(next.Value.Lesson.Id, next.Value.Part.Id);
            _continueBtnLabel.Text = status == LessonPartStatus.Review
                ? $"Review: {next.Value.Part.Title}"
                : $"Practice: {next.Value.Part.Title}";
        }
        else
        {
            _continueBtnLabel.Text = "Practice next drill";
        }
    }

    private void RenderCompletionRing(int pct)
    {
        _kpiRingHost.Children.Clear();
        const double size = 46;
        const double stroke = 3.4;
        const double r = (size - stroke) / 2.0 - 1.5;
        const double cx = size / 2.0;
        const double cy = size / 2.0;

        var canvas = new Canvas { Width = size, Height = size };

        var track = new Ellipse
        {
            Width = r * 2,
            Height = r * 2,
            Stroke = StudioTheme.Hex("#23282D"),
            StrokeThickness = stroke
        };
        Canvas.SetLeft(track, cx - r);
        Canvas.SetTop(track, cy - r);
        canvas.Children.Add(track);

        if (pct >= 100)
        {
            var full = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Stroke = StudioTheme.Accent,
                StrokeThickness = stroke
            };
            Canvas.SetLeft(full, cx - r);
            Canvas.SetTop(full, cy - r);
            canvas.Children.Add(full);
        }
        else if (pct > 0)
        {
            double angleRad = (pct / 100.0) * 2.0 * Math.PI;
            double startX = cx;
            double startY = cy - r;
            double endX = cx + r * Math.Sin(angleRad);
            double endY = cy - r * Math.Cos(angleRad);

            var figure = new PathFigure { StartPoint = new Point(startX, startY), IsClosed = false };
            figure.Segments.Add(new ArcSegment
            {
                Point = new Point(endX, endY),
                Size = new Size(r, r),
                IsLargeArc = pct > 50,
                SweepDirection = SweepDirection.Clockwise
            });
            var geom = new PathGeometry();
            geom.Figures.Add(figure);

            canvas.Children.Add(new Path
            {
                Data = geom,
                Stroke = StudioTheme.Accent,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
        }

        _kpiRingHost.Children.Add(canvas);

        _kpiPctText.Text = $"{pct}%";
        _kpiPctText.FontSize = 10.5;
        _kpiPctText.FontWeight = FontWeights.SemiBold;
        _kpiPctText.FontFamily = StudioTheme.MonoFont;
        _kpiPctText.Foreground = StudioTheme.TextPrimary;
        _kpiPctText.HorizontalAlignment = HorizontalAlignment.Center;
        _kpiPctText.VerticalAlignment = VerticalAlignment.Center;
        _kpiRingHost.Children.Add(_kpiPctText);
    }

    private void RenderTracks()
    {
        _tracksGrid.Children.Clear();
        _tracksGrid.RowDefinitions.Clear();
        _tracksGrid.ColumnDefinitions.Clear();

        var visibleLessons = new List<(GuitarLesson Lesson, List<LessonPart> Parts)>();
        bool hasFilter = !string.IsNullOrWhiteSpace(_search) || _filter != "all";

        foreach (var lesson in CoreLessons())
        {
            var matched = lesson.Parts
                .Where(part => MatchesFilter(lesson.Id, part.Id, $"{lesson.Title} {lesson.Level} {part.Title}"))
                .ToList();
            if (matched.Count == 0 && hasFilter) continue;
            visibleLessons.Add((lesson, matched.Count > 0 ? matched : [.. lesson.Parts]));
        }

        if (visibleLessons.Count == 0)
        {
            _tracksGrid.Children.Add(new Border
            {
                Background = StudioTheme.BgPanel,
                BorderBrush = StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(24),
                Child = new TextBlock
                {
                    Text = "No track drills match your current filter.",
                    FontSize = 13,
                    Foreground = StudioTheme.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
            return;
        }

        // 2 balanced columns for the 4 core lessons
        _tracksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _tracksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _tracksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (visibleLessons.Count + 1) / 2;
        for (int r = 0; r < rows; r++)
        {
            if (r > 0) _tracksGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            _tracksGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int idx = 0; idx < visibleLessons.Count; idx++)
        {
            var (lesson, parts) = visibleLessons[idx];
            var card = BuildTrackCard(lesson, parts);
            int col = (idx % 2) * 2;
            int row = (idx / 2) * 2;
            Grid.SetColumn(card, col);
            Grid.SetRow(card, row);
            _tracksGrid.Children.Add(card);
        }
    }

    private Border BuildTrackCard(GuitarLesson lesson, List<LessonPart> visibleParts)
    {
        int done = lesson.Parts.Count(p => _store.StatusOf(lesson.Id, p.Id) == LessonPartStatus.Done);
        int total = lesson.Parts.Length;
        double pct = total > 0 ? (double)done / total : 0;
        double trackSec = lesson.Parts.Sum(p => _store.PracticeSeconds.GetValueOrDefault(LearnStore.Key(lesson.Id, p.Id)));
        bool collapsed = _collapsedTracks.Contains(lesson.Id);

        var cardStack = new StackPanel();

        // Clickable card header (collapse/expand)
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftStack = new StackPanel();
        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        metaRow.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 2, 8, 2),
            Child = new TextBlock
            {
                Text = lesson.Level.ToUpperInvariant(),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = StudioTheme.TextMuted
            }
        });
        metaRow.Children.Add(new TextBlock
        {
            Text = $"{done}/{total}",
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        });
        leftStack.Children.Add(metaRow);

        leftStack.Children.Add(new TextBlock
        {
            Text = lesson.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 7, 10, 0)
        });

        // Progress bar
        var barGrid = new Grid { Height = 5, Margin = new Thickness(0, 9, 10, 0) };
        barGrid.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = StudioTheme.BgBase });
        if (pct > 0)
        {
            var fillGrid = new Grid();
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pct, GridUnitType.Star) });
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - pct), GridUnitType.Star) });
            var fillBar = new Border { CornerRadius = new CornerRadius(3), Background = StudioTheme.Accent };
            fillGrid.Children.Add(fillBar);
            barGrid.Children.Add(fillGrid);
        }
        leftStack.Children.Add(barGrid);
        headerGrid.Children.Add(leftStack);

        var rightStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Stretch };
        var rightTop = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        var openLessonLink = new Button
        {
            Content = "Open",
            FontSize = 11,
            Foreground = StudioTheme.TextMuted,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            ToolTip = $"Open {lesson.Title} lesson",
            Template = CreateUnderlineLinkTemplate()
        };
        openLessonLink.Click += (_, e) =>
        {
            e.Handled = true;
            OpenLessonRequested?.Invoke(lesson, null);
        };
        rightTop.Children.Add(openLessonLink);

        rightTop.Children.Add(new TextBlock
        {
            Text = FormatDuration(trackSec),
            FontSize = 12,
            FontFamily = StudioTheme.MonoFont,
            Foreground = trackSec > 0 ? StudioTheme.Accent : StudioTheme.TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        });
        rightStack.Children.Add(rightTop);

        var chevron = StudioTheme.Icon(collapsed ? StudioTheme.Icons.ChevronRight : StudioTheme.Icons.ChevronDown, 15, StudioTheme.TextDim, 1.9);
        chevron.HorizontalAlignment = HorizontalAlignment.Right;
        chevron.Margin = new Thickness(0, 12, 0, 0);
        rightStack.Children.Add(chevron);

        Grid.SetColumn(rightStack, 1);
        headerGrid.Children.Add(rightStack);

        var headerBorder = new Border
        {
            Padding = new Thickness(16, 14, 16, 14),
            Background = Brushes.Transparent,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = collapsed ? new Thickness(0) : new Thickness(0, 0, 0, 1),
            Cursor = Cursors.Hand,
            Child = headerGrid
        };
        headerBorder.MouseEnter += (_, _) => headerBorder.Background = StudioTheme.Hex("#14FFFFFF");
        headerBorder.MouseLeave += (_, _) => headerBorder.Background = Brushes.Transparent;
        headerBorder.MouseLeftButtonUp += (_, _) =>
        {
            if (!_collapsedTracks.Add(lesson.Id)) _collapsedTracks.Remove(lesson.Id);
            UpdateCollapseButtonText();
            RenderTracks();
        };
        cardStack.Children.Add(headerBorder);

        if (!collapsed)
        {
            for (int i = 0; i < visibleParts.Count; i++)
            {
                var part = visibleParts[i];
                var row = BuildDrillRow(lesson, part, isLast: i == visibleParts.Count - 1);
                cardStack.Children.Add(row);
            }
        }

        return new Border
        {
            Background = StudioTheme.BgPanel,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            VerticalAlignment = VerticalAlignment.Top,
            ClipToBounds = true,
            Child = cardStack
        };
    }

    private Border BuildDrillRow(GuitarLesson lesson, LessonPart part, bool isLast)
    {
        var status = _store.StatusOf(lesson.Id, part.Id);
        double sec = _store.PracticeSeconds.GetValueOrDefault(LearnStore.Key(lesson.Id, part.Id));
        bool isActiveTimer = _timerLessonId == lesson.Id && _timerPartId == part.Id;

        var rowGrid = new Grid();
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Left: Status circle + label (click cycles Todo -> Done -> Review)
        var leftContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftContent.Children.Add(BuildStatusBadge(status));

        var titleText = new TextBlock
        {
            Text = part.Title,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(11, 0, 8, 0),
            Foreground = status == LessonPartStatus.Done
                ? StudioTheme.TextMuted
                : status == LessonPartStatus.Review
                    ? StudioTheme.Amber
                    : StudioTheme.TextPrimary
        };
        if (status == LessonPartStatus.Done) titleText.TextDecorations = TextDecorations.Strikethrough;
        leftContent.Children.Add(titleText);

        var toggleBtn = new Button
        {
            Content = leftContent,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2, 0, 2),
            Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand,
            ToolTip = "Click to toggle: Todo → Done → Review",
            Template = CreateSimpleFlatButtonTemplate(Brushes.Transparent, Brushes.Transparent, 0)
        };
        toggleBtn.Click += (_, _) => CyclePartStatus(lesson.Id, part.Id);
        rowGrid.Children.Add(toggleBtn);

        // Right: Duration + Play timer button
        var rightStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        rightStack.Children.Add(new TextBlock
        {
            Text = FormatDuration(sec),
            FontSize = 11.5,
            FontFamily = StudioTheme.MonoFont,
            Foreground = sec > 0 ? StudioTheme.Accent : StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        });

        var playBtn = new Button
        {
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = $"Start practice timer for {part.Title}",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Play, 11, 2.0, filled: true),
            Template = CreatePlayChipTemplate(28, 7)
        };
        playBtn.Click += (_, _) => StartPracticeTimer(lesson.Id, part.Id, part.Title);
        rightStack.Children.Add(playBtn);

        Grid.SetColumn(rightStack, 1);
        rowGrid.Children.Add(rightStack);

        var baseBg = isActiveTimer ? StudioTheme.Hex("#1AC8E84E") : Brushes.Transparent;
        var rowBorder = new Border
        {
            Background = baseBg,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = isLast ? new Thickness(0) : new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 10, 14, 10),
            Child = rowGrid
        };
        rowBorder.MouseEnter += (_, _) => rowBorder.Background = isActiveTimer ? StudioTheme.Hex("#24C8E84E") : StudioTheme.Hex("#0DFFFFFF");
        rowBorder.MouseLeave += (_, _) => rowBorder.Background = baseBg;

        return rowBorder;
    }

    private void RenderKeysCompact()
    {
        var ladder = LessonCatalog.Ladder;
        int done = ladder.Parts.Count(p => _store.StatusOf(ladder.Id, p.Id) == LessonPartStatus.Done);
        double totalSec = ladder.Parts.Sum(p => _store.PracticeSeconds.GetValueOrDefault(LearnStore.Key(ladder.Id, p.Id)));

        _keysCountBadge.Text = $"{done} / {ladder.Parts.Length} done";
        _keysProgressFill.Width = 112.0 * done / Math.Max(1, ladder.Parts.Length);
        _keysTotalTimeText.Text = FormatDuration(totalSec);

        _keysCompactGrid.Children.Clear();
        _keysCompactGrid.RowDefinitions.Clear();
        _keysCompactGrid.ColumnDefinitions.Clear();

        var filtered = new List<int>();
        for (int fret = 1; fret <= 12; fret++)
        {
            string partId = "fret-" + fret;
            string searchBlob = $"Fret {fret} F{fret} {KeyFullNames[fret - 1]} {KeyShortNames[fret - 1]}";
            if (MatchesFilter(ladder.Id, partId, searchBlob)) filtered.Add(fret);
        }

        if (filtered.Count == 0)
        {
            _keysCompactGrid.Children.Add(new TextBlock
            {
                Text = "No keys match your current filter.",
                FontSize = 12,
                Foreground = StudioTheme.TextDim,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 18, 0, 18)
            });
            return;
        }

        const int cols = 6;
        for (int c = 0; c < cols; c++)
        {
            if (c > 0) _keysCompactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            _keysCompactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        int rows = (filtered.Count + cols - 1) / cols;
        for (int r = 0; r < rows; r++)
        {
            if (r > 0) _keysCompactGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _keysCompactGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < filtered.Count; i++)
        {
            int fret = filtered[i];
            var tile = BuildCompactKeyTile(fret);
            Grid.SetColumn(tile, (i % cols) * 2);
            Grid.SetRow(tile, (i / cols) * 2);
            _keysCompactGrid.Children.Add(tile);
        }
    }

    private Border BuildCompactKeyTile(int fret)
    {
        var ladder = LessonCatalog.Ladder;
        string partId = "fret-" + fret;
        var status = _store.StatusOf(ladder.Id, partId);
        double sec = _store.PracticeSeconds.GetValueOrDefault(LearnStore.Key(ladder.Id, partId));
        string shortName = KeyShortNames[fret - 1];
        string fullName = KeyFullNames[fret - 1];

        var bg = status == LessonPartStatus.Done
            ? StudioTheme.Hex("#1EC8E84E")
            : status == LessonPartStatus.Review
                ? StudioTheme.AmberBg
                : StudioTheme.BgBase;
        var border = status == LessonPartStatus.Done
            ? StudioTheme.AccentBorder
            : status == LessonPartStatus.Review
                ? StudioTheme.AmberBorder
                : StudioTheme.BorderSubtle;

        var stack = new StackPanel();

        // Top row: F{fret} + status toggle circle
        var topRow = new DockPanel();
        var toggleBtn = new Button
        {
            Content = BuildStatusBadge(status),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "Click to toggle: Todo → Done → Review",
            Template = CreateSimpleFlatButtonTemplate(Brushes.Transparent, Brushes.Transparent, 10)
        };
        toggleBtn.Click += (_, _) => CyclePartStatus(ladder.Id, partId);
        DockPanel.SetDock(toggleBtn, Dock.Right);
        topRow.Children.Add(toggleBtn);

        topRow.Children.Add(new TextBlock
        {
            Text = $"F{fret}",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            FontFamily = StudioTheme.MonoFont,
            Foreground = status == LessonPartStatus.Done
                ? StudioTheme.Accent
                : status == LessonPartStatus.Review
                    ? StudioTheme.Amber
                    : StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(topRow);

        // Middle: Key short + full name
        stack.Children.Add(new TextBlock
        {
            Text = shortName,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextPrimary,
            Margin = new Thickness(0, 7, 0, 0)
        });
        stack.Children.Add(new TextBlock
        {
            Text = fullName,
            FontSize = 10.5,
            Foreground = StudioTheme.TextDim,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        });

        // Bottom: duration + play button
        var bottomDock = new DockPanel();
        var playBtn = new Button
        {
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = $"Practice {fullName}",
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Play, 10, 2.0, filled: true),
            Template = CreatePlayChipTemplate(22, 5)
        };
        playBtn.Click += (_, _) => StartPracticeTimer(ladder.Id, partId, $"Fret {fret} · {fullName}");
        DockPanel.SetDock(playBtn, Dock.Right);
        bottomDock.Children.Add(playBtn);

        bottomDock.Children.Add(new TextBlock
        {
            Text = FormatDuration(sec),
            FontSize = 11,
            FontFamily = StudioTheme.MonoFont,
            Foreground = sec > 0 ? StudioTheme.Accent : StudioTheme.TextDim,
            VerticalAlignment = VerticalAlignment.Center
        });

        stack.Children.Add(new Border
        {
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, 6, 0, 0),
            Child = bottomDock
        });

        return new Border
        {
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(11, 10, 11, 9),
            Child = stack
        };
    }

    // -------------------------------------------------------------------------
    // TAB 2 Dynamic Render: Interactive Fretboard + Detailed 12-Key Grid
    // -------------------------------------------------------------------------

    private void RenderKeysMatrixTab()
    {
        var ladder = LessonCatalog.Ladder;
        string partId = "fret-" + _selectedFret;
        var status = _store.StatusOf(ladder.Id, partId);
        string fullName = KeyFullNames[_selectedFret - 1];

        // Selected key action bar
        _selectedKeyActions.Children.Clear();

        var pillText = new StackPanel { Orientation = Orientation.Horizontal };
        pillText.Children.Add(new TextBlock
        {
            Text = $"Fret {_selectedFret} · ",
            FontSize = 12,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextMuted
        });
        pillText.Children.Add(new TextBlock
        {
            Text = fullName,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            FontFamily = StudioTheme.MonoFont,
            Foreground = StudioTheme.TextPrimary
        });
        _selectedKeyActions.Children.Add(new Border
        {
            Background = StudioTheme.BgBase,
            BorderBrush = StudioTheme.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = pillText
        });

        string statusActionLabel = status switch
        {
            LessonPartStatus.Done => "Mark for Review",
            LessonPartStatus.Review => "Reset to Todo",
            _ => "Mark Done"
        };
        var statusBtn = MakeSubtleButton(statusActionLabel, null, () => CyclePartStatus(ladder.Id, partId));
        statusBtn.Margin = new Thickness(0, 0, 8, 0);
        _selectedKeyActions.Children.Add(statusBtn);

        var openTabBtn = MakeSubtleButton("Open tab", StudioTheme.Icons.BookOpen, () => OpenLessonRequested?.Invoke(ladder, partId));
        openTabBtn.Margin = new Thickness(0, 0, 8, 0);
        openTabBtn.ToolTip = $"Open {fullName} scale tablature in Learn";
        _selectedKeyActions.Children.Add(openTabBtn);

        var practiceContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        practiceContent.Children.Add(StudioTheme.Icon(StudioTheme.Icons.Play, 12, StudioTheme.BgBase, 2.0, filled: true));
        practiceContent.Children.Add(new TextBlock { Text = "Practice", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        var practiceBtn = new Button
        {
            Content = practiceContent,
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.BgBase,
            Cursor = Cursors.Hand,
            Template = CreateSolidAccentButtonTemplate()
        };
        practiceBtn.Click += (_, _) => StartPracticeTimer(ladder.Id, partId, $"Fret {_selectedFret} · {fullName}");
        _selectedKeyActions.Children.Add(practiceBtn);

        // Render interactive vector fretboard
        _fretboardHost.Child = BuildFretboardVisual();

        // Detailed 12-key grid (4 columns x 3 rows)
        _keysDetailedGrid.Children.Clear();
        _keysDetailedGrid.RowDefinitions.Clear();
        _keysDetailedGrid.ColumnDefinitions.Clear();

        const int cols = 4;
        for (int c = 0; c < cols; c++)
        {
            if (c > 0) _keysDetailedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            _keysDetailedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        for (int r = 0; r < 3; r++)
        {
            if (r > 0) _keysDetailedGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            _keysDetailedGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int fret = 1; fret <= 12; fret++)
        {
            int capturedFret = fret;
            string pId = "fret-" + fret;
            var st = _store.StatusOf(ladder.Id, pId);
            double sec = _store.PracticeSeconds.GetValueOrDefault(LearnStore.Key(ladder.Id, pId));
            bool isSelected = fret == _selectedFret;

            var cardBg = isSelected
                ? StudioTheme.Hex("#28C8E84E")
                : st == LessonPartStatus.Done
                    ? StudioTheme.Hex("#17C8E84E")
                    : st == LessonPartStatus.Review
                        ? StudioTheme.AmberBg
                        : StudioTheme.BgBase;
            var cardBorder = isSelected
                ? StudioTheme.Accent
                : st == LessonPartStatus.Done
                    ? StudioTheme.AccentBorder
                    : st == LessonPartStatus.Review
                        ? StudioTheme.AmberBorder
                        : StudioTheme.BorderSubtle;

            var inner = new StackPanel();
            var top = new DockPanel();
            var durText = new TextBlock
            {
                Text = FormatDuration(sec),
                FontSize = 11,
                FontFamily = StudioTheme.MonoFont,
                Foreground = sec > 0 ? StudioTheme.Accent : StudioTheme.TextDim
            };
            DockPanel.SetDock(durText, Dock.Right);
            top.Children.Add(durText);
            top.Children.Add(new TextBlock
            {
                Text = $"Fret {fret}",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = StudioTheme.MonoFont,
                Foreground = (isSelected || st == LessonPartStatus.Done) ? StudioTheme.Accent : StudioTheme.TextDim
            });
            inner.Children.Add(top);

            inner.Children.Add(new TextBlock
            {
                Text = KeyFullNames[fret - 1],
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = StudioTheme.TextPrimary,
                Margin = new Thickness(0, 5, 0, 0)
            });

            inner.Children.Add(new TextBlock
            {
                Text = st switch
                {
                    LessonPartStatus.Done => "Completed",
                    LessonPartStatus.Review => "Marked for review",
                    _ => "Not started"
                },
                FontSize = 11,
                Foreground = st switch
                {
                    LessonPartStatus.Done => StudioTheme.Emerald,
                    LessonPartStatus.Review => StudioTheme.Amber,
                    _ => StudioTheme.TextDim
                },
                Margin = new Thickness(0, 3, 0, 0)
            });

            var cardBtn = new Button
            {
                Content = inner,
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Cursor = Cursors.Hand,
                Template = CreateCardButtonTemplate(cardBg, cardBorder, isSelected ? StudioTheme.Accent : StudioTheme.BorderStrong, 12)
            };
            cardBtn.Click += (_, _) =>
            {
                _selectedFret = capturedFret;
                RenderKeysMatrixTab();
            };

            int idx = fret - 1;
            Grid.SetColumn(cardBtn, (idx % cols) * 2);
            Grid.SetRow(cardBtn, (idx / cols) * 2);
            _keysDetailedGrid.Children.Add(cardBtn);
        }
    }

    private Viewbox BuildFretboardVisual()
    {
        const double width = 780;
        const double height = 158;
        const double padX = 28;
        const double fretW = (width - padX * 2) / 12.0;

        var canvas = new Canvas { Width = width, Height = height };
        var ladder = LessonCatalog.Ladder;

        // Nut bar
        var nut = new Rectangle
        {
            Width = 6,
            Height = 104,
            RadiusX = 2,
            RadiusY = 2,
            Fill = StudioTheme.Hex("#D1D5DB")
        };
        Canvas.SetLeft(nut, padX - 6);
        Canvas.SetTop(nut, 22);
        canvas.Children.Add(nut);

        // Fret highlight lanes + inlay dots + fret wires + top status pips + bottom numbers
        for (int f = 1; f <= 12; f++)
        {
            int capturedFret = f;
            double x = padX + (f - 1) * fretW;
            var status = _store.StatusOf(ladder.Id, "fret-" + f);
            bool isSelected = f == _selectedFret;

            // Top status pip
            var pip = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = status == LessonPartStatus.Done
                    ? StudioTheme.Accent
                    : status == LessonPartStatus.Review
                        ? StudioTheme.Amber
                        : StudioTheme.Hex("#2F353C")
            };
            Canvas.SetLeft(pip, x + fretW / 2 - 4);
            Canvas.SetTop(pip, 7);
            canvas.Children.Add(pip);

            // Inlay dots (under strings)
            if (InlayFrets.Contains(f))
            {
                double cx = x + fretW / 2;
                if (f == 12)
                {
                    AddInlayDot(canvas, cx, 54, 4.5);
                    AddInlayDot(canvas, cx, 94, 4.5);
                }
                else
                {
                    AddInlayDot(canvas, cx, 74, 5.0);
                }
            }

            // Fret wire
            canvas.Children.Add(new Line
            {
                X1 = x + fretW,
                Y1 = 22,
                X2 = x + fretW,
                Y2 = 126,
                Stroke = StudioTheme.Hex("#6B7280"),
                StrokeThickness = 2
            });

            // Fret number label
            var label = new TextBlock
            {
                Text = f.ToString(),
                Width = fretW,
                TextAlignment = TextAlignment.Center,
                FontFamily = StudioTheme.MonoFont,
                FontSize = 11,
                FontWeight = isSelected ? FontWeights.Bold : FontWeights.Medium,
                Foreground = isSelected
                    ? StudioTheme.Accent
                    : status == LessonPartStatus.Done
                        ? StudioTheme.Hex("#A8BD38")
                        : StudioTheme.TextDim
            };
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, 134);
            canvas.Children.Add(label);
        }

        // 6 guitar strings (high e top -> low E bottom)
        double[] gauges = [1.1, 1.4, 1.8, 2.2, 2.6, 3.1];
        var stringBrush = StudioTheme.Hex("#B39CA3AF");
        for (int s = 0; s < 6; s++)
        {
            double y = 30 + s * 17.5;
            canvas.Children.Add(new Line
            {
                X1 = padX - 6,
                Y1 = y,
                X2 = width - padX,
                Y2 = y,
                Stroke = stringBrush,
                StrokeThickness = gauges[s]
            });
        }

        // Clickable fret lanes (above strings so whole fret space is easy to click)
        for (int f = 1; f <= 12; f++)
        {
            int capturedFret = f;
            double x = padX + (f - 1) * fretW;
            var status = _store.StatusOf(ladder.Id, "fret-" + f);
            bool isSelected = f == _selectedFret;

            var laneFill = isSelected
                ? StudioTheme.Hex("#2EC8E84E")
                : status == LessonPartStatus.Done
                    ? StudioTheme.Hex("#14C8E84E")
                    : status == LessonPartStatus.Review
                        ? StudioTheme.Hex("#1AF59E0B")
                        : Brushes.Transparent;

            var lane = new Rectangle
            {
                Width = fretW,
                Height = 104,
                Fill = laneFill,
                Cursor = Cursors.Hand,
                ToolTip = $"Fret {f} · {KeyFullNames[f - 1]}"
            };
            lane.MouseLeftButtonUp += (_, _) =>
            {
                _selectedFret = capturedFret;
                RenderKeysMatrixTab();
            };
            Canvas.SetLeft(lane, x);
            Canvas.SetTop(lane, 22);
            canvas.Children.Add(lane);
        }

        // Root note badge on low E string (bottom string)
        double rx = padX + (_selectedFret - 1) * fretW + fretW / 2.0;
        double ry = 30 + 5 * 17.5;
        const double badgeR = 11.5;

        var rootCircle = new Ellipse
        {
            Width = badgeR * 2,
            Height = badgeR * 2,
            Fill = StudioTheme.Accent,
            Stroke = StudioTheme.BgBase,
            StrokeThickness = 2,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(rootCircle, rx - badgeR);
        Canvas.SetTop(rootCircle, ry - badgeR);
        canvas.Children.Add(rootCircle);

        var rootText = new TextBlock
        {
            Text = KeyRootNames[_selectedFret - 1],
            Width = badgeR * 2,
            Height = badgeR * 2,
            TextAlignment = TextAlignment.Center,
            Padding = new Thickness(0, 4, 0, 0),
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.BgBase,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(rootText, rx - badgeR);
        Canvas.SetTop(rootText, ry - badgeR);
        canvas.Children.Add(rootText);

        return new Viewbox
        {
            Child = canvas,
            Stretch = Stretch.Uniform,
            MaxHeight = 230
        };
    }

    private static void AddInlayDot(Canvas canvas, double cx, double cy, double r)
    {
        var dot = new Ellipse { Width = r * 2, Height = r * 2, Fill = StudioTheme.Hex("#3A3F46") };
        Canvas.SetLeft(dot, cx - r);
        Canvas.SetTop(dot, cy - r);
        canvas.Children.Add(dot);
    }

    // -------------------------------------------------------------------------
    // TAB 3 Dynamic Render: Achievements Grid
    // -------------------------------------------------------------------------

    private void RenderAchievementsTab()
    {
        var list = _store.Achievements;
        _achievementsBadge.Text = $"{_store.Unlocked.Count} / {list.Length} unlocked";

        _achievementsGrid.Children.Clear();
        _achievementsGrid.RowDefinitions.Clear();
        _achievementsGrid.ColumnDefinitions.Clear();

        const int cols = 3;
        for (int c = 0; c < cols; c++)
        {
            if (c > 0) _achievementsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            _achievementsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        int rows = (list.Length + cols - 1) / cols;
        for (int r = 0; r < rows; r++)
        {
            if (r > 0) _achievementsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
            _achievementsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < list.Length; i++)
        {
            var ach = list[i];
            bool unlocked = _store.Unlocked.TryGetValue(ach.Id, out var unlockedAt);
            double ratio = ach.Target > 0 ? Math.Clamp(ach.Current / ach.Target, 0, 1) : 0;
            if (unlocked) ratio = 1;

            var cardGrid = new Grid();
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconPath = AchievementIcon(ach.Id);
            var iconBox = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = unlocked ? StudioTheme.Accent : StudioTheme.BgPanel,
                BorderBrush = unlocked ? StudioTheme.Accent : StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 12, 0),
                Child = StudioTheme.Icon(iconPath, 19, unlocked ? StudioTheme.BgBase : StudioTheme.TextDim, 1.9)
            };
            cardGrid.Children.Add(iconBox);

            var textStack = new StackPanel();
            var titleRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = ach.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = unlocked ? StudioTheme.TextPrimary : StudioTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (unlocked)
            {
                titleRow.Children.Add(new Border
                {
                    Background = StudioTheme.Hex("#33C8E84E"),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "UNLOCKED",
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = StudioTheme.Accent
                    }
                });
            }
            textStack.Children.Add(titleRow);

            textStack.Children.Add(new TextBlock
            {
                Text = ach.Detail,
                FontSize = 11.5,
                Foreground = StudioTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            // Slim progress footer
            var progressRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var progressLabel = new TextBlock
            {
                Text = unlocked ? $"Unlocked {unlockedAt.ToLocalTime():d}" : $"{ratio * 100:0}%",
                FontSize = 10.5,
                FontFamily = StudioTheme.MonoFont,
                Foreground = unlocked ? StudioTheme.Accent : StudioTheme.TextDim,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(progressLabel, Dock.Right);
            progressRow.Children.Add(progressLabel);

            var barGrid = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center };
            barGrid.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = StudioTheme.BgPanel });
            if (ratio > 0)
            {
                var fillGrid = new Grid();
                fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
                fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - ratio), GridUnitType.Star) });
                fillGrid.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = unlocked ? StudioTheme.Accent : StudioTheme.Hex("#73C8E84E") });
                barGrid.Children.Add(fillGrid);
            }
            progressRow.Children.Add(barGrid);
            textStack.Children.Add(progressRow);

            Grid.SetColumn(textStack, 1);
            cardGrid.Children.Add(textStack);

            var card = new Border
            {
                Background = unlocked ? StudioTheme.Hex("#1EC8E84E") : StudioTheme.BgBase,
                BorderBrush = unlocked ? StudioTheme.AccentBorder : StudioTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(15, 14, 15, 14),
                Opacity = unlocked ? 1.0 : 0.85,
                Child = cardGrid
            };

            Grid.SetColumn(card, (i % cols) * 2);
            Grid.SetRow(card, (i / cols) * 2);
            _achievementsGrid.Children.Add(card);
        }
    }

    // -------------------------------------------------------------------------
    // State Actions
    // -------------------------------------------------------------------------

    private void SwitchTab(string tab)
    {
        _activeTab = tab;
        foreach (var (id, btn) in _tabButtons)
        {
            bool active = id == tab;
            btn.Foreground = active ? StudioTheme.Accent : StudioTheme.TextMuted;
            btn.Template = active
                ? CreateBorderedButtonTemplate(StudioTheme.AccentMuted, StudioTheme.AccentMuted, StudioTheme.AccentBorder, StudioTheme.AccentBorder, 8)
                : CreateSimpleFlatButtonTemplate(Brushes.Transparent, StudioTheme.BgHover, 8);
        }

        _viewTracks.Visibility = tab == "tracks" ? Visibility.Visible : Visibility.Collapsed;
        _viewKeys.Visibility = tab == "keys" ? Visibility.Visible : Visibility.Collapsed;
        _viewAchievements.Visibility = tab == "achievements" ? Visibility.Visible : Visibility.Collapsed;
        _filterControls.Visibility = tab == "tracks" ? Visibility.Visible : Visibility.Collapsed;

        if (tab == "keys") RenderKeysMatrixTab();
        if (tab == "achievements") RenderAchievementsTab();
    }

    private void CyclePartStatus(string lessonId, string partId)
    {
        var before = _store.Unlocked.Keys.ToHashSet();
        _store.CycleStatus(lessonId, partId);
        _saveStore();
        NotifyNewAchievements(before);
        Refresh();
    }

    private void StartNextSuggestedDrill()
    {
        var next = NextSuggestedPart();
        if (next == null) return;
        StartPracticeTimer(next.Value.Lesson.Id, next.Value.Part.Id, next.Value.Part.Title);
    }

    private void StartPracticeTimer(string lessonId, string partId, string label)
    {
        // Flush any previous running drill first
        if (_timerLessonId != null && _timerPartId != null && _timerElapsed > 0)
        {
            var before = _store.Unlocked.Keys.ToHashSet();
            _store.AddTime(_timerLessonId, _timerPartId, _timerElapsed);
            _saveStore();
            NotifyNewAchievements(before);
        }

        _timerLessonId = lessonId;
        _timerPartId = partId;
        _timerLabel = label;
        _timerElapsed = 0;
        _timerRunning = true;
        _timerDrillName.Text = label;
        _timerClockText.Text = FormatClock(0);
        UpdateTimerPauseIcon();
        _timerBar.Visibility = Visibility.Visible;
        _practiceTick.Start();
        RenderTracks();
    }

    private void ToggleTimerPause()
    {
        if (_timerLessonId == null) return;
        _timerRunning = !_timerRunning;
        if (_timerRunning) _practiceTick.Start();
        else _practiceTick.Stop();
        UpdateTimerPauseIcon();
    }

    private void UpdateTimerPauseIcon()
    {
        _timerPauseBtn.Content = StudioTheme.InheritIcon(_timerRunning ? StudioTheme.Icons.Pause : StudioTheme.Icons.Play, 14, 2.0, filled: true);
    }

    private void SaveAndStopTimer()
    {
        if (_timerLessonId == null || _timerPartId == null) return;
        _practiceTick.Stop();
        var lessonId = _timerLessonId;
        var partId = _timerPartId;
        var label = _timerLabel;
        int elapsed = _timerElapsed;

        _timerLessonId = null;
        _timerPartId = null;
        _timerElapsed = 0;
        _timerRunning = false;
        _timerBar.Visibility = Visibility.Collapsed;

        if (elapsed > 0)
        {
            var before = _store.Unlocked.Keys.ToHashSet();
            _store.AddTime(lessonId, partId, elapsed);
            _saveStore();
            if (!NotifyNewAchievements(before))
            {
                ToastRequested?.Invoke($"Logged {FormatDuration(elapsed)} on \"{label}\"");
            }
        }
        Refresh();
    }

    private void OpenRenameModal()
    {
        _renameInput.Text = _store.Name;
        _renameModal.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() =>
        {
            _renameInput.Focus();
            _renameInput.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void CommitRename()
    {
        var value = _renameInput.Text.Trim();
        if (!string.IsNullOrEmpty(value))
        {
            _store.Name = value;
            _saveStore();
            RenderKPIs();
            ToastRequested?.Invoke($"Renamed profile to {value}");
        }
        _renameModal.Visibility = Visibility.Collapsed;
    }

    private void ResetAllProgress()
    {
        _practiceTick.Stop();
        _timerLessonId = null;
        _timerPartId = null;
        _timerElapsed = 0;
        _timerRunning = false;
        _timerBar.Visibility = Visibility.Collapsed;

        _store.ResetProgress();
        _saveStore();
        _filter = "all";
        _searchBox.Text = "";
        Refresh();
        ToastRequested?.Invoke("Practice progress reset to 0s");
    }

    private bool NotifyNewAchievements(HashSet<string> previousUnlocked)
    {
        var newlyUnlocked = _store.Achievements.FirstOrDefault(a => _store.Unlocked.ContainsKey(a.Id) && !previousUnlocked.Contains(a.Id));
        if (newlyUnlocked == null) return false;
        ToastRequested?.Invoke($"Achievement unlocked: {newlyUnlocked.Title}");
        return true;
    }

    private void UpdateCollapseButtonText()
    {
        bool allCollapsed = CoreLessons().All(l => _collapsedTracks.Contains(l.Id));
        _toggleCollapseBtn.Content = allCollapsed ? "Expand all" : "Collapse all";
    }

    private void UpdateFilterButtonStyles()
    {
        foreach (var (id, btn) in _filterButtons)
        {
            bool active = id == _filter;
            btn.Foreground = active ? StudioTheme.TextPrimary : StudioTheme.TextDim;
            btn.Template = CreateSimpleFlatButtonTemplate(active ? StudioTheme.BgHover : Brushes.Transparent, StudioTheme.BgHover, 6);
        }
    }

    // -------------------------------------------------------------------------
    // Data Helpers
    // -------------------------------------------------------------------------

    private static IEnumerable<GuitarLesson> CoreLessons() =>
        LessonCatalog.All.Where(l => l.Id != LessonCatalog.Ladder.Id);

    private static IEnumerable<(GuitarLesson Lesson, LessonPart Part)> AllParts() =>
        LessonCatalog.All.SelectMany(lesson => lesson.Parts.Select(part => (lesson, part)));

    private (GuitarLesson Lesson, LessonPart Part)? NextSuggestedPart()
    {
        var parts = AllParts().ToList();
        var review = parts.FirstOrDefault(p => _store.StatusOf(p.Lesson.Id, p.Part.Id) == LessonPartStatus.Review);
        if (review.Lesson != null) return review;
        var todo = parts.FirstOrDefault(p => _store.StatusOf(p.Lesson.Id, p.Part.Id) == LessonPartStatus.Todo);
        if (todo.Lesson != null) return todo;
        return parts.Count > 0 ? parts[0] : null;
    }

    private bool MatchesFilter(string lessonId, string partId, string searchableText)
    {
        var q = _search.Trim();
        if (!string.IsNullOrEmpty(q) && !searchableText.Contains(q, StringComparison.OrdinalIgnoreCase))
            return false;
        if (_filter == "all") return true;
        var status = _store.StatusOf(lessonId, partId);
        return _filter switch
        {
            "todo" => status == LessonPartStatus.Todo,
            "done" => status == LessonPartStatus.Done,
            "review" => status == LessonPartStatus.Review,
            _ => true
        };
    }

    private static string AchievementIcon(string id) => id switch
    {
        "first-part" => StudioTheme.Icons.Zap,
        "first-lesson" => StudioTheme.Icons.Award,
        "ten-minutes" => StudioTheme.Icons.Timer,
        "one-hour" => StudioTheme.Icons.Clock,
        "three-lessons" => StudioTheme.Icons.Layers,
        "all-keys" => StudioTheme.Icons.Trophy,
        _ => StudioTheme.Icons.Award
    };

    public static string FormatDuration(double seconds)
    {
        int s = Math.Max(0, (int)Math.Floor(seconds));
        if (s < 60) return $"{s}s";
        int m = s / 60;
        int rem = s % 60;
        if (m < 60) return rem == 0 ? $"{m}m" : $"{m}m {rem}s";
        int h = m / 60;
        int mRem = m % 60;
        return $"{h}h {mRem}m";
    }

    private static string FormatClock(int seconds)
    {
        int s = Math.Max(0, seconds);
        return $"{s / 60:00}:{s % 60:00}";
    }

    // -------------------------------------------------------------------------
    // UI Component Helpers & Templates
    // -------------------------------------------------------------------------

    private static UIElement BuildStatusBadge(LessonPartStatus status)
    {
        if (status == LessonPartStatus.Done)
        {
            return new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = StudioTheme.Accent,
                Child = StudioTheme.Icon(StudioTheme.Icons.Check, 11, StudioTheme.BgBase, 2.8)
            };
        }
        if (status == LessonPartStatus.Review)
        {
            return new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = StudioTheme.AmberBg,
                BorderBrush = StudioTheme.Amber,
                BorderThickness = new Thickness(1.2),
                Child = StudioTheme.Icon(StudioTheme.Icons.RotateCcw, 11, StudioTheme.Amber, 2.3)
            };
        }
        return new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = Brushes.Transparent,
            BorderBrush = StudioTheme.BorderStrong,
            BorderThickness = new Thickness(1.3)
        };
    }

    private static TextBlock KpiEyebrow(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = FontWeights.SemiBold,
        Foreground = StudioTheme.TextDim
    };

    private static Border KpiCard(UIElement child) => new()
    {
        Background = StudioTheme.BgBase,
        BorderBrush = StudioTheme.BorderSubtle,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(14, 12, 14, 12),
        Child = child
    };

    private static Border KpiStatCard(string label, string iconPath, Brush iconBrush, TextBlock valueBlock, string footnote)
    {
        var stack = new StackPanel();
        var top = new DockPanel();
        var icon = StudioTheme.Icon(iconPath, 13, iconBrush, 1.9);
        DockPanel.SetDock(icon, Dock.Right);
        top.Children.Add(icon);
        top.Children.Add(KpiEyebrow(label));
        stack.Children.Add(top);

        valueBlock.FontSize = 18;
        valueBlock.FontWeight = FontWeights.SemiBold;
        valueBlock.FontFamily = StudioTheme.MonoFont;
        valueBlock.Foreground = StudioTheme.TextPrimary;
        valueBlock.Margin = new Thickness(0, 5, 0, 2);
        stack.Children.Add(valueBlock);

        stack.Children.Add(new TextBlock
        {
            Text = footnote,
            FontSize = 11,
            Foreground = StudioTheme.TextDim
        });

        return KpiCard(stack);
    }

    private static Button MakeSubtleButton(string label, string? iconPath, Action onClick)
    {
        object content = label;
        if (iconPath != null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(StudioTheme.InheritIcon(iconPath, 13, 1.8));
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            content = row;
        }
        var btn = new Button
        {
            Content = content,
            Padding = new Thickness(11, 7, 11, 7),
            Margin = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = StudioTheme.TextSecondary,
            Cursor = Cursors.Hand,
            Template = CreateBorderedButtonTemplate(StudioTheme.BgBase, StudioTheme.BgHover, StudioTheme.BorderSubtle, StudioTheme.BorderStrong, 8)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button MakeIconCloseButton(Action onClick)
    {
        var btn = new Button
        {
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Foreground = StudioTheme.TextMuted,
            Cursor = Cursors.Hand,
            Content = StudioTheme.InheritIcon(StudioTheme.Icons.Close, 14, 1.9),
            Template = CreateSimpleFlatButtonTemplate(Brushes.Transparent, StudioTheme.BgHover, 6)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static ControlTemplate CreateBorderedButtonTemplate(Brush normalBg, Brush hoverBg, Brush normalBorder, Brush hoverBorder, double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, normalBg);
        border.SetValue(Border.BorderBrushProperty, normalBorder);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "Bd"));
        hover.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.TextPrimary));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateCardButtonTemplate(Brush normalBg, Brush normalBorder, Brush hoverBorder, double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, normalBg);
        border.SetValue(Border.BorderBrushProperty, normalBorder);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        border.AppendChild(cp);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, hoverBorder, "Bd"));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateSimpleFlatButtonTemplate(Brush normalBg, Brush hoverBg, double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, normalBg);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateAccentPillButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, StudioTheme.AccentMuted);
        border.SetValue(Border.BorderBrushProperty, StudioTheme.AccentBorder);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var normal = new Trigger { Property = UIElement.IsMouseOverProperty, Value = false };
        normal.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.Accent));
        template.Triggers.Add(normal);

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, StudioTheme.Accent, "Bd"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, StudioTheme.Accent, "Bd"));
        hover.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.BgBase));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateSolidAccentButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, StudioTheme.Accent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, StudioTheme.AccentHover, "Bd"));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreatePlayChipTemplate(double size, double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        border.SetValue(Border.BackgroundProperty, StudioTheme.BgBase);
        border.SetValue(Border.BorderBrushProperty, StudioTheme.BorderSubtle);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(FrameworkElement.WidthProperty, size);
        border.SetValue(FrameworkElement.HeightProperty, size);
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var normal = new Trigger { Property = UIElement.IsMouseOverProperty, Value = false };
        normal.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.TextMuted));
        template.Triggers.Add(normal);

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, StudioTheme.Accent, "Bd"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, StudioTheme.Accent, "Bd"));
        hover.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.BgBase));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateHoverAccentTextButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.Accent));
        template.Triggers.Add(hover);

        return template;
    }

    private static ControlTemplate CreateUnderlineLinkTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        template.VisualTree = cp;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.ForegroundProperty, StudioTheme.AccentHover));
        template.Triggers.Add(hover);

        return template;
    }
}
