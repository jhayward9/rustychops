using System.Windows.Media;

namespace Rustychops.Editor;

public enum ScorePaperTheme
{
    White,
    Parchment,
    Dark
}

/// <summary>Holds the active editing cursor, selection range, multi-digit fret buffer, clipboard, and view preferences.</summary>
public sealed class EditorState
{
    public int TrackIndex { get; set; }
    public int StaffIndex { get; set; }
    public int BarIndex { get; set; }
    public int VoiceIndex { get; set; }
    public int BeatIndex { get; set; }
    /// <summary>0 = highest string (e.g. high E), N-1 = lowest string.</summary>
    public int StringIndex { get; set; }

    public int? SelectionAnchorBeat { get; set; }
    public int? SelectionAnchorBar { get; set; }

    // Two-digit fret typing buffer (e.g. '1' then '2' within 450ms -> fret 12)
    public int PendingFirstDigit { get; set; } = -1;
    public DateTime PendingDigitUtc { get; set; } = DateTime.MinValue;
    public (int Track, int Staff, int Bar, int Voice, int Beat, int String) PendingDigitSlot { get; set; }

    public BeatSnapshot[] Clipboard { get; set; } = [];

    // View & playback preferences
    public bool ShowPalette { get; set; } = true;
    public bool ShowInspector { get; set; } = true;
    public bool ShowGlobalView { get; set; } = true;
    public bool ShowFretboard { get; set; } = false;
    public bool MultiTrackView { get; set; } = false;
    public bool HorizontalLayout { get; set; } = false;
    public bool AuditionOnEdit { get; set; } = true;
    public double Zoom { get; set; } = 0.90;
    public ScorePaperTheme PaperTheme { get; set; } = ScorePaperTheme.White;

    // Transport settings inside editor
    public bool IsPlaying { get; set; }
    public bool IsLooping { get; set; }
    public bool MetronomeOn { get; set; }
    public bool CountInOn { get; set; }
    public double PlaybackSpeed { get; set; } = 1.0;

    public static readonly Brush[] VoiceBrushes =
    [
        StudioTheme.Hex("#C8E84E"), // Voice 1: Studio lime
        StudioTheme.Hex("#38BDF8"), // Voice 2: Sky blue
        StudioTheme.Hex("#FBBF24"), // Voice 3: Amber
        StudioTheme.Hex("#FB7185"), // Voice 4: Rose
    ];

    public Brush ActiveVoiceBrush => VoiceBrushes[Math.Clamp(VoiceIndex, 0, VoiceBrushes.Length - 1)];

    public void ClearPendingDigit()
    {
        PendingFirstDigit = -1;
        PendingDigitUtc = DateTime.MinValue;
    }

    public void ClearSelection()
    {
        SelectionAnchorBeat = null;
        SelectionAnchorBar = null;
    }

    public int[] SelectedBeatIndicesInCurrentBar(int beatCount)
    {
        if (beatCount <= 0) return [];
        int cur = Math.Clamp(BeatIndex, 0, beatCount - 1);
        if (SelectionAnchorBar == BarIndex && SelectionAnchorBeat.HasValue)
        {
            int a = Math.Clamp(SelectionAnchorBeat.Value, 0, beatCount - 1);
            int lo = Math.Min(a, cur), hi = Math.Max(a, cur);
            return Enumerable.Range(lo, hi - lo + 1).ToArray();
        }
        return [cur];
    }

    public void Clamp(ScoreDocument doc)
    {
        var score = doc.Score;
        TrackIndex = Math.Clamp(TrackIndex, 0, Math.Max(0, score.Tracks.Count - 1));
        var track = score.Tracks[TrackIndex];
        StaffIndex = Math.Clamp(StaffIndex, 0, Math.Max(0, track.Staves.Count - 1));
        var staff = track.Staves[StaffIndex];
        BarIndex = Math.Clamp(BarIndex, 0, Math.Max(0, staff.Bars.Count - 1));
        VoiceIndex = Math.Clamp(VoiceIndex, 0, 3);
        var voice = doc.Voice(TrackIndex, StaffIndex, BarIndex, VoiceIndex);
        BeatIndex = Math.Clamp(BeatIndex, 0, Math.Max(0, voice.Beats.Count - 1));
        int strings = Math.Max(1, staff.Tuning.Count);
        StringIndex = Math.Clamp(StringIndex, 0, strings - 1);
    }
}
