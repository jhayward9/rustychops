using AlphaTab;
using AlphaTab.Importer;
using AlphaTab.Model;

namespace Rustychops;

public enum BarRhythmState
{
    Complete,
    Incomplete,
    Overfull
}

public sealed record NoteSnapshot(
    int InternalString,
    int Fret,
    bool IsDead,
    bool IsGhost,
    bool IsPalmMute,
    bool IsLetRing,
    bool IsStaccato,
    bool IsTieDestination,
    bool IsHammerPullOrigin,
    bool IsLeftHandTapped,
    AccentuationType Accentuated,
    VibratoType Vibrato,
    HarmonicType HarmonicType,
    double HarmonicValue,
    SlideInType SlideInType,
    SlideOutType SlideOutType,
    int TrillValue,
    Duration TrillSpeed,
    (int Offset, int Value)[] BendPoints);

public sealed record BeatSnapshot(
    Duration Duration,
    int Dots,
    int TupletNumerator,
    int TupletDenominator,
    bool IsPalmMute,
    bool IsLetRing,
    DynamicValue Dynamics,
    PickStroke PickStroke,
    BrushType BrushType,
    GraceType GraceType,
    CrescendoType Crescendo,
    VibratoType Vibrato,
    bool Tap,
    int TremoloMarks,
    string Text,
    string[] Lyrics,
    NoteSnapshot[] Notes);

public sealed record TrackTemplate(string Name, int Program, int[] TuningHighToLow, bool IsPercussion = false, byte R = 160, byte G = 212, byte B = 78);

/// <summary>Domain model and undoable mutation engine for Guitar Pro scores.</summary>
public sealed class ScoreDocument
{
    public static readonly int[] SupportedDurations = [1, 2, 4, 8, 16, 32, 64];

    private readonly Stack<byte[]> _undo = new(), _redo = new();
    private byte[] _saved;
    private byte[] _currentBytes;
    private bool _dirty;

    public Score Score { get; private set; }
    public byte[] CurrentBytes => _currentBytes;
    public bool Dirty => _dirty;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public ScoreDocument(Score score)
    {
        Score = score;
        _currentBytes = ScoreLibrary.Encode(score);
        _saved = _currentBytes;
        _dirty = false;
    }

    public void MarkSaved()
    {
        _saved = _currentBytes;
        _dirty = false;
    }

    private static Score Decode(byte[] bytes) => ScoreLoader.LoadScoreFromBytes(bytes, new Settings());

    private void Change(Action action, bool coalesce = false)
    {
        var before = _currentBytes;
        try
        {
            action();
            Reindex();
            // Re-import rebuilds links, indexes, timing, and pitch caches after structural edits.
            var after = ScoreLibrary.Encode(Score);
            Score = Decode(after);
            _currentBytes = after;
            if (!before.SequenceEqual(after))
            {
                if (!coalesce || _undo.Count == 0) _undo.Push(before);
                _redo.Clear();
            }
            _dirty = !_currentBytes.SequenceEqual(_saved);
        }
        catch
        {
            Score = Decode(before);
            _currentBytes = before;
            _dirty = !_currentBytes.SequenceEqual(_saved);
            throw;
        }
    }

    private void Reindex()
    {
        for (int index = 0; index < Score.MasterBars.Count; index++)
        {
            var bar = Score.MasterBars[index];
            bar.Score = Score;
            bar.Index = index;
            bar.PreviousMasterBar = index > 0 ? Score.MasterBars[index - 1] : null!;
            bar.NextMasterBar = index + 1 < Score.MasterBars.Count ? Score.MasterBars[index + 1] : null!;
        }
        for (int trackIndex = 0; trackIndex < Score.Tracks.Count; trackIndex++)
        {
            var track = Score.Tracks[trackIndex];
            track.Score = Score;
            track.Index = trackIndex;
            for (int staffIndex = 0; staffIndex < track.Staves.Count; staffIndex++)
            {
                var staff = track.Staves[staffIndex];
                staff.Track = track;
                staff.Index = staffIndex;
                for (int index = 0; index < staff.Bars.Count; index++)
                {
                    var bar = staff.Bars[index];
                    bar.Staff = staff;
                    bar.Index = index;
                    bar.PreviousBar = index > 0 ? staff.Bars[index - 1] : null!;
                    bar.NextBar = index + 1 < staff.Bars.Count ? staff.Bars[index + 1] : null!;
                    for (int voiceIndex = 0; voiceIndex < bar.Voices.Count; voiceIndex++)
                    {
                        var voice = bar.Voices[voiceIndex];
                        voice.Index = voiceIndex;
                        voice.Bar = bar;
                        for (int beatIndex = 0; beatIndex < voice.Beats.Count; beatIndex++)
                        {
                            voice.Beats[beatIndex].Index = beatIndex;
                            voice.Beats[beatIndex].Voice = voice;
                        }
                    }
                }
            }
        }
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(_currentBytes);
        _currentBytes = _undo.Pop();
        Score = Decode(_currentBytes);
        _dirty = !_currentBytes.SequenceEqual(_saved);
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(_currentBytes);
        _currentBytes = _redo.Pop();
        Score = Decode(_currentBytes);
        _dirty = !_currentBytes.SequenceEqual(_saved);
    }

    public Voice Voice(int track, int staff, int bar, int voice)
    {
        var b = Score.Tracks[track].Staves[staff].Bars[bar];
        while (b.Voices.Count <= voice)
        {
            var v = new Voice();
            b.AddVoice(v);
            v.AddBeat(new Beat { Duration = Duration.Whole, IsEmpty = true });
        }
        return b.Voices[voice];
    }

    public static int UiStringToInternal(Staff staff, int uiStringIndex) => staff.Tuning.Count - uiStringIndex;
    public static int InternalStringToUi(Staff staff, int internalString) => staff.Tuning.Count - internalString;

    public Note? GetNote(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex)
    {
        var st = Score.Tracks[track].Staves[staff];
        if (st.Tuning.Count == 0 || uiStringIndex < 0 || uiStringIndex >= st.Tuning.Count) return null;
        var v = Voice(track, staff, bar, voice);
        if (beatIndex < 0 || beatIndex >= v.Beats.Count) return null;
        int internalString = UiStringToInternal(st, uiStringIndex);
        return v.Beats[beatIndex].Notes.FirstOrDefault(n => (int)n.String == internalString);
    }

    // -------------------------------------------------------------------------
    // Core Beat & Direct String/Fret Editing
    // -------------------------------------------------------------------------

    public void SetBeat(int track, int staff, int bar, int voice, int index, int duration, int dots, int[] frets, bool palmMute, string text)
    {
        if (!SupportedDurations.Contains(duration) || dots is < 0 or > 2) throw new ArgumentException("Choose a valid note duration.");
        var guitar = Score.Tracks[track].Staves[staff];
        if (guitar.IsPercussion || guitar.Tuning.Count == 0) throw new ArgumentException("Fret entry requires a stringed track.");
        if (frets.Length != guitar.Tuning.Count || frets.Any(fret => fret is < -1 or > 36)) throw new ArgumentException("Use frets 0–36, or leave a string blank.");
        Change(() =>
        {
            var beat = Voice(track, staff, bar, voice).Beats[index];
            foreach (var note in beat.Notes.ToArray())
                if (note.String > 0 && frets[frets.Length - (int)note.String] < 0) beat.RemoveNote(note);
            for (int stringIndex = 0; stringIndex < frets.Length; stringIndex++)
            {
                if (frets[stringIndex] < 0) continue;
                int internalString = frets.Length - stringIndex;
                var note = beat.Notes.FirstOrDefault(n => (int)n.String == internalString);
                if (note == null) beat.AddNote(new Note { String = internalString, Fret = frets[stringIndex] });
                else note.Fret = frets[stringIndex];
            }
            beat.IsEmpty = false;
            beat.Duration = (Duration)duration;
            beat.Dots = dots;
            beat.IsPalmMute = palmMute;
            beat.Text = text;
            foreach (var note in beat.Notes) note.IsPalmMute = palmMute;
        });
    }

    /// <summary>Direct Guitar Pro style fret entry on a single string; automatically splits a full-measure rest.</summary>
    public void SetStringFret(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex, int fret, bool autoSplitRest = true, bool coalesce = false)
    {
        var st = Score.Tracks[track].Staves[staff];
        if (st.IsPercussion || st.Tuning.Count == 0) throw new ArgumentException("Fret entry requires a stringed track.");
        if (uiStringIndex < 0 || uiStringIndex >= st.Tuning.Count) throw new ArgumentException("String index out of range.");
        if (fret is < 0 or > 36) throw new ArgumentException("Fret must be between 0 and 36.");
        Change(() =>
        {
            var v = EnsureEditableVoice(track, staff, bar, voice, autoSplitRest);
            var idx = Math.Clamp(beatIndex, 0, v.Beats.Count - 1);
            var beat = v.Beats[idx];
            int internalString = st.Tuning.Count - uiStringIndex;
            var note = beat.Notes.FirstOrDefault(n => (int)n.String == internalString);
            if (note == null)
            {
                note = new Note { String = internalString, Fret = fret, IsPalmMute = beat.IsPalmMute, IsLetRing = beat.IsLetRing };
                beat.AddNote(note);
            }
            else
            {
                note.Fret = fret;
            }
            beat.IsEmpty = false;
        }, coalesce);
    }

    public void ClearStringFret(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex)
    {
        var st = Score.Tracks[track].Staves[staff];
        if (st.Tuning.Count == 0 || uiStringIndex < 0 || uiStringIndex >= st.Tuning.Count) return;
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            if (beatIndex < 0 || beatIndex >= v.Beats.Count) return;
            var beat = v.Beats[beatIndex];
            int internalString = st.Tuning.Count - uiStringIndex;
            var note = beat.Notes.FirstOrDefault(n => (int)n.String == internalString);
            if (note != null) beat.RemoveNote(note);
            beat.IsEmpty = false;
        });
    }

    private Voice EnsureEditableVoice(int track, int staff, int bar, int voice, bool autoSplitRest)
    {
        var v = Voice(track, staff, bar, voice);
        if (autoSplitRest && v.Beats.Count == 1 && (v.Beats[0].IsFullBarRest || v.Beats[0].IsEmpty))
        {
            var master = Score.MasterBars[bar];
            var denom = SupportedDurations.Contains((int)master.TimeSignatureDenominator)
                ? (Duration)(int)master.TimeSignatureDenominator
                : Duration.Quarter;
            v.Beats.Clear();
            int count = Math.Clamp((int)master.TimeSignatureNumerator, 1, 16);
            for (int i = 0; i < count; i++) v.AddBeat(new Beat { Duration = denom, IsEmpty = false });
        }
        return v;
    }

    public void SetBeatDuration(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int duration)
    {
        if (!SupportedDurations.Contains(duration)) throw new ArgumentException("Unsupported note duration.");
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].Duration = (Duration)duration;
                v.Beats[i].IsEmpty = false;
            }
        });
    }

    public void StepDuration(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int delta)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                var beat = v.Beats[i];
                int cur = Array.IndexOf(SupportedDurations, (int)beat.Duration);
                if (cur < 0) cur = 2;
                int next = Math.Clamp(cur + delta, 0, SupportedDurations.Length - 1);
                beat.Duration = (Duration)SupportedDurations[next];
                beat.IsEmpty = false;
            }
        });
    }

    public void SetBeatDots(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int dots)
    {
        if (dots is < 0 or > 2) throw new ArgumentException("Dots must be 0, 1, or 2.");
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].Dots = dots;
                v.Beats[i].IsEmpty = false;
            }
        });
    }

    public void SetBeatTuplet(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int numerator, int denominator)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].TupletNumerator = numerator;
                v.Beats[i].TupletDenominator = denominator;
                v.Beats[i].IsEmpty = false;
            }
        });
    }

    public void MakeRest(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                var beat = v.Beats[i];
                foreach (var n in beat.Notes.ToArray()) beat.RemoveNote(n);
                beat.IsEmpty = false;
            }
        });
    }

    public void AddBeat(int track, int staff, int bar, int voice, int after, Duration? duration = null)
    {
        Change(() =>
        {
            var selected = Voice(track, staff, bar, voice);
            var inherited = duration ?? (after >= 0 && after < selected.Beats.Count ? selected.Beats[after].Duration : Duration.Quarter);
            if (!SupportedDurations.Contains((int)inherited)) inherited = Duration.Quarter;
            var beat = new Beat { Duration = inherited, IsEmpty = false, Voice = selected };
            selected.Beats.Insert(Math.Clamp(after + 1, 0, selected.Beats.Count), beat);
        });
    }

    public void RemoveBeat(int track, int staff, int bar, int voice, int index)
    {
        Change(() =>
        {
            var selected = Voice(track, staff, bar, voice);
            if (index >= 0 && index < selected.Beats.Count) selected.Beats.RemoveAt(index);
            if (selected.Beats.Count == 0) selected.AddBeat(new Beat { Duration = Duration.Whole, IsEmpty = false });
        });
    }

    public void SplitRest(int track, int staff, int bar, int voice)
    {
        var selected = Voice(track, staff, bar, voice);
        if (selected.Beats.Count != 1 || !selected.Beats[0].IsFullBarRest) throw new ArgumentException("Select a measure containing one full-measure rest.");
        Change(() =>
        {
            var master = Score.MasterBars[bar];
            selected.Beats.Clear();
            for (int index = 0; index < master.TimeSignatureNumerator; index++)
                selected.AddBeat(new Beat { Duration = (Duration)(int)master.TimeSignatureDenominator, IsEmpty = false });
        });
    }

    // -------------------------------------------------------------------------
    // Articulations, Effects, Dynamics, Chords & Lyrics
    // -------------------------------------------------------------------------

    private void MutateNotes(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int? uiStringIndex, Action<Beat, Note> mutate)
    {
        var st = Score.Tracks[track].Staves[staff];
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var bi in beatIndices)
            {
                if (bi < 0 || bi >= v.Beats.Count) continue;
                var beat = v.Beats[bi];
                if (uiStringIndex.HasValue && beatIndices.Count == 1 && st.Tuning.Count > 0)
                {
                    int internalStr = st.Tuning.Count - uiStringIndex.Value;
                    var note = beat.Notes.FirstOrDefault(n => (int)n.String == internalStr);
                    if (note != null) mutate(beat, note);
                }
                else
                {
                    foreach (var note in beat.Notes) mutate(beat, note);
                }
            }
        });
    }

    public void TogglePalmMute(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            bool enable = beatIndices.Any(i => i >= 0 && i < v.Beats.Count && !v.Beats[i].IsPalmMute);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                var beat = v.Beats[i];
                beat.IsPalmMute = enable;
                foreach (var n in beat.Notes) n.IsPalmMute = enable;
            }
        });
    }

    public void ToggleLetRing(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            bool enable = beatIndices.Any(i => i >= 0 && i < v.Beats.Count && !v.Beats[i].IsLetRing);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                var beat = v.Beats[i];
                beat.IsLetRing = enable;
                foreach (var n in beat.Notes) n.IsLetRing = enable;
            }
        });
    }

    public void ToggleDeadNote(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => { n.IsDead = !n.IsDead; if (n.IsDead) n.IsGhost = false; });

    public void ToggleGhostNote(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => { n.IsGhost = !n.IsGhost; if (n.IsGhost) n.IsDead = false; });

    public void ToggleTie(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex)
    {
        var st = Score.Tracks[track].Staves[staff];
        if (st.Tuning.Count == 0) return;
        Change(() =>
        {
            var v = EnsureEditableVoice(track, staff, bar, voice, true);
            var idx = Math.Clamp(beatIndex, 0, v.Beats.Count - 1);
            var beat = v.Beats[idx];
            int internalStr = st.Tuning.Count - uiStringIndex;
            var existing = beat.Notes.FirstOrDefault(n => (int)n.String == internalStr);
            if (existing != null)
            {
                existing.IsTieDestination = !existing.IsTieDestination;
            }
            else
            {
                // Guitar Pro behavior: pressing L on an empty string ties the preceding note on the same string.
                int prevFret = FindPreviousFretOnString(track, staff, bar, voice, idx, internalStr);
                if (prevFret >= 0)
                {
                    beat.AddNote(new Note { String = internalStr, Fret = prevFret, IsTieDestination = true });
                    beat.IsEmpty = false;
                }
            }
        });
    }

    private int FindPreviousFretOnString(int track, int staff, int bar, int voice, int beatIndex, int internalString)
    {
        var st = Score.Tracks[track].Staves[staff];
        for (int b = bar; b >= 0; b--)
        {
            if (voice >= st.Bars[b].Voices.Count) continue;
            var beats = st.Bars[b].Voices[voice].Beats;
            int start = b == bar ? beatIndex - 1 : beats.Count - 1;
            for (int i = start; i >= 0; i--)
            {
                var found = beats[i].Notes.FirstOrDefault(n => (int)n.String == internalString);
                if (found != null) return (int)found.Fret;
            }
        }
        return -1;
    }

    public void ToggleHammerPull(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.IsHammerPullOrigin = !n.IsHammerPullOrigin);

    public void ToggleStaccato(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.IsStaccato = !n.IsStaccato);

    public void SetAccent(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, AccentuationType accent, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.Accentuated = n.Accentuated == accent ? AccentuationType.None : accent);

    public void SetVibrato(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, VibratoType vibrato, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.Vibrato = n.Vibrato == vibrato ? VibratoType.None : vibrato);

    public void SetHarmonic(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, HarmonicType harmonic, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) =>
        {
            n.HarmonicType = n.HarmonicType == harmonic ? HarmonicType.None : harmonic;
            if (n.HarmonicType != HarmonicType.None && n.HarmonicValue <= 0) n.HarmonicValue = 12;
        });

    public void SetSlideOut(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, SlideOutType slide, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.SlideOutType = n.SlideOutType == slide ? SlideOutType.None : slide);

    public void SetSlideIn(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, SlideInType slide, int? uiStringIndex = null)
        => MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) => n.SlideInType = n.SlideInType == slide ? SlideInType.None : slide);

    public void SetBend(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex, IReadOnlyList<(int Offset, int Value)>? points)
    {
        MutateNotes(track, staff, bar, voice, [beatIndex], uiStringIndex, (_, n) =>
        {
            n.BendPoints?.Clear();
            if (points != null && points.Count >= 2)
            {
                foreach (var (offset, value) in points)
                    n.AddBendPoint(new BendPoint(offset, value));
            }
        });
    }

    public void SetTrill(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex, int? trillFret, Duration speed = Duration.Sixteenth)
    {
        var st = Score.Tracks[track].Staves[staff];
        MutateNotes(track, staff, bar, voice, [beatIndex], uiStringIndex, (_, n) =>
        {
            if (trillFret.HasValue && trillFret.Value >= 0 && uiStringIndex >= 0 && uiStringIndex < st.Tuning.Count)
            {
                n.TrillValue = (int)st.Tuning[uiStringIndex] + trillFret.Value;
                n.TrillSpeed = speed;
            }
            else
            {
                n.TrillValue = -1;
            }
        });
    }

    public void ToggleTap(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            bool enable = beatIndices.Any(i => i >= 0 && i < v.Beats.Count && !v.Beats[i].Tap);
            foreach (var i in beatIndices) if (i >= 0 && i < v.Beats.Count) v.Beats[i].Tap = enable;
        });
    }

    public void SetDynamics(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, DynamicValue dynamic)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].Dynamics = dynamic;
                foreach (var n in v.Beats[i].Notes) n.Dynamics = dynamic;
            }
        });
    }

    public void SetPickStroke(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, PickStroke stroke)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].PickStroke = v.Beats[i].PickStroke == stroke ? PickStroke.None : stroke;
            }
        });
    }

    public void SetBrush(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, BrushType brush)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].BrushType = v.Beats[i].BrushType == brush ? BrushType.None : brush;
            }
        });
    }

    public void SetGrace(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, GraceType grace)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].GraceType = v.Beats[i].GraceType == grace ? GraceType.None : grace;
            }
        });
    }

    public void SetTremolo(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int marks)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                var beat = v.Beats[i];
                if (marks <= 0 || beat.TremoloPicking?.Marks == marks)
                    beat.TremoloPicking = null!;
                else
                    beat.TremoloPicking = new TremoloPickingEffect { Marks = marks };
            }
        });
    }

    public void SetCrescendo(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, CrescendoType crescendo)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            foreach (var i in beatIndices)
            {
                if (i < 0 || i >= v.Beats.Count) continue;
                v.Beats[i].Crescendo = v.Beats[i].Crescendo == crescendo ? CrescendoType.None : crescendo;
            }
        });
    }

    public void SetBeatText(int track, int staff, int bar, int voice, int beatIndex, string text)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            if (beatIndex >= 0 && beatIndex < v.Beats.Count) v.Beats[beatIndex].Text = text;
        });
    }

    public void SetBeatLyrics(int track, int staff, int bar, int voice, int beatIndex, string lyrics)
    {
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            if (beatIndex < 0 || beatIndex >= v.Beats.Count) return;
            v.Beats[beatIndex].Lyrics = string.IsNullOrWhiteSpace(lyrics) ? null! : [lyrics.Trim()];
        });
    }

    public void SetBeatChord(int track, int staff, int bar, int voice, int beatIndex, string? name, int[]? stringsHighToLow = null, int firstFret = 1)
    {
        Change(() =>
        {
            var st = Score.Tracks[track].Staves[staff];
            var v = Voice(track, staff, bar, voice);
            if (beatIndex < 0 || beatIndex >= v.Beats.Count) return;
            var beat = v.Beats[beatIndex];
            if (string.IsNullOrWhiteSpace(name))
            {
                beat.ChordId = null!;
                return;
            }
            var id = $"chord_{Guid.NewGuid():N}";
            var chord = new Chord
            {
                Name = name.Trim(),
                FirstFret = Math.Max(1, firstFret),
                ShowDiagram = stringsHighToLow != null && stringsHighToLow.Length > 0,
                ShowName = true,
                ShowFingering = false
            };
            if (stringsHighToLow != null)
            {
                // AlphaTab stores chord strings high-to-low matching staff.Tuning.
                foreach (var f in stringsHighToLow) chord.Strings.Add(f);
            }
            st.AddChord(id, chord);
            beat.ChordId = id;
        });
    }

    public void TransposeNotes(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices, int semitones, int? uiStringIndex = null)
    {
        MutateNotes(track, staff, bar, voice, beatIndices, uiStringIndex, (_, n) =>
        {
            n.Fret = Math.Clamp((int)n.Fret + semitones, 0, 36);
        });
    }

    /// <summary>Moves a note to an adjacent string while preserving pitch (recalculating the fret).</summary>
    public bool ShiftNoteString(int track, int staff, int bar, int voice, int beatIndex, int uiStringIndex, int deltaUiString)
    {
        var st = Score.Tracks[track].Staves[staff];
        int targetUi = uiStringIndex + deltaUiString;
        if (st.Tuning.Count == 0 || targetUi < 0 || targetUi >= st.Tuning.Count) return false;
        var existing = GetNote(track, staff, bar, voice, beatIndex, uiStringIndex);
        if (existing == null) return false;
        int pitch = (int)st.Tuning[uiStringIndex] + (int)existing.Fret;
        int newFret = pitch - (int)st.Tuning[targetUi];
        if (newFret is < 0 or > 36) return false;
        Change(() =>
        {
            var v = Voice(track, staff, bar, voice);
            var beat = v.Beats[beatIndex];
            int srcInternal = st.Tuning.Count - uiStringIndex;
            int dstInternal = st.Tuning.Count - targetUi;
            var note = beat.Notes.FirstOrDefault(n => (int)n.String == srcInternal);
            if (note == null) return;
            var occupied = beat.Notes.FirstOrDefault(n => (int)n.String == dstInternal);
            if (occupied != null) beat.RemoveNote(occupied);
            note.String = dstInternal;
            note.Fret = newFret;
        });
        return true;
    }

    // -------------------------------------------------------------------------
    // Measure / Structure Operations
    // -------------------------------------------------------------------------

    public void AppendMeasure() => InsertMeasure(Score.MasterBars.Count);

    public void InsertMeasure(int atIndex)
    {
        int insertAt = Math.Clamp(atIndex, 0, Score.MasterBars.Count);
        Change(() =>
        {
            var templateMaster = Score.MasterBars[Math.Clamp(insertAt - 1, 0, Score.MasterBars.Count - 1)];
            var master = new MasterBar
            {
                TimeSignatureNumerator = templateMaster.TimeSignatureNumerator,
                TimeSignatureDenominator = templateMaster.TimeSignatureDenominator
            };
            Score.MasterBars.Insert(insertAt, master);
            foreach (var track in Score.Tracks)
            {
                foreach (var staff in track.Staves)
                {
                    var templateBar = staff.Bars[Math.Clamp(insertAt - 1, 0, staff.Bars.Count - 1)];
                    var bar = new Bar
                    {
                        Clef = templateBar.Clef,
                        KeySignature = templateBar.KeySignature,
                        KeySignatureType = templateBar.KeySignatureType,
                        Staff = staff
                    };
                    staff.Bars.Insert(insertAt, bar);
                    foreach (var previousVoice in templateBar.Voices)
                    {
                        var voice = new Voice();
                        bar.AddVoice(voice);
                        voice.AddBeat(new Beat { Duration = Duration.Whole, IsEmpty = previousVoice.Index > 0 });
                    }
                }
            }
        });
    }

    public void DuplicateMeasure(int index)
    {
        if (index < 0 || index >= Score.MasterBars.Count) return;
        var snapshots = new Dictionary<(int Track, int Staff, int Voice), BeatSnapshot[]>();
        for (int t = 0; t < Score.Tracks.Count; t++)
            for (int s = 0; s < Score.Tracks[t].Staves.Count; s++)
                for (int v = 0; v < Score.Tracks[t].Staves[s].Bars[index].Voices.Count; v++)
                    snapshots[(t, s, v)] = CopyBeats(t, s, index, v, Enumerable.Range(0, Score.Tracks[t].Staves[s].Bars[index].Voices[v].Beats.Count).ToArray());

        int insertAt = index + 1;
        Change(() =>
        {
            var srcMaster = Score.MasterBars[index];
            var master = new MasterBar
            {
                TimeSignatureNumerator = srcMaster.TimeSignatureNumerator,
                TimeSignatureDenominator = srcMaster.TimeSignatureDenominator,
                TripletFeel = srcMaster.TripletFeel
            };
            Score.MasterBars.Insert(insertAt, master);
            for (int t = 0; t < Score.Tracks.Count; t++)
            {
                for (int s = 0; s < Score.Tracks[t].Staves.Count; s++)
                {
                    var staff = Score.Tracks[t].Staves[s];
                    var srcBar = staff.Bars[index];
                    var bar = new Bar { Clef = srcBar.Clef, KeySignature = srcBar.KeySignature, KeySignatureType = srcBar.KeySignatureType, Staff = staff };
                    staff.Bars.Insert(insertAt, bar);
                    for (int v = 0; v < srcBar.Voices.Count; v++)
                    {
                        var voice = new Voice();
                        bar.AddVoice(voice);
                        if (snapshots.TryGetValue((t, s, v), out var beats) && beats.Length > 0)
                        {
                            foreach (var snap in beats) voice.AddBeat(MaterializeBeat(snap));
                        }
                        else
                        {
                            voice.AddBeat(new Beat { Duration = Duration.Whole, IsEmpty = v > 0 });
                        }
                    }
                }
            }
        });
    }

    public void RemoveMeasure(int index)
    {
        if (Score.MasterBars.Count <= 1) throw new ArgumentException("A score must contain at least one measure.");
        Change(() =>
        {
            Score.MasterBars.RemoveAt(index);
            foreach (var track in Score.Tracks)
                foreach (var staff in track.Staves)
                    staff.Bars.RemoveAt(index);
        });
    }

    public void SetMeasure(int bar, int numerator, int denominator, int key, bool minor)
    {
        if (numerator is < 1 or > 16 || !new[] { 2, 4, 8, 16 }.Contains(denominator) || key is < -7 or > 7)
            throw new ArgumentException("Choose a valid time and key signature.");
        Change(() =>
        {
            Score.MasterBars[bar].TimeSignatureNumerator = numerator;
            Score.MasterBars[bar].TimeSignatureDenominator = denominator;
            foreach (var track in Score.Tracks)
                foreach (var staff in track.Staves)
                {
                    staff.Bars[bar].KeySignature = (KeySignature)key;
                    staff.Bars[bar].KeySignatureType = minor ? KeySignatureType.Minor : KeySignatureType.Major;
                }
        });
    }

    public void SetMeasureTempo(int bar, int? bpm)
    {
        if (bpm.HasValue && bpm.Value is < 30 or > 320) throw new ArgumentException("Tempo must be between 30 and 320 BPM.");
        Change(() =>
        {
            var master = Score.MasterBars[bar];
            master.TempoAutomations.Clear();
            if (bpm.HasValue)
                master.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = bpm.Value, RatioPosition = 0 });
        });
    }

    public void ToggleRepeatStart(int bar) => Change(() => Score.MasterBars[bar].IsRepeatStart = !Score.MasterBars[bar].IsRepeatStart);

    public void SetRepeatEnd(int bar, int count)
    {
        if (count is < 0 or > 16) throw new ArgumentException("Repeat count must be between 0 and 16.");
        Change(() => Score.MasterBars[bar].RepeatCount = count);
    }

    public void SetAlternateEndings(int bar, int bitmask) => Change(() => Score.MasterBars[bar].AlternateEndings = Math.Max(0, bitmask));

    public void SetSection(int bar, string? marker, string? text)
    {
        Change(() =>
        {
            if (string.IsNullOrWhiteSpace(marker) && string.IsNullOrWhiteSpace(text))
                Score.MasterBars[bar].Section = null!;
            else
                Score.MasterBars[bar].Section = new Section { Marker = marker?.Trim() ?? "", Text = text?.Trim() ?? "" };
        });
    }

    public void SetTripletFeel(int bar, TripletFeel feel) => Change(() => Score.MasterBars[bar].TripletFeel = feel);
    public void ToggleDoubleBar(int bar) => Change(() =>
    {
        bool enable = Score.Tracks.All(t => t.Staves.All(s => s.Bars[bar].BarLineRight != BarLineStyle.LightLight));
        foreach (var track in Score.Tracks)
            foreach (var staff in track.Staves)
                staff.Bars[bar].BarLineRight = enable ? BarLineStyle.LightLight : BarLineStyle.Automatic;
    });

    // -------------------------------------------------------------------------
    // Clipboard (Beat Copy / Paste)
    // -------------------------------------------------------------------------

    public BeatSnapshot[] CopyBeats(int track, int staff, int bar, int voice, IReadOnlyList<int> beatIndices)
    {
        var v = Voice(track, staff, bar, voice);
        var list = new List<BeatSnapshot>();
        foreach (var i in beatIndices.Distinct().OrderBy(x => x))
        {
            if (i < 0 || i >= v.Beats.Count) continue;
            var b = v.Beats[i];
            list.Add(new BeatSnapshot(
                b.Duration,
                (int)b.Dots,
                (int)b.TupletNumerator,
                (int)b.TupletDenominator,
                b.IsPalmMute,
                b.IsLetRing,
                b.Dynamics,
                b.PickStroke,
                b.BrushType,
                b.GraceType,
                b.Crescendo,
                b.Vibrato,
                b.Tap,
                b.TremoloPicking != null ? (int)b.TremoloPicking.Marks : 0,
                b.Text ?? "",
                b.Lyrics?.ToArray() ?? [],
                b.Notes.Select(n => new NoteSnapshot(
                    (int)n.String,
                    (int)n.Fret,
                    n.IsDead,
                    n.IsGhost,
                    n.IsPalmMute,
                    n.IsLetRing,
                    n.IsStaccato,
                    n.IsTieDestination,
                    n.IsHammerPullOrigin,
                    n.IsLeftHandTapped,
                    n.Accentuated,
                    n.Vibrato,
                    n.HarmonicType,
                    n.HarmonicValue,
                    n.SlideInType,
                    n.SlideOutType,
                    (int)n.TrillValue,
                    n.TrillSpeed,
                    (n.BendPoints ?? []).Select(bp => ((int)bp.Offset, (int)bp.Value)).ToArray()
                )).ToArray()
            ));
        }
        return list.ToArray();
    }

    public void PasteBeats(int track, int staff, int bar, int voice, int startBeatIndex, IReadOnlyList<BeatSnapshot> snapshots, bool insert = false)
    {
        if (snapshots.Count == 0) return;
        Change(() =>
        {
            var st = Score.Tracks[track].Staves[staff];
            var v = EnsureEditableVoice(track, staff, bar, voice, true);
            int idx = Math.Clamp(startBeatIndex, 0, v.Beats.Count);
            for (int offset = 0; offset < snapshots.Count; offset++)
            {
                var beat = MaterializeBeat(snapshots[offset], st.Tuning.Count);
                beat.Voice = v;
                int target = idx + offset;
                if (insert || target >= v.Beats.Count)
                    v.Beats.Insert(Math.Min(target, v.Beats.Count), beat);
                else
                    v.Beats[target] = beat;
            }
        });
    }

    private static Beat MaterializeBeat(BeatSnapshot snap, int maxStrings = 12)
    {
        var beat = new Beat
        {
            Duration = snap.Duration,
            Dots = snap.Dots,
            TupletNumerator = snap.TupletNumerator,
            TupletDenominator = snap.TupletDenominator,
            IsPalmMute = snap.IsPalmMute,
            IsLetRing = snap.IsLetRing,
            Dynamics = snap.Dynamics,
            PickStroke = snap.PickStroke,
            BrushType = snap.BrushType,
            GraceType = snap.GraceType,
            Crescendo = snap.Crescendo,
            Vibrato = snap.Vibrato,
            Tap = snap.Tap,
            Text = snap.Text,
            IsEmpty = false
        };
        if (snap.TremoloMarks > 0) beat.TremoloPicking = new TremoloPickingEffect { Marks = snap.TremoloMarks };
        if (snap.Lyrics.Length > 0) beat.Lyrics = snap.Lyrics.ToList();
        foreach (var ns in snap.Notes)
        {
            if (ns.InternalString < 1 || ns.InternalString > maxStrings) continue;
            var note = new Note
            {
                String = ns.InternalString,
                Fret = ns.Fret,
                IsDead = ns.IsDead,
                IsGhost = ns.IsGhost,
                IsPalmMute = ns.IsPalmMute,
                IsLetRing = ns.IsLetRing,
                IsStaccato = ns.IsStaccato,
                IsTieDestination = ns.IsTieDestination,
                IsHammerPullOrigin = ns.IsHammerPullOrigin,
                IsLeftHandTapped = ns.IsLeftHandTapped,
                Accentuated = ns.Accentuated,
                Vibrato = ns.Vibrato,
                HarmonicType = ns.HarmonicType,
                HarmonicValue = ns.HarmonicValue,
                SlideInType = ns.SlideInType,
                SlideOutType = ns.SlideOutType,
                TrillValue = ns.TrillValue,
                TrillSpeed = ns.TrillSpeed
            };
            foreach (var (o, val) in ns.BendPoints) note.AddBendPoint(new BendPoint(o, val));
            beat.AddNote(note);
        }
        return beat;
    }

    // -------------------------------------------------------------------------
    // Song Metadata, Track Settings, Tuning, Capo & Multi-Track Management
    // -------------------------------------------------------------------------

    public void SetDetails(string title, string artist, int tempo)
    {
        if (string.IsNullOrWhiteSpace(title) || tempo is < 30 or > 320) throw new ArgumentException("Enter a title and tempo between 30 and 320 BPM.");
        Change(() =>
        {
            Score.Title = title.Trim();
            Score.Artist = artist.Trim();
            var first = Score.MasterBars[0];
            first.TempoAutomations.Clear();
            first.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0 });
        });
    }

    public void SetSongMetadata(string title, string subTitle, string artist, string album, string words, string music, string copyright, int tempo)
    {
        if (string.IsNullOrWhiteSpace(title) || tempo is < 30 or > 320) throw new ArgumentException("Enter a title and tempo between 30 and 320 BPM.");
        Change(() =>
        {
            Score.Title = title.Trim();
            Score.SubTitle = subTitle.Trim();
            Score.Artist = artist.Trim();
            Score.Album = album.Trim();
            Score.Words = words.Trim();
            Score.Music = music.Trim();
            Score.Copyright = copyright.Trim();
            var first = Score.MasterBars[0];
            first.TempoAutomations.Clear();
            first.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0 });
        });
    }

    public void SetTrackSettings(int trackIndex, string name, string shortName, int program, int volume, int balance, bool isMute, bool isSolo, (byte R, byte G, byte B)? color = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Track name cannot be blank.");
        Change(() =>
        {
            var track = Score.Tracks[trackIndex];
            track.Name = name.Trim();
            track.ShortName = string.IsNullOrWhiteSpace(shortName) ? name.Trim()[..Math.Min(4, name.Trim().Length)] : shortName.Trim();
            track.PlaybackInfo.Program = Math.Clamp(program, 0, 127);
            track.PlaybackInfo.Volume = Math.Clamp(volume, 0, 16);
            track.PlaybackInfo.Balance = Math.Clamp(balance, 0, 16);
            track.PlaybackInfo.IsMute = isMute;
            track.PlaybackInfo.IsSolo = isSolo;
            if (color.HasValue) track.Color = new Color(color.Value.R, color.Value.G, color.Value.B, 255);
        });
    }

    public void SetStaffDisplay(int trackIndex, int staffIndex, bool showStandard, bool showTab, bool showSlash)
    {
        if (!showStandard && !showTab && !showSlash) throw new ArgumentException("At least one notation view must remain visible.");
        Change(() =>
        {
            var staff = Score.Tracks[trackIndex].Staves[staffIndex];
            staff.ShowStandardNotation = showStandard;
            staff.ShowTablature = showTab;
            staff.ShowSlash = showSlash;
        });
    }

    public void SetStaffTuning(int trackIndex, int staffIndex, int[] tuningHighToLow, int capo, bool adjustFrets = false)
    {
        if (tuningHighToLow.Length is < 4 or > 8) throw new ArgumentException("Tuning must have 4 to 8 strings.");
        if (capo is < 0 or > 12) throw new ArgumentException("Capo must be between 0 and 12.");
        Change(() =>
        {
            var staff = Score.Tracks[trackIndex].Staves[staffIndex];
            var oldTuning = staff.Tuning.Select(t => (int)t).ToArray();
            int oldCapo = (int)staff.Capo;
            staff.StringTuning = new Tuning("Custom", tuningHighToLow.Select(t => (double)t).ToList(), false);
            staff.Capo = capo;

            foreach (var bar in staff.Bars)
            {
                foreach (var voice in bar.Voices)
                {
                    foreach (var beat in voice.Beats)
                    {
                        foreach (var note in beat.Notes.ToArray())
                        {
                            int internalStr = (int)note.String;
                            if (internalStr > tuningHighToLow.Length)
                            {
                                beat.RemoveNote(note);
                                continue;
                            }
                            if (adjustFrets && oldTuning.Length == tuningHighToLow.Length)
                            {
                                int uiIdx = tuningHighToLow.Length - internalStr;
                                int delta = (oldTuning[uiIdx] + oldCapo) - (tuningHighToLow[uiIdx] + capo);
                                note.Fret = Math.Clamp((int)note.Fret + delta, 0, 36);
                            }
                        }
                    }
                }
            }
        });
    }

    public int AddTrack(TrackTemplate template)
    {
        int newIndex = Score.Tracks.Count;
        Change(() =>
        {
            int channel = Math.Min(15, Score.Tracks.Count * 2);
            if (channel == 9 && !template.IsPercussion) channel = 10;
            var track = new Track
            {
                Name = template.Name,
                ShortName = template.Name.Length <= 5 ? template.Name : template.Name[..5],
                Color = new Color(template.R, template.G, template.B, 255)
            };
            track.PlaybackInfo.Program = template.Program;
            track.PlaybackInfo.Volume = 15;
            track.PlaybackInfo.Balance = 8;
            track.PlaybackInfo.PrimaryChannel = template.IsPercussion ? 9 : channel;
            track.PlaybackInfo.SecondaryChannel = template.IsPercussion ? 9 : Math.Min(15, channel + 1);

            var staff = new Staff
            {
                ShowStandardNotation = true,
                ShowTablature = !template.IsPercussion,
                IsPercussion = template.IsPercussion
            };
            if (!template.IsPercussion && template.TuningHighToLow.Length > 0)
                staff.StringTuning = new Tuning("Custom", template.TuningHighToLow.Select(t => (double)t).ToList(), false);

            track.AddStaff(staff);
            for (int i = 0; i < Score.MasterBars.Count; i++)
            {
                var refBar = Score.Tracks[0].Staves[0].Bars[i];
                var bar = new Bar
                {
                    Clef = template.IsPercussion ? Clef.Neutral : (template.TuningHighToLow.LastOrDefault() <= 35 ? Clef.F4 : Clef.G2),
                    KeySignature = refBar.KeySignature,
                    KeySignatureType = refBar.KeySignatureType
                };
                staff.AddBar(bar);
                var voice = new Voice();
                bar.AddVoice(voice);
                voice.AddBeat(new Beat { Duration = Duration.Whole, IsEmpty = false });
            }
            Score.AddTrack(track);
        });
        return newIndex;
    }

    public void RemoveTrack(int trackIndex)
    {
        if (Score.Tracks.Count <= 1) throw new ArgumentException("A score must contain at least one track.");
        Change(() => Score.Tracks.RemoveAt(trackIndex));
    }

    public void MoveTrack(int trackIndex, int delta)
    {
        int target = trackIndex + delta;
        if (target < 0 || target >= Score.Tracks.Count) return;
        Change(() =>
        {
            var track = Score.Tracks[trackIndex];
            Score.Tracks.RemoveAt(trackIndex);
            Score.Tracks.Insert(target, track);
        });
    }

    // -------------------------------------------------------------------------
    // Rhythm Validation & Status
    // -------------------------------------------------------------------------

    public BarRhythmState GetBarRhythmState(int track, int staff, int bar, int voice)
    {
        var selected = Voice(track, staff, bar, voice);
        double ticks = selected.CalculateDuration();
        double expected = Score.MasterBars[bar].CalculateDuration(false);
        if (Math.Abs(ticks - expected) < 1) return BarRhythmState.Complete;
        return ticks > expected + 1 ? BarRhythmState.Overfull : BarRhythmState.Incomplete;
    }

    public string RhythmSummary(int track, int staff, int bar, int voice)
    {
        var selected = Voice(track, staff, bar, voice);
        double ticks = selected.CalculateDuration(), expected = Score.MasterBars[bar].CalculateDuration(false);
        return Math.Abs(ticks - expected) < 1
            ? "Measure rhythm is complete"
            : $"Measure uses {ticks / 960:0.###} of {expected / 960:0.###} quarter-note beats";
    }

    public void ValidateRhythm()
    {
        foreach (var track in Score.Tracks)
            foreach (var staff in track.Staves)
                foreach (var bar in staff.Bars)
                    foreach (var voice in bar.Voices)
                    {
                        if (voice.IsEmpty || voice.Beats.All(beat => beat.GraceType != GraceType.None)) continue;
                        if (voice.CalculateDuration() > bar.MasterBar.CalculateDuration(false) + 1 && !bar.MasterBar.IsFreeTime)
                            throw new ArgumentException($"Measure {bar.Index + 1}, {track.Name}, voice {voice.Index + 1} has too many beats. Shorten durations or remove a beat before saving.");
                    }
    }
}
