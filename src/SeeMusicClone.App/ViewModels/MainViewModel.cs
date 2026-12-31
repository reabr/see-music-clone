using System.IO;
using System.Net.Http;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SeeMusicClone.App.Services;
using SeeMusicClone.Core.Batch;
using SeeMusicClone.Core.Analysis;
using SeeMusicClone.Core.Audio;
using SeeMusicClone.Core.Audio.Transcription;
using SeeMusicClone.Core.Editing;
using SeeMusicClone.Core.Media;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;
using SeeMusicClone.Core.Playback;
using SeeMusicClone.Core.Practice;
using SeeMusicClone.Core.Presets;
using SeeMusicClone.Core.Rendering;
using SeeMusicClone.Core.Scoring;
using SeeMusicClone.Core.Updates;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SeeMusicClone.App.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly PlaybackController _playback = new();
    private readonly AudioNoteDetector _audioNoteDetector = new();
    private readonly MidiKeyboardListener _midiKeyboardListener = new();
    private readonly MidiGhostNoteOutput _ghostNotes = new();
    private readonly HashSet<int> _pressedMidiNotes = new();
    // One shared client for the manual Updates check; short timeout so the button never hangs.
    private static readonly HttpClient UpdateHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly PlaybackScoreTracker _scoreTracker = new();
    private readonly PracticeLoop _practiceLoop = new();
    private readonly List<PianoNote> _waitingNotes = new();
    private bool _isWaitingForKeys;
    private const double WaitChordWindowSeconds = 0.08;

    // Note editor history (full note lists before/after each edit) and whether the loaded song's
    // notes differ from its file, in which case playback plays the edited notes.
    private readonly List<IReadOnlyList<PianoNote>> _undoNotes = new();
    private readonly List<IReadOnlyList<PianoNote>> _redoNotes = new();
    private const int MaxUndoSteps = 50;
    private bool _notesEdited;
    private readonly AudioFileTranscriber _melodyTranscriber = new();
    private TranskunTranscriber? _transkunTranscriber;
    private readonly DispatcherTimer _uiTimer;
    private bool _isLoadingSettings;
    private CancellationTokenSource? _audioTranscriptionCts;

    // Temp file the current song plays from: audio pulled out of a video, or MIDI converted from
    // sheet music. Playback and export read it, so it lives until the next song replaces it or the app closes.
    private string? _tempSongFilePath;

    private string? _audiverisPath;

    // Built on first piano transcription and kept alive: loading the ONNX model costs far more
    // than running it, so re-creating it per file would show up as a delay on every open.
    private BasicPitchTranscriber? _pianoTranscriber;

    private MidiSong? _song;
    public MidiSong? Song
    {
        get => _song;
        private set
        {
            if (SetField(ref _song, value))
            {
                OnPropertyChanged(nameof(DurationDisplay));
                OnPropertyChanged(nameof(BackgroundSlideSeconds));
                OnPropertyChanged(nameof(CanChangePlaybackSpeed));
                OnPropertyChanged(nameof(CanShowSourceVideo));
                OnPropertyChanged(nameof(CanFitSourceVideo));
                OnPropertyChanged(nameof(CanPlayPianoSound));
                OnPropertyChanged(nameof(CanChooseExportSound));
                OnPropertyChanged(nameof(ClipPreviewText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private double _currentTime;
    public double CurrentTime
    {
        get => _currentTime;
        set => SeekTo(value);
    }
    public string CurrentTimeDisplay => FormatTime(CurrentTime);
    public string DurationDisplay => FormatTime(Song?.DurationSeconds ?? 0);
    public double VisualTime => CurrentTime + AudioOffsetSeconds;
    // A recording cannot change speed; its notes played as piano can.
    public bool CanChangePlaybackSpeed => !IsAnalyzingAudio && !IsPlayingRecording;

    /// <summary>True when the loaded song is heard as its original recording.</summary>
    private bool IsPlayingRecording => !_notesEdited && Song?.SourceType == SongSourceType.Audio && !PlayPianoSound;

    private bool _playPianoSound;
    /// <summary>
    /// For songs transcribed from audio or video: hear the detected notes played on piano instead
    /// of the original recording in the app. Exports have their own choice (SelectedExportSound).
    /// </summary>
    public bool PlayPianoSound
    {
        get => _playPianoSound;
        set
        {
            if (!SetField(ref _playPianoSound, value)) return;
            OnPropertyChanged(nameof(CanChangePlaybackSpeed));
            SaveUserSettings();
            if (Song?.SourceType == SongSourceType.Audio)
                SwitchPlaybackSource();
        }
    }

    public bool CanPlayPianoSound => Song?.SourceType == SongSourceType.Audio;

    private double _audioOffsetSeconds = -0.12; // negative = notes fall later, positive = notes fall earlier
    public double AudioOffsetSeconds
    {
        get => _audioOffsetSeconds;
        set
        {
            if (SetField(ref _audioOffsetSeconds, value))
                OnPropertyChanged(nameof(VisualTime));
        }
    }
    private double _noteSpeed = 140; // pixels/second, bound to a slider in the UI
    public double NoteSpeed
    {
        get => _noteSpeed;
        set => SetField(ref _noteSpeed, value);
    }

    private double _playbackSpeed = 1.0; // 0.25x - 2x actual audio/animation speed
    public double PlaybackSpeed
    {
        get => _playbackSpeed;
        set
        {
            if (SetField(ref _playbackSpeed, value))
                _playback.Speed = value;
        }
    }

    private bool _isPlaying;
    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (SetField(ref _isPlaying, value))
                OnPropertyChanged(nameof(PlayPauseText));
        }
    }
    public string PlayPauseText => IsPlaying ? "Pause" : "Play";

    private bool _isListeningForAudio;
    public bool IsListeningForAudio
    {
        get => _isListeningForAudio;
        private set
        {
            if (SetField(ref _isListeningForAudio, value))
            {
                OnPropertyChanged(nameof(ListenButtonText));
                OnPropertyChanged(nameof(CanSelectAudioInputDevice));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string ListenButtonText => IsListeningForAudio ? "Stop Listening" : "Start Listening";
    public bool CanSelectAudioInputDevice => !IsListeningForAudio;

    private bool _waitForKeys;
    /// <summary>Learn mode: playback pauses on each note (and chord) until the player plays it.</summary>
    public bool WaitForKeys
    {
        get => _waitForKeys;
        set
        {
            if (SetField(ref _waitForKeys, value))
            {
                if (!value)
                    CancelWaitForKeys();
                SaveUserSettings();
            }
        }
    }

    private bool _isLoopEnabled;
    public bool IsLoopEnabled
    {
        get => _isLoopEnabled;
        set
        {
            if (SetField(ref _isLoopEnabled, value))
            {
                _practiceLoop.IsEnabled = value;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string LoopStatusDisplay => _practiceLoop.IsRangeSet
        ? $"{FormatTime(_practiceLoop.StartSeconds!.Value)} - {FormatTime(_practiceLoop.EndSeconds!.Value)}"
        : "A-B not set";

    public IReadOnlyList<QuantizeGridOption> QuantizeGrids { get; } =
    [
        new("1/4 (120 BPM)", 0.5),
        new("1/8 (120 BPM)", 0.25),
        new("1/16 (120 BPM)", 0.125)
    ];

    private QuantizeGridOption _selectedQuantizeGrid;
    public QuantizeGridOption SelectedQuantizeGrid
    {
        get => _selectedQuantizeGrid;
        set => SetField(ref _selectedQuantizeGrid, value);
    }

    public ObservableCollection<AudioInputDevice> AudioInputDevices { get; } = new();

    private AudioInputDevice? _selectedAudioInputDevice;
    public AudioInputDevice? SelectedAudioInputDevice
    {
        get => _selectedAudioInputDevice;
        set
        {
            if (SetField(ref _selectedAudioInputDevice, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    private bool _isListeningForMidiKeyboard;
    public bool IsListeningForMidiKeyboard
    {
        get => _isListeningForMidiKeyboard;
        private set
        {
            if (SetField(ref _isListeningForMidiKeyboard, value))
            {
                OnPropertyChanged(nameof(MidiKeyboardButtonText));
                OnPropertyChanged(nameof(CanSelectMidiKeyboardDevice));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string MidiKeyboardButtonText => IsListeningForMidiKeyboard ? "Stop Keyboard" : "Start Keyboard";
    public bool CanSelectMidiKeyboardDevice => !IsListeningForMidiKeyboard;

    public ObservableCollection<MidiKeyboardInputDevice> MidiKeyboardDevices { get; } = new();

    private MidiKeyboardInputDevice? _selectedMidiKeyboardDevice;
    public MidiKeyboardInputDevice? SelectedMidiKeyboardDevice
    {
        get => _selectedMidiKeyboardDevice;
        set
        {
            if (SetField(ref _selectedMidiKeyboardDevice, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>MIDI output devices the ghost-note preview can light keys on (usually the keyboard being listened to).</summary>
    public ObservableCollection<MidiKeyboardOutputDevice> MidiOutputDevices { get; } = new();

    private MidiKeyboardOutputDevice? _selectedMidiOutputDevice;
    public MidiKeyboardOutputDevice? SelectedMidiOutputDevice
    {
        get => _selectedMidiOutputDevice;
        set
        {
            if (SetField(ref _selectedMidiOutputDevice, value))
            {
                _ghostNotes.Close(); // lights belong to the old device
                SaveUserSettings();
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    // Remembers the output chosen last time until the devices have been enumerated.
    private string? _savedMidiOutputDeviceName;

    private bool _showGhostNotes;
    /// <summary>Light the next keys on the MIDI output device while playing or practising (opt-in).</summary>
    public bool ShowGhostNotes
    {
        get => _showGhostNotes;
        set
        {
            if (!SetField(ref _showGhostNotes, value))
                return;

            SaveUserSettings();
            if (value)
                UpdateGhostNotes();
            else
                _ghostNotes.Clear();
        }
    }

    private PitchDetectionResult? _detectedPitch;
    public PitchDetectionResult? DetectedPitch
    {
        get => _detectedPitch;
        private set
        {
            if (SetField(ref _detectedPitch, value))
            {
                OnPropertyChanged(nameof(DetectedNoteNumber));
                OnPropertyChanged(nameof(DetectedNoteDisplay));
                OnPropertyChanged(nameof(DetectedFrequencyDisplay));
                OnPropertyChanged(nameof(DetectedConfidenceDisplay));
                OnPropertyChanged(nameof(DetectedCentsDisplay));
                OnPropertyChanged(nameof(DetectedTuningDisplay));
            }
        }
    }

    public int? DetectedNoteNumber => DetectedPitch?.MidiNoteNumber;
    public string DetectedNoteDisplay => DetectedPitch?.NoteName ?? "--";
    public string DetectedFrequencyDisplay => DetectedPitch == null ? "-- Hz" : $"{DetectedPitch.FrequencyHz:0.0} Hz";
    public string DetectedConfidenceDisplay => DetectedPitch == null ? "--" : $"{DetectedPitch.Confidence:P0}";
    public string DetectedCentsDisplay => DetectedPitch == null ? "-- cents" : $"{DetectedPitch.CentsOffset:+0;-0;0} cents";
    public string DetectedTuningDisplay => DetectedPitch switch
    {
        null => "No pitch",
        { CentsOffset: < -5 } => "Flat",
        { CentsOffset: > 5 } => "Sharp",
        _ => "In tune"
    };

    private double _inputLevel;
    public double InputLevel
    {
        get => _inputLevel;
        private set => SetField(ref _inputLevel, value);
    }

    private string _statusText = "Open a MIDI or audio file to begin.";
    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public IReadOnlyList<PianoNote> Notes => Song?.Notes ?? Array.Empty<PianoNote>();

    private Color _leftHandColor = ToColor(NoteColorPalette.DefaultLeftHandColor);
    public Color LeftHandColor
    {
        get => _leftHandColor;
        set
        {
            if (SetField(ref _leftHandColor, value))
            {
                OnPropertyChanged(nameof(LeftHandColorBrush));
                OnPropertyChanged(nameof(LeftHandColorHex));
                SaveUserSettings();
            }
        }
    }

    public Brush LeftHandColorBrush => CreateBrush(LeftHandColor);
    public string LeftHandColorHex => ToHex(LeftHandColor);

    private Color _rightHandColor = ToColor(NoteColorPalette.DefaultRightHandColor);
    public Color RightHandColor
    {
        get => _rightHandColor;
        set
        {
            if (SetField(ref _rightHandColor, value))
            {
                OnPropertyChanged(nameof(RightHandColorBrush));
                OnPropertyChanged(nameof(RightHandColorHex));
                SaveUserSettings();
            }
        }
    }

    public Brush RightHandColorBrush => CreateBrush(RightHandColor);
    public string RightHandColorHex => ToHex(RightHandColor);

    /// <summary>Saved looks (colours, labels, toggles, background, watermark), loaded from the settings folder.</summary>
    public ObservableCollection<LookPreset> LookPresets { get; } = new();

    private LookPreset? _selectedLookPreset;
    /// <summary>The preset picked in the Look tab; picking one applies it at once.</summary>
    public LookPreset? SelectedLookPreset
    {
        get => _selectedLookPreset;
        set
        {
            if (!SetField(ref _selectedLookPreset, value))
                return;

            OnPropertyChanged(nameof(HasSelectedLookPreset));
            if (value != null)
            {
                PresetName = value.Name;
                ApplyLookPreset(value);
            }
        }
    }

    public bool HasSelectedLookPreset => SelectedLookPreset != null;

    private string _presetName = string.Empty;
    /// <summary>Name the current look is saved under (replaces a preset with the same name).</summary>
    public string PresetName
    {
        get => _presetName;
        set => SetField(ref _presetName, value ?? string.Empty);
    }

    private double _pitchToleranceCents = 35;
    public double PitchToleranceCents
    {
        get => _pitchToleranceCents;
        set
        {
            if (SetField(ref _pitchToleranceCents, value))
                OnPropertyChanged(nameof(PitchToleranceDisplay));
        }
    }

    public string PitchToleranceDisplay => $"{PitchToleranceCents:0} cents";

    private double _timingToleranceMs = 140;
    public double TimingToleranceMs
    {
        get => _timingToleranceMs;
        set
        {
            if (SetField(ref _timingToleranceMs, value))
                OnPropertyChanged(nameof(TimingToleranceDisplay));
        }
    }

    public string TimingToleranceDisplay => $"{TimingToleranceMs:0} ms";

    private double _audioInputLatencyMs = 90;
    public double AudioInputLatencyMs
    {
        get => _audioInputLatencyMs;
        set
        {
            var clamped = Math.Clamp(value, 0, 300);
            if (SetField(ref _audioInputLatencyMs, clamped))
            {
                _audioNoteDetector.InputLatency = TimeSpan.FromMilliseconds(clamped);
                OnPropertyChanged(nameof(AudioInputLatencyDisplay));
            }
        }
    }

    public string AudioInputLatencyDisplay => $"{AudioInputLatencyMs:0} ms";

    private string _matchDebugDisplay = "--";
    public string MatchDebugDisplay
    {
        get => _matchDebugDisplay;
        private set => SetField(ref _matchDebugDisplay, value);
    }

    public int ScoreHitCount => _scoreTracker.HitCount;
    public int ScoreMissedCount => _scoreTracker.MissedCount;
    public int ScoreTotalCount => _scoreTracker.TotalCount;
    public int ScoreAccuracyPercent => ScoreHitCount + ScoreMissedCount == 0
        ? 0
        : (int)Math.Round(100.0 * ScoreHitCount / (ScoreHitCount + ScoreMissedCount));

    public string ScoreDisplay => ScoreTotalCount == 0
        ? "--"
        : $"{ScoreHitCount}/{ScoreTotalCount} hit ({ScoreAccuracyPercent}%), {ScoreMissedCount} missed";

    public IReadOnlyDictionary<PianoNote, NoteJudgement> NoteJudgements => _scoreTracker.Judgements;

    private IReadOnlyList<PracticeAttempt> _practiceAttempts = Array.Empty<PracticeAttempt>();
    private bool _practiceAttemptRecorded;

    /// <summary>Best and latest practice run of the current song, e.g. "Best: 87% (12/14) · 3 runs".</summary>
    public string PracticeBestDisplay
    {
        get
        {
            var summary = CurrentPracticeSummary;
            return summary == null
                ? "Best: --"
                : $"Best: {summary.BestAccuracyPercent}% ({summary.BestHits}/{summary.BestTotal}) · {summary.Attempts} run{(summary.Attempts == 1 ? string.Empty : "s")}";
        }
    }

    private PracticeSummary? CurrentPracticeSummary =>
        Song == null ? null : PracticeProgress.SummaryFor(_practiceAttempts, PracticeProgress.SongKeyFor(Song.FilePath));

    private void RaisePracticeBestChanged() => OnPropertyChanged(nameof(PracticeBestDisplay));

    private void RaiseScoreChanged()
    {
        OnPropertyChanged(nameof(ScoreHitCount));
        OnPropertyChanged(nameof(ScoreMissedCount));
        OnPropertyChanged(nameof(ScoreTotalCount));
        OnPropertyChanged(nameof(ScoreAccuracyPercent));
        OnPropertyChanged(nameof(ScoreDisplay));
    }

    private bool _isAnalyzingAudio;
    public bool IsAnalyzingAudio
    {
        get => _isAnalyzingAudio;
        private set
        {
            if (SetField(ref _isAnalyzingAudio, value))
            {
                OnPropertyChanged(nameof(OpenFileText));
                OnPropertyChanged(nameof(CanChangePlaybackSpeed));
                OnPropertyChanged(nameof(CanSelectTranscriptionMode));
                OnPropertyChanged(nameof(CanTuneBasicPitch));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string OpenFileText => IsAnalyzingAudio ? "Cancel Analysis" : "Open File";

    private double? _taskProgress;
    /// <summary>Fraction done (0-1) of the running analysis or export; null hides the progress bar.</summary>
    public double? TaskProgress
    {
        get => _taskProgress;
        private set
        {
            if (SetField(ref _taskProgress, value))
            {
                OnPropertyChanged(nameof(TaskProgressValue));
                OnPropertyChanged(nameof(IsTaskProgressVisible));
            }
        }
    }

    public double TaskProgressValue => TaskProgress ?? 0;

    public bool IsTaskProgressVisible => TaskProgress.HasValue;

    public IReadOnlyList<TranscriptionModeOption> TranscriptionModes { get; } = new[]
    {
        new TranscriptionModeOption(
            TranscriptionMode.Piano,
            "Piano (chords)",
            "Neural polyphonic transcription. Detects several notes at once, so chords survive."),
        new TranscriptionModeOption(
            TranscriptionMode.PianoTranskun,
            "Piano – best (Transkun)",
            "Piano-specific model, far more accurate on piano recordings. Built in, no setup. Takes about half the song's length to analyze."),
        new TranscriptionModeOption(
            TranscriptionMode.Melody,
            "Melody (single note)",
            "Pitch tracking for one note at a time. Best for voice, whistling or flute.")
    };

    private TranscriptionModeOption? _selectedTranscriptionMode;
    public TranscriptionModeOption SelectedTranscriptionMode
    {
        get => _selectedTranscriptionMode ??= TranscriptionModes[0];
        set
        {
            if (SetField(ref _selectedTranscriptionMode, value))
            {
                OnPropertyChanged(nameof(TranscriptionModeDescription));
                OnPropertyChanged(nameof(CanTuneBasicPitch));
                SaveUserSettings();
            }
        }
    }

    public string TranscriptionModeDescription => SelectedTranscriptionMode.Description;

    public bool CanSelectTranscriptionMode => !IsAnalyzingAudio;

    public bool CanTuneBasicPitch => !IsAnalyzingAudio && SelectedTranscriptionMode.Mode == TranscriptionMode.Piano;

    private double _onsetThreshold = new BasicPitchOptions().OnsetThreshold;

    /// <summary>Minimum onset activation to start a note. Lower catches soft attacks but also more false/ghost notes.</summary>
    public double OnsetThreshold
    {
        get => _onsetThreshold;
        set
        {
            if (SetField(ref _onsetThreshold, value))
                SaveUserSettings();
        }
    }

    private double _frameThreshold = new BasicPitchOptions().FrameThreshold;

    /// <summary>Minimum frame activation to keep a note sounding. Lower holds decaying tails (and ghost notes) longer.</summary>
    public double FrameThreshold
    {
        get => _frameThreshold;
        set
        {
            if (SetField(ref _frameThreshold, value))
                SaveUserSettings();
        }
    }

    private double _minimumNoteLengthMs = new BasicPitchOptions().MinimumNoteLengthMilliseconds;

    /// <summary>Notes shorter than this are discarded as detection noise (e.g. harmonic/octave ghost notes).</summary>
    public double MinimumNoteLengthMs
    {
        get => _minimumNoteLengthMs;
        set
        {
            if (SetField(ref _minimumNoteLengthMs, value))
                SaveUserSettings();
        }
    }

    private bool _useGpuTranscription = true;

    /// <summary>
    /// Runs the Transkun piano model on the GPU through DirectML when a compatible adapter exists;
    /// otherwise (or when off) it runs on the CPU. Applied the next time a song is analyzed.
    /// </summary>
    public bool UseGpuTranscription
    {
        get => _useGpuTranscription;
        set
        {
            if (SetField(ref _useGpuTranscription, value))
                SaveUserSettings();
        }
    }

    private bool _cleanUpPianoNotes = true;

    /// <summary>
    /// Piano clean-up for the next transcription: removes overtone ghost notes (quiet notes an octave,
    /// octave + fifth... above a louder note). Takes effect when a file is opened again.
    /// </summary>
    public bool CleanUpPianoNotes
    {
        get => _cleanUpPianoNotes;
        set
        {
            if (SetField(ref _cleanUpPianoNotes, value))
                SaveUserSettings();
        }
    }

    private string _videoTitle = string.Empty;

    /// <summary>Title card text shown for a few seconds before the falling notes start in exported video. Empty = no title card.</summary>
    public string VideoTitle
    {
        get => _videoTitle;
        set => SetField(ref _videoTitle, value);
    }

    private bool _showEffects = true;
    /// <summary>Glowing notes, light bursts and sparks on key hits, live and in exports.</summary>
    public bool ShowEffects
    {
        get => _showEffects;
        set
        {
            if (SetField(ref _showEffects, value))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<ParticleStyleOption> ParticleStyleOptions { get; } = new[]
    {
        new ParticleStyleOption("Sparks", ParticleStyle.Sparks),
        new ParticleStyleOption("Streaks", ParticleStyle.Streaks),
        new ParticleStyleOption("Rays", ParticleStyle.Rays),
        new ParticleStyleOption("Embers", ParticleStyle.Embers)
    };

    private ParticleStyleOption? _selectedParticleStyle;
    /// <summary>How the particles thrown up from struck keys look (while effects are on).</summary>
    public ParticleStyleOption SelectedParticleStyle
    {
        get => _selectedParticleStyle ??= ParticleStyleOptions[0];
        set
        {
            if (SetField(ref _selectedParticleStyle, value ?? ParticleStyleOptions[0]))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<ParticleAmountOption> ParticleAmountOptions { get; } = new[]
    {
        new ParticleAmountOption("Light", ParticleDensity.Light),
        new ParticleAmountOption("Normal", ParticleDensity.Normal),
        new ParticleAmountOption("Dense", ParticleDensity.Dense)
    };

    private ParticleAmountOption? _selectedParticleAmount;
    /// <summary>How many particles each struck key gives off.</summary>
    public ParticleAmountOption SelectedParticleAmount
    {
        get => _selectedParticleAmount ??= ParticleAmountOptions[1];
        set
        {
            if (SetField(ref _selectedParticleAmount, value ?? ParticleAmountOptions[1]))
                SaveUserSettings();
        }
    }

    private bool _showLedStrip;
    /// <summary>Simulated LED strip above the keys: each LED lights in the hand colour of the key played.</summary>
    public bool ShowLedStrip
    {
        get => _showLedStrip;
        set
        {
            if (SetField(ref _showLedStrip, value))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<NoteShapeOption> NoteShapeOptions { get; } = new[]
    {
        new NoteShapeOption("Bar (classic)", NoteBodyShape.Bar),
        new NoteShapeOption("Crystal", NoteBodyShape.Crystal),
        new NoteShapeOption("3D block", NoteBodyShape.Block)
    };

    private NoteShapeOption? _selectedNoteShape;
    /// <summary>Shape of each falling note, live and in exports.</summary>
    public NoteShapeOption SelectedNoteShape
    {
        get => _selectedNoteShape ??= NoteShapeOptions[0];
        set
        {
            if (SetField(ref _selectedNoteShape, value ?? NoteShapeOptions[0]))
                SaveUserSettings();
        }
    }

    private bool _perspective;
    /// <summary>3D depth: notes fall down lanes that narrow towards a vanishing point above the keyboard.</summary>
    public bool Perspective
    {
        get => _perspective;
        set
        {
            if (SetField(ref _perspective, value))
                SaveUserSettings();
        }
    }

    private bool _showHands;
    /// <summary>Animated 2D hands: fingertips land on the keys of the notes being played, live and in exports.</summary>
    public bool ShowHands
    {
        get => _showHands;
        set
        {
            if (SetField(ref _showHands, value))
                SaveUserSettings();
        }
    }

    private bool _showFingerNumbers;
    /// <summary>Suggested finger numbers (1 = thumb ... 5 = little finger) on each falling note, live and in exports.</summary>
    public bool ShowFingerNumbers
    {
        get => _showFingerNumbers;
        set
        {
            if (SetField(ref _showFingerNumbers, value))
                SaveUserSettings();
        }
    }

    private bool _showSheetMusic;
    /// <summary>Show the live score next to the falling notes, following playback.</summary>
    public bool ShowSheetMusic
    {
        get => _showSheetMusic;
        set
        {
            if (SetField(ref _showSheetMusic, value))
                SaveUserSettings();
        }
    }

    private bool _showSheetMusicInVideo;
    /// <summary>Exports draw the sheet-music panel (the measure being played) in the top-left corner.</summary>
    public bool ShowSheetMusicInVideo
    {
        get => _showSheetMusicInVideo;
        set
        {
            if (SetField(ref _showSheetMusicInVideo, value))
                SaveUserSettings();
        }
    }

    private bool _fitKeyboardToSong = true;
    /// <summary>Exports show only the octaves the song plays, so keys and notes are wider.</summary>
    public bool FitKeyboardToSong
    {
        get => _fitKeyboardToSong;
        set
        {
            if (SetField(ref _fitKeyboardToSong, value))
                SaveUserSettings();
        }
    }

    private bool _showChordNames;
    /// <summary>Exports name the chord being played (and the next one) at the top.</summary>
    public bool ShowChordNames
    {
        get => _showChordNames;
        set
        {
            if (SetField(ref _showChordNames, value))
                SaveUserSettings();
        }
    }

    private bool _showDifficulty = true;
    /// <summary>Exports show a difficulty rating and song stats on the title card and at the start.</summary>
    public bool ShowDifficulty
    {
        get => _showDifficulty;
        set
        {
            if (SetField(ref _showDifficulty, value))
                SaveUserSettings();
        }
    }

    private IReadOnlyList<string> _backgroundImagePaths = Array.Empty<string>();
    /// <summary>
    /// Pictures behind the falling notes (dimmed), in order. The live view and the exports share
    /// them evenly over the song with a cross-fade; empty for the dark gradient.
    /// </summary>
    public IReadOnlyList<string> BackgroundImagePaths
    {
        get => _backgroundImagePaths;
        private set
        {
            if (SetField(ref _backgroundImagePaths, value))
            {
                OnPropertyChanged(nameof(BackgroundSlideSeconds));
                OnPropertyChanged(nameof(BackgroundButtonText));
                OnPropertyChanged(nameof(BackgroundToolTip));
                SaveUserSettings();
            }
        }
    }

    /// <summary>Seconds each background picture shows in the live view, the same slideshow timing as the export.</summary>
    public double BackgroundSlideSeconds =>
        BackgroundSlideshow.GetSlideSeconds(Song?.DurationSeconds ?? 0, BackgroundImagePaths.Count);

    public string BackgroundButtonText => BackgroundImagePaths.Count switch
    {
        0 => "Background: none",
        1 => $"Background: {Path.GetFileNameWithoutExtension(BackgroundImagePaths[0])}",
        var n => $"Backgrounds: {n} pictures"
    };

    public string BackgroundToolTip => BackgroundImagePaths.Count switch
    {
        0 => "Pictures behind the falling notes, dimmed so notes stay readable. Pick several for a slideshow.",
        1 => $"{BackgroundImagePaths[0]}\nClick to add more pictures, change or remove.",
        _ => "The live view and exported videos show these in order, each for an equal part of the song, with a fade between:\n" +
             string.Join("\n", BackgroundImagePaths.Select((p, i) => $"{i + 1}. {Path.GetFileName(p)}")) +
             "\nClick to add more, change or remove."
    };

    private string _watermarkText = string.Empty;
    /// <summary>Text such as a channel name drawn in the top-right corner of the video.</summary>
    public string WatermarkText
    {
        get => _watermarkText;
        set
        {
            if (SetField(ref _watermarkText, value ?? string.Empty))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<NoteLabelOption> NoteLabelOptions { get; } = new[]
    {
        new NoteLabelOption("Note names (C D E)", NoteLabelStyle.Letter),
        new NoteLabelOption("Solfège (Do Re Mi)", NoteLabelStyle.Solfege),
        new NoteLabelOption("No labels", NoteLabelStyle.None)
    };

    private NoteLabelOption? _selectedNoteLabelStyle;
    /// <summary>What the keys are labelled with, live and in exports.</summary>
    public NoteLabelOption SelectedNoteLabelStyle
    {
        get => _selectedNoteLabelStyle ??= NoteLabelOptions[0];
        set
        {
            if (SetField(ref _selectedNoteLabelStyle, value))
            {
                OnPropertyChanged(nameof(ShowNoteLabels));
                SaveUserSettings();
            }
        }
    }

    /// <summary>Whether the keys show any label at all (letter names or solfège).</summary>
    public bool ShowNoteLabels => SelectedNoteLabelStyle.Style != NoteLabelStyle.None;

    public IReadOnlyList<ExportResolutionOption> ExportResolutions { get; } = new[]
    {
        new ExportResolutionOption("Landscape 1080p (16:9)", 1920, 1080),
        new ExportResolutionOption("Landscape 4K (16:9)", 3840, 2160),
        new ExportResolutionOption("Vertical Shorts (9:16)", 1080, 1920)
    };

    public IReadOnlyList<int> ExportFpsOptions { get; } = new[] { 30, 60 };

    private int _selectedExportFps = 60;
    public int SelectedExportFps
    {
        get => _selectedExportFps;
        set
        {
            if (SetField(ref _selectedExportFps, value))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<ExportQualityOption> ExportQualities { get; } = new[]
    {
        new ExportQualityOption("Best (big file)", 16, "slow"),
        new ExportQualityOption("High", 18, "medium"),
        new ExportQualityOption("Standard", 23, "medium"),
        new ExportQualityOption("Draft (fast)", 26, "veryfast")
    };

    private ExportQualityOption? _selectedExportQuality;
    public ExportQualityOption SelectedExportQuality
    {
        get => _selectedExportQuality ??= ExportQualities[1];
        set
        {
            if (SetField(ref _selectedExportQuality, value))
                SaveUserSettings();
        }
    }

    public IReadOnlyList<ExportEncoderOption> ExportEncoderOptions { get; } = new[]
    {
        new ExportEncoderOption("Auto (GPU if available)", VideoEncoders.Auto),
        new ExportEncoderOption("CPU (x264)", VideoEncoders.LibX264),
        new ExportEncoderOption("NVIDIA (NVENC)", VideoEncoders.Nvenc),
        new ExportEncoderOption("Intel (Quick Sync)", VideoEncoders.Qsv),
        new ExportEncoderOption("AMD (AMF)", VideoEncoders.Amf)
    };

    private ExportEncoderOption? _selectedExportEncoder;
    public ExportEncoderOption SelectedExportEncoder
    {
        get => _selectedExportEncoder ??= ExportEncoderOptions[0];
        set
        {
            if (SetField(ref _selectedExportEncoder, value))
                SaveUserSettings();
        }
    }

    private bool _normalizeLoudness;
    /// <summary>Bring exported audio to -14 LUFS (YouTube's playback level) with a peak limit.</summary>
    public bool NormalizeLoudness
    {
        get => _normalizeLoudness;
        set
        {
            if (SetField(ref _normalizeLoudness, value))
                SaveUserSettings();
        }
    }

    private bool _showSourceVideo = true;
    /// <summary>Overlay the original video picture-in-picture when exporting a song transcribed from video.</summary>
    public bool ShowSourceVideo
    {
        get => _showSourceVideo;
        set
        {
            if (SetField(ref _showSourceVideo, value))
                SaveUserSettings();
        }
    }

    public bool CanShowSourceVideo => Song?.SourceVideoPath != null && !IsExporting;

    private double _sourceVideoOffsetSeconds;
    /// <summary>
    /// Shifts the source video in time against the notes in exports: positive shows the footage
    /// later (it starts that many seconds after the notes), negative shows it earlier (skips the
    /// first seconds of the footage). Kept between -10 and +10 seconds.
    /// </summary>
    public double SourceVideoOffsetSeconds
    {
        get => _sourceVideoOffsetSeconds;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 2), -10.0, 10.0);
            if (SetField(ref _sourceVideoOffsetSeconds, clamped))
            {
                OnPropertyChanged(nameof(SourceVideoOffsetString));
                SaveUserSettings();
            }
        }
    }

    public string SourceVideoOffsetString => $"{SourceVideoOffsetSeconds:+0.00;-0.00;0.00}s";

    public IReadOnlyList<SourceVideoLayoutOption> SourceVideoLayouts { get; } = new[]
    {
        new SourceVideoLayoutOption("Picture in picture (corner)", OverlayVideoLayout.PictureInPicture),
        new SourceVideoLayoutOption("Full frame (behind the notes)", OverlayVideoLayout.FullFrame),
        new SourceVideoLayoutOption("Keyboard aligned (fit the footage)", OverlayVideoLayout.KeyboardAligned)
    };

    private SourceVideoLayoutOption? _selectedSourceVideoLayout;
    /// <summary>
    /// Where the source video sits in exports: a corner picture-in-picture, the full frame behind
    /// the notes, or keyboard aligned (the footage's own keyboard replaces the drawn one and the
    /// fit controls line it up with the notes).
    /// </summary>
    public SourceVideoLayoutOption SelectedSourceVideoLayout
    {
        get => _selectedSourceVideoLayout ??= SourceVideoLayouts[0];
        set
        {
            if (SetField(ref _selectedSourceVideoLayout, value ?? SourceVideoLayouts[0]))
            {
                OnPropertyChanged(nameof(CanFitSourceVideo));
                SaveUserSettings();
            }
        }
    }

    /// <summary>The fit controls only apply to the keyboard-aligned layout.</summary>
    public bool CanFitSourceVideo => CanShowSourceVideo && SelectedSourceVideoLayout.Layout == OverlayVideoLayout.KeyboardAligned;

    private double _sourceVideoFitX;
    /// <summary>Keyboard-aligned footage: moves the footage sideways, percent of the frame width (positive = right).</summary>
    public double SourceVideoFitX
    {
        get => _sourceVideoFitX;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 1), -100.0, 100.0);
            if (SetField(ref _sourceVideoFitX, clamped))
            {
                OnPropertyChanged(nameof(SourceVideoFitXString));
                SaveUserSettings();
            }
        }
    }

    public string SourceVideoFitXString => $"{SourceVideoFitX:+0.0;-0.0;0.0}%";

    private double _sourceVideoFitY;
    /// <summary>Keyboard-aligned footage: moves the footage up or down, percent of the frame height (positive = down).</summary>
    public double SourceVideoFitY
    {
        get => _sourceVideoFitY;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 1), -100.0, 100.0);
            if (SetField(ref _sourceVideoFitY, clamped))
            {
                OnPropertyChanged(nameof(SourceVideoFitYString));
                SaveUserSettings();
            }
        }
    }

    public string SourceVideoFitYString => $"{SourceVideoFitY:+0.0;-0.0;0.0}%";

    private double _sourceVideoFitScale = 1;
    /// <summary>Keyboard-aligned footage: zoom. 1 shows the footage covering the whole frame, 2 doubles it, 0.5 halves it.</summary>
    public double SourceVideoFitScale
    {
        get => _sourceVideoFitScale;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 2), 0.25, 3.0);
            if (SetField(ref _sourceVideoFitScale, clamped))
            {
                OnPropertyChanged(nameof(SourceVideoFitScaleString));
                SaveUserSettings();
            }
        }
    }

    public string SourceVideoFitScaleString => $"{SourceVideoFitScale:0.00}×";

    private double _sourceVideoRotationDegrees;
    /// <summary>Keyboard-aligned footage: rotation about the centre in degrees (positive turns the footage clockwise).</summary>
    public double SourceVideoRotationDegrees
    {
        get => _sourceVideoRotationDegrees;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 1), -45.0, 45.0);
            if (SetField(ref _sourceVideoRotationDegrees, clamped))
            {
                OnPropertyChanged(nameof(SourceVideoRotationString));
                SaveUserSettings();
            }
        }
    }

    public string SourceVideoRotationString => $"{SourceVideoRotationDegrees:+0.0;-0.0;0.0}°";

    private string? _soundFontPath;
    /// <summary>SoundFont chosen for piano sound, live and in exports. Null uses the built-in piano, if any.</summary>
    public string? SoundFontPath
    {
        get => _soundFontPath;
        private set
        {
            if (SetField(ref _soundFontPath, value))
            {
                OnPropertyChanged(nameof(SoundFontButtonText));
                OnPropertyChanged(nameof(SoundFontToolTip));
                SaveUserSettings();
                // Swap the piano of the open song right away; a recording is not affected.
                if (_playback.IsSynthesized)
                    SwitchPlaybackSource();
            }
        }
    }

    private bool HasChosenSoundFont => !string.IsNullOrWhiteSpace(SoundFontPath) && File.Exists(SoundFontPath);

    /// <summary>The user's SoundFont, else the piano SoundFont bundled with the app, else null.</summary>
    private string? EffectiveSoundFontPath => BundledSoundFont.Resolve(SoundFontPath);

    private bool HasSoundFont => EffectiveSoundFontPath != null;

    public string SoundFontButtonText => HasChosenSoundFont
        ? $"Piano Sound: {Path.GetFileNameWithoutExtension(SoundFontPath)}"
        : HasSoundFont ? "Piano Sound: built-in piano" : "Piano Sound: none";

    public string SoundFontToolTip => HasChosenSoundFont
        ? $"Piano sound, in the app and in exports, uses this SoundFont:\n{SoundFontPath}\nClick to change."
        : HasSoundFont
            ? "Piano sound, in the app and in exports, uses the piano SoundFont that comes with the app. Click to choose your own .sf2."
            : "Choose a piano SoundFont (.sf2) for better piano sound. Without one, the app plays the basic Windows synth and MIDI exports are silent.";

    public IReadOnlyList<ExportSoundOption> ExportSoundOptions { get; } = new[]
    {
        new ExportSoundOption("Original recording", UseOriginalAudio: true),
        new ExportSoundOption("Piano (SoundFont)", UseOriginalAudio: false)
    };

    private ExportSoundOption? _selectedExportSound;
    /// <summary>
    /// Soundtrack of exported videos for songs opened from audio or video. MIDI and sheet-music
    /// songs always use the piano SoundFont.
    /// </summary>
    public ExportSoundOption SelectedExportSound
    {
        get => _selectedExportSound ??= ExportSoundOptions[0];
        set
        {
            if (SetField(ref _selectedExportSound, value ?? ExportSoundOptions[0]))
                SaveUserSettings();
        }
    }

    public bool CanChooseExportSound => Song?.SourceType == SongSourceType.Audio;

    public IReadOnlyList<ExportHandsOption> ExportHandsOptions { get; } = new[]
    {
        new ExportHandsOption("Both hands", new[] { ExportHands.Both }),
        new ExportHandsOption("Right hand only", new[] { ExportHands.RightOnly }),
        new ExportHandsOption("Left hand only", new[] { ExportHands.LeftOnly }),
        new ExportHandsOption("All 3 (both, right, left)", new[] { ExportHands.Both, ExportHands.RightOnly, ExportHands.LeftOnly })
    };

    public IReadOnlyList<ExportClipOption> ExportClipOptions { get; } = new[]
    {
        new ExportClipOption("Full song", null),
        new ExportClipOption("Best 30 s clip", 30),
        new ExportClipOption("Best 60 s clip", 60),
        new ExportClipOption("Best 90 s clip", 90)
    };

    private ExportClipOption? _selectedExportClip;

    /// <summary>
    /// Export the whole song, or only the section the clip finder picks as the most interesting
    /// of the chosen length (dense chords, both hands, little silence).
    /// </summary>
    public ExportClipOption SelectedExportClip
    {
        get => _selectedExportClip ??= ExportClipOptions[0];
        set
        {
            if (SetField(ref _selectedExportClip, value ?? ExportClipOptions[0]))
            {
                OnPropertyChanged(nameof(ClipPreviewText));
                SaveUserSettings();
            }
        }
    }

    /// <summary>Which part of the current song the chosen clip option will export.</summary>
    public string ClipPreviewText
    {
        get
        {
            if (Song is not { Notes.Count: > 0 } song)
                return SelectedExportClip.TargetSeconds == null ? string.Empty : "Open a song to find its best clip.";
            if (SelectedExportClip.TargetSeconds is not { } target)
                return $"Whole song ({FormatTime(song.DurationSeconds)})";

            var clip = ShortsClipFinder.Find(song, target);
            return clip.DurationSeconds <= 0
                ? string.Empty
                : $"Exports {FormatTime(clip.StartSeconds)}–{FormatTime(clip.EndSeconds)} of {FormatTime(song.DurationSeconds)}";
        }
    }

    private ExportHandsOption? _selectedExportHands;
    /// <summary>Export both hands, one hand only, or a separate video for each.</summary>
    public ExportHandsOption SelectedExportHands
    {
        get => _selectedExportHands ??= ExportHandsOptions[0];
        set
        {
            if (SetField(ref _selectedExportHands, value ?? ExportHandsOptions[0]))
                SaveUserSettings();
        }
    }

    private ExportResolutionOption? _selectedExportResolution;
    public ExportResolutionOption SelectedExportResolution
    {
        get => _selectedExportResolution ??= ExportResolutions[0];
        set
        {
            if (SetField(ref _selectedExportResolution, value))
                SaveUserSettings();
        }
    }

    public RelayCommand OpenFileCommand { get; }
    public RelayCommand PlayPauseCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand SeekBackwardCommand { get; }
    public RelayCommand SeekForwardCommand { get; }
    public RelayCommand ExportCurrentCommand { get; }
    public RelayCommand SaveMidiCommand { get; }
    public RelayCommand SaveMusicXmlCommand { get; }
    public RelayCommand ExportAudioCommand { get; }
    public RelayCommand OpenBatchRenderCommand { get; }
    public RelayCommand ChooseSoundFontCommand { get; }
    public RelayCommand ChooseBackgroundCommand { get; }
    public RelayCommand ToggleAudioDetectionCommand { get; }
    public RelayCommand RefreshAudioDevicesCommand { get; }
    public RelayCommand ToggleMidiKeyboardCommand { get; }
    public RelayCommand RefreshMidiKeyboardsCommand { get; }
    public RelayCommand SetLoopStartCommand { get; }
    public RelayCommand SetLoopEndCommand { get; }
    public RelayCommand ClearLoopCommand { get; }
    public RelayCommand UndoNotesCommand { get; }
    public RelayCommand RedoNotesCommand { get; }
    public RelayCommand QuantizeNotesCommand { get; }
    public RelayCommand TransposeDownCommand { get; }
    public RelayCommand TransposeUpCommand { get; }
    public RelayCommand PickLeftHandColorCommand { get; }
    public RelayCommand PickRightHandColorCommand { get; }
    public RelayCommand SaveLookPresetCommand { get; }
    public RelayCommand DeleteLookPresetCommand { get; }
    public RelayCommand ResetLookCommand { get; }
    public RelayCommand ResetSourceVideoFitCommand { get; }
    public RelayCommand CheckForUpdatesCommand { get; }

    public event EventHandler? TimeAdvanced;

    public MainViewModel()
    {
        LoadUserSettings();
        _selectedQuantizeGrid = QuantizeGrids[2];

        OpenFileCommand = new RelayCommand(_ => OpenFile());
        PlayPauseCommand = new RelayCommand(_ => TogglePlayPause(), _ => Song != null && !IsAnalyzingAudio);
        StopCommand = new RelayCommand(_ => StopPlayback(), _ => Song != null && !IsAnalyzingAudio);
        SeekBackwardCommand = new RelayCommand(_ => SeekBy(-5), _ => Song != null && !IsAnalyzingAudio);
        SeekForwardCommand = new RelayCommand(_ => SeekBy(5), _ => Song != null && !IsAnalyzingAudio);
        ExportCurrentCommand = new RelayCommand(
            _ => ExportCurrentVideo(),
            _ => IsExporting || (Song is { Notes.Count: > 0 } && !IsAnalyzingAudio));
        SaveMidiCommand = new RelayCommand(
            _ => SaveMidi(),
            _ => Song is { Notes.Count: > 0 } && !IsAnalyzingAudio);
        SaveMusicXmlCommand = new RelayCommand(
            _ => SaveMusicXml(),
            _ => Song is { Notes.Count: > 0 } && !IsAnalyzingAudio);
        ExportAudioCommand = new RelayCommand(
            _ => ExportAudio(),
            _ => !IsExporting && !IsAnalyzingAudio &&
                 Song is { } exportSong &&
                 (exportSong.Notes.Count > 0 || exportSong.SourceType == SongSourceType.Audio));
        OpenBatchRenderCommand = new RelayCommand(
            _ => OpenBatchRenderWindow(),
            _ => !IsAnalyzingAudio);
        ChooseSoundFontCommand = new RelayCommand(
            _ => ChooseSoundFont(),
            _ => !IsExporting);
        ChooseBackgroundCommand = new RelayCommand(
            _ => ChooseBackground(),
            _ => !IsExporting);
        ToggleAudioDetectionCommand = new RelayCommand(
            _ => ToggleAudioDetection(),
            _ => IsListeningForAudio || (!IsAnalyzingAudio && SelectedAudioInputDevice != null));
        RefreshAudioDevicesCommand = new RelayCommand(
            _ => RefreshAudioInputDevices(),
            _ => !IsListeningForAudio && !IsAnalyzingAudio);
        ToggleMidiKeyboardCommand = new RelayCommand(
            _ => ToggleMidiKeyboard(),
            _ => IsListeningForMidiKeyboard || (!IsAnalyzingAudio && SelectedMidiKeyboardDevice != null));
        RefreshMidiKeyboardsCommand = new RelayCommand(
            _ => RefreshMidiKeyboardDevices(),
            _ => !IsListeningForMidiKeyboard && !IsAnalyzingAudio);
        SetLoopStartCommand = new RelayCommand(_ => SetLoopStart(), _ => Song != null);
        SetLoopEndCommand = new RelayCommand(_ => SetLoopEnd(), _ => Song != null);
        ClearLoopCommand = new RelayCommand(_ => ClearLoop(), _ => _practiceLoop.IsRangeSet || IsLoopEnabled);
        UndoNotesCommand = new RelayCommand(_ => UndoNoteEdit(), _ => _undoNotes.Count > 0);
        RedoNotesCommand = new RelayCommand(_ => RedoNoteEdit(), _ => _redoNotes.Count > 0);
        QuantizeNotesCommand = new RelayCommand(_ => QuantizeNotes(), _ => Song is { Notes.Count: > 0 } && !IsAnalyzingAudio);
        TransposeDownCommand = new RelayCommand(_ => TransposeSong(-1), _ => Song is { Notes.Count: > 0 } && !IsAnalyzingAudio);
        TransposeUpCommand = new RelayCommand(_ => TransposeSong(1), _ => Song is { Notes.Count: > 0 } && !IsAnalyzingAudio);
        PickLeftHandColorCommand = new RelayCommand(_ => PickHandColor(isRightHand: false));
        PickRightHandColorCommand = new RelayCommand(_ => PickHandColor(isRightHand: true));
        SaveLookPresetCommand = new RelayCommand(_ => SaveLookPreset());
        DeleteLookPresetCommand = new RelayCommand(_ => DeleteLookPreset(), _ => HasSelectedLookPreset);
        ResetLookCommand = new RelayCommand(_ => ResetLook());
        ResetSourceVideoFitCommand = new RelayCommand(_ => ResetSourceVideoFit());
        CheckForUpdatesCommand = new RelayCommand(_ => _ = CheckForUpdatesAsync());
        LoadLookPresets();
        LoadPracticeProgress();

        RefreshAudioInputDevices();
        RefreshMidiKeyboardDevices();

        _audioNoteDetector.PitchDetected += OnAudioPitchDetected;
        _audioNoteDetector.CaptureStopped += OnAudioCaptureStopped;
        _midiKeyboardListener.NotePressed += OnMidiKeyPressed;
        _midiKeyboardListener.NoteReleased += OnMidiKeyReleased;

        _uiTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / 60.0) // 60 fps redraw
        };
        _uiTimer.Tick += (_, _) => TickUi();
    }

    private void ToggleAudioDetection()
    {
        try
        {
            if (IsListeningForAudio)
            {
                _audioNoteDetector.Stop();
                IsListeningForAudio = false;
                DetectedPitch = null;
                InputLevel = 0;
                StatusText = GetIdleStatusText();
                return;
            }

            if (SelectedAudioInputDevice == null)
                return;

            RefreshAudioInputDevices();
            if (SelectedAudioInputDevice == null)
            {
                StatusText = "No microphone input was found.";
                return;
            }

            StopMidiKeyboard();

            _audioNoteDetector.Start(SelectedAudioInputDevice.DeviceNumber);
            IsListeningForAudio = true;
            _scoreTracker.Reset(Notes);
            _practiceAttemptRecorded = false;
            RaiseScoreChanged();
            StatusText = $"Listening on {SelectedAudioInputDevice.Name}.";
        }
        catch (Exception ex)
        {
            _audioNoteDetector.Stop();
            IsListeningForAudio = false;
            DetectedPitch = null;
            InputLevel = 0;
            MessageBox.Show($"Could not start audio detection:\n{ex.Message}", "Audio detection",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = "Audio detection could not be started.";
        }
    }

    private void RefreshAudioInputDevices()
    {
        try
        {
            var previousName = SelectedAudioInputDevice?.Name;
            var devices = AudioNoteDetector.GetInputDevices();

            AudioInputDevices.Clear();
            foreach (var device in devices)
                AudioInputDevices.Add(device);

            SelectedAudioInputDevice = AudioInputDevices.FirstOrDefault(d => d.Name == previousName)
                                       ?? AudioInputDevices.FirstOrDefault();
            StatusText = SelectedAudioInputDevice == null
                ? "No microphone input was found."
                : GetIdleStatusText();
            CommandManager.InvalidateRequerySuggested();
        }
        catch (Exception ex)
        {
            StatusText = $"Could not enumerate microphones: {ex.Message}";
        }
    }

    private void ToggleMidiKeyboard()
    {
        try
        {
            if (IsListeningForMidiKeyboard)
            {
                StopMidiKeyboard();
                StatusText = GetIdleStatusText();
                return;
            }

            RefreshMidiKeyboardDevices();
            if (SelectedMidiKeyboardDevice == null)
            {
                StatusText = "No MIDI keyboard was found.";
                return;
            }

            if (IsListeningForAudio)
            {
                _audioNoteDetector.Stop();
                IsListeningForAudio = false;
                DetectedPitch = null;
                InputLevel = 0;
            }

            _midiKeyboardListener.Start(SelectedMidiKeyboardDevice.DeviceNumber);
            _pressedMidiNotes.Clear();
            IsListeningForMidiKeyboard = true;
            _scoreTracker.Reset(Notes);
            _practiceAttemptRecorded = false;
            RaiseScoreChanged();
            MatchDebugDisplay = "--";
            StatusText = $"Listening on MIDI keyboard {SelectedMidiKeyboardDevice.Name}.";
        }
        catch (Exception ex)
        {
            _midiKeyboardListener.Stop();
            IsListeningForMidiKeyboard = false;
            _pressedMidiNotes.Clear();
            MessageBox.Show($"Could not start the MIDI keyboard:\n{ex.Message}", "MIDI keyboard",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = "MIDI keyboard could not be started.";
        }
    }

    private void StopMidiKeyboard()
    {
        if (!IsListeningForMidiKeyboard)
            return;

        _midiKeyboardListener.Stop();
        _pressedMidiNotes.Clear();
        IsListeningForMidiKeyboard = false;
        DetectedPitch = null;
        MatchDebugDisplay = "--";
    }

    private void RefreshMidiKeyboardDevices()
    {
        try
        {
            var previousName = SelectedMidiKeyboardDevice?.Name;
            var devices = MidiKeyboardListener.GetInputDevices();

            MidiKeyboardDevices.Clear();
            foreach (var device in devices)
                MidiKeyboardDevices.Add(device);

            SelectedMidiKeyboardDevice = MidiKeyboardDevices.FirstOrDefault(d => d.Name == previousName)
                                         ?? MidiKeyboardDevices.FirstOrDefault();
            CommandManager.InvalidateRequerySuggested();
        }
        catch (Exception ex)
        {
            StatusText = $"Could not enumerate MIDI keyboards: {ex.Message}";
        }

        try
        {
            var previousOutputName = SelectedMidiOutputDevice?.Name;
            var outputs = MidiGhostNoteOutput.GetOutputDevices();

            MidiOutputDevices.Clear();
            foreach (var device in outputs)
                MidiOutputDevices.Add(device);

            // Prefer the device chosen last time, then the keyboard being listened to, then the first.
            SelectedMidiOutputDevice = MidiOutputDevices.FirstOrDefault(d => d.Name == previousOutputName)
                                      ?? MidiOutputDevices.FirstOrDefault(d => d.Name == _savedMidiOutputDeviceName)
                                      ?? MidiOutputDevices.FirstOrDefault(d => d.Name == SelectedMidiKeyboardDevice?.Name)
                                      ?? MidiOutputDevices.FirstOrDefault();
        }
        catch (Exception)
        {
            // No MIDI output available: ghost notes stay off (the keyboard input still works).
            MidiOutputDevices.Clear();
        }
    }

    private void OnMidiKeyPressed(object? sender, MidiKeyEventArgs e)
    {
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (!IsListeningForMidiKeyboard)
                return;

            _pressedMidiNotes.Add(e.NoteNumber);
            var pitch = CreateKeyboardPitch(e.NoteNumber);
            DetectedPitch = pitch;
            InputLevel = Math.Clamp(e.Velocity / 127.0, 0.0, 1.0);
            MatchDebugDisplay = MatchKeyboardNote(pitch);
            StatusText = $"Keyboard: {pitch.NoteName} (velocity {e.Velocity}).";
        });
    }

    private void OnMidiKeyReleased(object? sender, MidiKeyEventArgs e)
    {
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (!IsListeningForMidiKeyboard)
                return;

            _pressedMidiNotes.Remove(e.NoteNumber);
            if (_pressedMidiNotes.Count > 0)
                return;

            DetectedPitch = null;
            InputLevel = 0;
        });
    }

    /// <summary>A MIDI key press expressed as an exact pitch, so the Detected badges show it.</summary>
    private static PitchDetectionResult CreateKeyboardPitch(int noteNumber) => new()
    {
        FrequencyHz = 440.0 * Math.Pow(2.0, (noteNumber - 69) / 12.0),
        MidiNoteNumber = noteNumber,
        Confidence = 1.0
    };

    private string MatchKeyboardNote(PitchDetectionResult pitch)
    {
        if (Song == null)
            return $"{pitch.NoteName} pressed";

        // A MIDI keyboard is already in time with playback (no microphone or audio path delay).
        var hitTime = Math.Clamp(CurrentTime, 0, Song.DurationSeconds);
        var match = _scoreTracker.MatchNote(pitch.MidiNoteNumber, hitTime, TimingToleranceMs / 1000.0);
        if (match == null)
            return $"{pitch.NoteName} no match at {FormatTime(hitTime)}";

        RaiseScoreChanged();
        CheckWaitComplete();
        return $"{pitch.NoteName} matched {FormatSignedMilliseconds(match.Value.DeltaSeconds)}";
    }

    private void OnAudioPitchDetected(object? sender, AudioPitchDetectedEventArgs e)
    {
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            DetectedPitch = e.Pitch;
            InputLevel = Math.Clamp(e.InputLevel * 4.0, 0.0, 1.0);
            MatchDebugDisplay = e.IsOnset && e.Pitch != null
                ? MatchDetectedOnset(e.Pitch, e.InputLatency.TotalSeconds)
                : GetRealtimeDebugText(e.Pitch);

            if (IsListeningForAudio && e.Pitch != null)
            {
                var triggerText = e.IsOnset ? "onset" : "sustain";
                StatusText = $"Detected {e.Pitch.NoteName} {triggerText}: {DetectedTuningDisplay.ToLowerInvariant()} " +
                             $"({e.Pitch.CentsOffset:+0;-0;0} cents).";
            }
        });
    }

    private void OnAudioCaptureStopped(object? sender, AudioCaptureStoppedEventArgs e)
    {
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            IsListeningForAudio = false;
            DetectedPitch = null;
            InputLevel = 0;
            MatchDebugDisplay = "--";

            if (e.Error == null)
            {
                StatusText = GetIdleStatusText();
                return;
            }

            StatusText = $"Microphone stopped: {e.Error.Message}";
            MessageBox.Show($"Microphone capture stopped:\n{e.Error.Message}", "Audio detection",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        });
    }

    private async void OpenFile()
    {
        if (_audioTranscriptionCts != null)
        {
            _audioTranscriptionCts.Cancel();
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = $"All supported files|*.mid;*.midi;{AudioPatterns};{VideoPatterns};{SheetMusicPatterns}|" +
                     "MIDI files (*.mid;*.midi)|*.mid;*.midi|" +
                     $"Audio files|{AudioPatterns}|" +
                     $"Video files|{VideoPatterns}|" +
                     $"Sheet music (MusicXML, picture, PDF)|{SheetMusicPatterns}|All files (*.*)|*.*",
            Title = "Open MIDI, audio, video, or sheet music"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            if (IsListeningForAudio)
            {
                _audioNoteDetector.Stop();
                IsListeningForAudio = false;
                DetectedPitch = null;
                InputLevel = 0;
            }

            StopMidiKeyboard();

            if (IsMidiFile(dialog.FileName))
            {
                LoadSong(MidiLoader.Load(dialog.FileName));
                return;
            }

            if (MusicXmlLoader.IsMusicXmlFile(dialog.FileName))
            {
                await LoadSheetMusicAsync(new[] { dialog.FileName }, dialog.FileName, savedScores: 0);
                return;
            }

            if (IsPlaying)
            {
                _playback.Pause();
                _uiTimer.Stop();
                IsPlaying = false;
            }

            using var cancellation = new CancellationTokenSource();
            _audioTranscriptionCts = cancellation;
            IsAnalyzingAudio = true;

            if (AudiverisRunner.IsSheetMusicImage(dialog.FileName))
            {
                await RecognizeSheetMusicAsync(dialog.FileName, cancellation.Token);
                return;
            }

            var audioPath = dialog.FileName;
            string? extractedAudioPath = null;
            if (MediaAudioExtractor.IsVideoFile(dialog.FileName))
            {
                StatusText = $"Extracting audio from {Path.GetFileName(dialog.FileName)}...";
                extractedAudioPath = await MediaAudioExtractor.ExtractToWavAsync(
                    dialog.FileName, cancellationToken: cancellation.Token);
                audioPath = extractedAudioPath;
            }

            MidiSong song;
            try
            {
                var fileName = Path.GetFileName(dialog.FileName);
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                var timeLeft = new TimeLeftEstimator();
                TaskProgress = 0;
                var progress = new Progress<double>(value =>
                {
                    if (cancellation.IsCancellationRequested)
                        return;

                    TaskProgress = value;
                    var secondsLeft = timeLeft.Report(value, stopwatch.Elapsed.TotalSeconds);
                    StatusText = $"Analyzing {fileName}: {value:P0}{FormatTimeLeft(secondsLeft)}";
                });
                var transcriber = GetTranscriptionEngine();
                song = await Task.Run(() =>
                    transcriber.Transcribe(audioPath, progress, cancellation.Token));
                if (extractedAudioPath != null)
                    song = song.WithSourceVideo(dialog.FileName);
                LoadSong(song, extractedAudioPath);
                StatusText = $"{song.FileName}: {song.Notes.Count} notes ({transcriber.DisplayName})";
            }
            catch
            {
                MediaAudioExtractor.DeleteExtractedAudio(extractedAudioPath);
                throw;
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = GetIdleStatusText();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not load file:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = GetIdleStatusText();
        }
        finally
        {
            _audioTranscriptionCts = null;
            IsAnalyzingAudio = false;
            TaskProgress = null;
        }
    }

    /// <summary>Converts MusicXML to a temp MIDI file and loads it like any MIDI song.</summary>
    private async Task LoadSheetMusicAsync(IReadOnlyList<string> scorePaths, string sourcePath, int savedScores)
    {
        StatusText = $"Reading notes from {Path.GetFileName(sourcePath)}...";
        var midiPath = SheetMusicImporter.CreateTempMidiPath(sourcePath);
        MidiSong song;
        try
        {
            song = await Task.Run(() => SheetMusicImporter.ImportToMidi(scorePaths, midiPath));
            LoadSong(song, midiPath);
        }
        catch
        {
            MediaAudioExtractor.DeleteExtractedAudio(midiPath);
            throw;
        }

        StatusText = $"{song.FileName}: {song.Notes.Count} notes from sheet music, {song.DurationSeconds:0.0}s" +
                     (savedScores > 0
                         ? ". The recognized score was saved next to the picture so you can fix mistakes in MuseScore."
                         : string.Empty);
    }

    /// <summary>Runs Audiveris on a picture/PDF of sheet music, then loads the recognized score.</summary>
    private async Task RecognizeSheetMusicAsync(string imagePath, CancellationToken cancellationToken)
    {
        var audiveris = AudiverisRunner.FindExecutable(_audiverisPath) ?? LocateAudiveris();
        if (audiveris == null)
        {
            StatusText = "Reading sheet music needs Audiveris.";
            return;
        }

        if (_audiverisPath != audiveris)
        {
            _audiverisPath = audiveris;
            SaveUserSettings();
        }

        var name = Path.GetFileName(imagePath);
        var workFolder = Path.Combine(Path.GetTempPath(), "SeeMusicClone", Guid.NewGuid().ToString("N"));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var elapsedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        elapsedTimer.Tick += (_, _) =>
            StatusText = $"Reading sheet music in {name}: {stopwatch.Elapsed:m\\:ss} (about 30 s per page)";
        StatusText = $"Reading sheet music in {name} (about 30 s per page)...";
        elapsedTimer.Start();

        try
        {
            var scores = await AudiverisRunner.RecognizeAsync(imagePath, audiveris, workFolder, cancellationToken);
            elapsedTimer.Stop();
            int saved = SaveRecognizedScores(scores, imagePath);
            await LoadSheetMusicAsync(scores, imagePath, saved);
        }
        finally
        {
            elapsedTimer.Stop();
            try
            {
                if (Directory.Exists(workFolder))
                    Directory.Delete(workFolder, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Copies the recognized MusicXML next to the picture (never overwriting) so wrong notes can be
    /// fixed in a notation editor and the corrected score opened again. Returns how many were saved.
    /// </summary>
    private static int SaveRecognizedScores(IReadOnlyList<string> scores, string imagePath)
    {
        var folder = Path.GetDirectoryName(imagePath);
        if (string.IsNullOrWhiteSpace(folder))
            return 0;

        int saved = 0;
        foreach (var score in scores)
        {
            try
            {
                var target = Path.Combine(folder, Path.GetFileName(score));
                if (File.Exists(target))
                    continue;
                File.Copy(score, target);
                saved++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return saved;
    }

    private static string? LocateAudiveris()
    {
        var answer = MessageBox.Show(
            "Reading notes from a picture or PDF needs Audiveris, a free sheet-music reader.\n\n" +
            "Install it from https://audiveris.github.io (it also needs Java), then open the picture again.\n\n" +
            "Already installed somewhere else? Click Yes to locate Audiveris.exe.",
            "Audiveris needed",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes)
            return null;

        var dialog = new OpenFileDialog
        {
            Filter = "Audiveris (Audiveris.exe, Audiveris.bat)|Audiveris.exe;Audiveris.bat;audiveris.bat|Programs (*.exe;*.bat)|*.exe;*.bat",
            Title = "Locate Audiveris"
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void LoadSong(MidiSong song, string? tempSongFilePath = null)
    {
        // Left/right colours follow the hands, not a fixed split at middle C.
        song = HandAssigner.Apply(song);

        _playback.Stop();
        _uiTimer.Stop();
        IsPlaying = false;
        CancelWaitForKeys();
        Song = song;
        LoadPlayback();

        // The old temp file is no longer open once playback has loaded the new song.
        if (_tempSongFilePath != tempSongFilePath)
            MediaAudioExtractor.DeleteExtractedAudio(_tempSongFilePath);
        _tempSongFilePath = tempSongFilePath;

        if (IsPlayingRecording)
            PlaybackSpeed = 1.0;
        else
            _playback.Speed = PlaybackSpeed;

        SetCurrentTime(0);
        StatusText = $"Loaded {song.FileName} — {song.Notes.Count} notes, {song.DurationSeconds:0.0}s";
        if (_playback.SoundFontError is { } soundFontError)
            StatusText += $" (piano SoundFont failed, using the Windows synth: {soundFontError})";
        OnPropertyChanged(nameof(Notes));
        _scoreTracker.Reset(song.Notes);
        _practiceAttemptRecorded = false;
        RaiseScoreChanged();
        RaisePracticeBestChanged();
        _ghostNotes.Clear();
        _practiceLoop.Clear();
        IsLoopEnabled = false;
        RaiseLoopChanged();
        _notesEdited = false;
        _undoNotes.Clear();
        _redoNotes.Clear();
        CommandManager.InvalidateRequerySuggested();
        VideoTitle = Path.GetFileNameWithoutExtension(song.FileName);
    }

    /// <summary>Loads the song's sound: its file, or its notes as piano when "Piano sound" is on.</summary>
    private void LoadPlayback()
    {
        if (Song == null) return;
        _playback.SoundFontPath = EffectiveSoundFontPath;
        // Edited notes, or a recording heard as piano, play from the notes rather than the file.
        if (_notesEdited || (Song.SourceType == SongSourceType.Audio && PlayPianoSound))
            _playback.LoadNotes(Song.Notes, sustainPedal: Song.SustainPedal);
        else
            _playback.Load(Song.FilePath);
    }

    /// <summary>Swaps recording and piano sound mid-song, keeping the position and play state.</summary>
    private void SwitchPlaybackSource()
    {
        bool wasPlaying = IsPlaying;
        double position = CurrentTime;
        _playback.Stop();
        LoadPlayback();
        if (IsPlayingRecording)
            PlaybackSpeed = 1.0;
        _playback.Speed = PlaybackSpeed;
        _playback.CurrentTimeSeconds = position;
        if (wasPlaying)
            _playback.Play();
    }

    private void TogglePlayPause()
    {
        if (Song == null) return;

        if (IsPlaying)
        {
            CancelWaitForKeys();
            _playback.Pause();
            _uiTimer.Stop();
            IsPlaying = false;
            _ghostNotes.Clear();
        }
        else
        {
            CancelWaitForKeys();
            if (CurrentTime >= Song.DurationSeconds - 0.01)
                SeekTo(0);

            _playback.Play();
            _uiTimer.Start();
            IsPlaying = true;
        }
    }

    // Stop keeps the current position so Play continues from where it stopped.
    private void StopPlayback()
    {
        if (!IsPlaying) return;

        CancelWaitForKeys();
        _playback.Pause();
        _uiTimer.Stop();
        IsPlaying = false;
        _ghostNotes.Clear();
        SetCurrentTime(_playback.CurrentTimeSeconds);
    }

    private void TickUi()
    {
        SetCurrentTime(_playback.CurrentTimeSeconds);
        TimeAdvanced?.Invoke(this, EventArgs.Empty);

        if (IsListeningForAudio || IsListeningForMidiKeyboard)
        {
            // The microphone path is scored against the visual (audio-offset) clock; a MIDI
            // keyboard hears the app's own playback, so it is scored against the playback clock.
            var scoreTime = IsListeningForMidiKeyboard ? CurrentTime : VisualTime;
            _scoreTracker.AdvanceTime(scoreTime, TimingToleranceMs / 1000.0);
            RaiseScoreChanged();
            RecordPracticeAttemptIfNeeded();
        }

        if (IsPlaying && _practiceLoop.ReachedEnd(CurrentTime))
            JumpToLoopStart();

        if (IsPlaying && WaitForKeys && (IsListeningForMidiKeyboard || IsListeningForAudio))
            PauseForNextNote();

        UpdateGhostNotes();

        if (Song != null && CurrentTime >= Song.DurationSeconds)
        {
            _uiTimer.Stop();
            IsPlaying = false;
            _ghostNotes.Clear();
        }
    }

    /// <summary>
    /// Ghost notes: lights the keys of the notes coming up on the MIDI output device. A note's key
    /// lights 1.5 seconds before the note starts, stays lit while it sounds and goes dark once the
    /// player has hit it (or the song moves past it).
    /// </summary>
    private void UpdateGhostNotes()
    {
        if (!ShowGhostNotes || Song is not { } song || SelectedMidiOutputDevice is not { } output)
        {
            _ghostNotes.Close();
            return;
        }

        if (!_ghostNotes.IsOpen)
        {
            try
            {
                _ghostNotes.Open(output.DeviceNumber);
            }
            catch (Exception ex)
            {
                ShowGhostNotes = false; // do not retry every frame; the user can turn it on again
                StatusText = $"Could not open MIDI output '{output.Name}': {ex.Message} Ghost notes are off.";
                return;
            }
        }

        var pending = new List<PianoNote>(song.Notes.Count);
        foreach (var note in song.Notes)
        {
            if (!_scoreTracker.Judgements.TryGetValue(note, out var judgement) || judgement != NoteJudgement.Hit)
                pending.Add(note);
        }

        _ghostNotes.Show(GhostNotePreview.LitNotesAt(pending, CurrentTime));
    }

    private void ChooseBackground()
    {
        bool addToCurrent = false;
        if (BackgroundImagePaths.Count > 0)
        {
            var answer = MessageBox.Show(
                $"Current backgrounds ({BackgroundImagePaths.Count}):\n" +
                string.Join("\n", BackgroundImagePaths.Select((p, i) => $"{i + 1}. {Path.GetFileName(p)}")) +
                "\n\nYes = add more pictures\nNo = remove all\nCancel = keep as is\n\n" +
                "(To replace them, choose No, then click again.)",
                "Backgrounds", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel)
                return;
            if (answer == MessageBoxResult.No)
            {
                BackgroundImagePaths = Array.Empty<string>();
                StatusText = "Backgrounds removed.";
                return;
            }

            addToCurrent = true;
        }

        var dialog = new OpenFileDialog
        {
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files (*.*)|*.*",
            Title = "Choose background pictures (hold Ctrl or Shift to pick several)",
            Multiselect = true
        };
        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0)
            return;

        // Picked files come back in no useful order; sort by name so "1.jpg, 2.jpg..." play in order.
        var picked = dialog.FileNames.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);
        BackgroundImagePaths = (addToCurrent ? BackgroundImagePaths.Concat(picked) : picked)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        StatusText = BackgroundImagePaths.Count == 1
            ? $"Background: {Path.GetFileName(BackgroundImagePaths[0])} (dimmed so notes stay readable)."
            : $"{BackgroundImagePaths.Count} backgrounds: the live view and exports switch between them across the song.";
    }

    private void ChooseSoundFont()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "SoundFont (*.sf2)|*.sf2|All files (*.*)|*.*",
            Title = "Choose a piano SoundFont"
        };
        if (HasChosenSoundFont)
            dialog.InitialDirectory = Path.GetDirectoryName(SoundFontPath);

        if (dialog.ShowDialog() == true)
        {
            SoundFontPath = dialog.FileName;
            StatusText = _playback.SoundFontError is { } error
                ? $"Could not play {Path.GetFileName(dialog.FileName)}, using the Windows synth: {error}"
                : $"Piano sound will use {Path.GetFileName(dialog.FileName)}.";
        }
    }

    private void OpenBatchRenderWindow()
    {
        var window = new Views.BatchRenderWindow(
            EffectiveSoundFontPath,
            SelectedExportFps,
            SelectedExportQuality.Crf,
            SelectedExportQuality.Preset,
            new Views.BatchLook(
                ShowEffects,
                FitKeyboardToSong,
                ShowChordNames,
                ShowDifficulty,
                BackgroundImagePaths,
                string.IsNullOrWhiteSpace(WatermarkText) ? null : WatermarkText.Trim(),
                (LeftHandColor.R, LeftHandColor.G, LeftHandColor.B),
                (RightHandColor.R, RightHandColor.G, RightHandColor.B),
                SelectedNoteLabelStyle.Style,
                ShowFingerNumbers,
                ShowSheetMusicInVideo,
                SelectedParticleStyle.Style,
                SelectedParticleAmount.Amount,
                ShowLedStrip,
                SelectedNoteShape.Shape,
                Perspective,
                ShowHands));
        window.Owner = Application.Current.MainWindow;
        window.ShowDialog();
    }

    private bool _isExporting;
    private bool IsExporting
    {
        get => _isExporting;
        set
        {
            if (SetField(ref _isExporting, value))
            {
                OnPropertyChanged(nameof(ExportButtonText));
                OnPropertyChanged(nameof(CanShowSourceVideo));
                OnPropertyChanged(nameof(CanFitSourceVideo));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private CancellationTokenSource? _exportCts;

    public string ExportButtonText => IsExporting ? "Cancel Export" : "Export Video";

    private async void ExportCurrentVideo()
    {
        if (IsExporting)
        {
            _exportCts?.Cancel();
            StatusText = "Cancelling export...";
            return;
        }

        if (Song is not { Notes.Count: > 0 } songToExport) return;

        bool exportPianoSound = songToExport.SourceType == SongSourceType.Audio && !SelectedExportSound.UseOriginalAudio;
        if (exportPianoSound && !HasSoundFont)
        {
            var answer = MessageBox.Show(
                "Exporting with piano sound needs a piano SoundFont (.sf2) file.\n\n" +
                "Yes = choose a SoundFont now and export with piano sound\n" +
                "No = export with the original recording\n" +
                "Cancel = don't export",
                "Piano sound needs a SoundFont",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) return;
            if (answer == MessageBoxResult.Yes)
            {
                ChooseSoundFont();
                if (!HasSoundFont) return;
            }
        }

        var dialog = new SaveFileDialog
        {
            Filter = "MP4 video (*.mp4)|*.mp4|All files (*.*)|*.*",
            Title = "Export falling notes as video",
            FileName = $"{Path.GetFileNameWithoutExtension(songToExport.FileName)}.mp4",
            DefaultExt = ".mp4",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true) return;

        IsExporting = true;
        StatusText = "Exporting video...";

        var outputFolder = Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
        var options = CreateExportOptions(songToExport, exportPianoSound, outputFolder, out var clip);

        var progress = new Progress<BatchRenderProgress>(p =>
        {
            if (_exportCts?.IsCancellationRequested == true)
                return;

            TaskProgress = p.FractionComplete;
            StatusText = p.ErrorMessage != null
                ? $"Export failed: {p.ErrorMessage}"
                : p.Stage != null
                    ? $"Exporting {p.FileName}: {p.Stage}..."
                    : $"Exporting {p.FileName}: {p.FractionComplete:P0}{FormatTimeLeft(p.EstimatedSecondsRemaining)}";
        });

        using var cancellation = new CancellationTokenSource();
        _exportCts = cancellation;
        try
        {
            var renderer = new BatchRenderer();
            var token = cancellation.Token;
            var exported = new List<string>();
            foreach (var hands in SelectedExportHands.Videos)
            {
                if (hands != ExportHands.Both && BatchRenderer.SelectHands(songToExport, hands).Notes.Count == 0)
                    continue; // e.g. a melody with no left-hand notes: nothing to show

                var suffix = ExportHandsOption.GetSuffix(hands);
                var outputPath = Path.Combine(
                    Path.GetDirectoryName(dialog.FileName) ?? string.Empty,
                    Path.GetFileNameWithoutExtension(dialog.FileName) + suffix + Path.GetExtension(dialog.FileName));
                options.Hands = hands;
                options.TitleText = string.IsNullOrWhiteSpace(VideoTitle) ? VideoTitle : VideoTitle + suffix;
                await Task.Run(() => renderer.RenderSongAsync(songToExport, outputPath, options, progress, token));
                exported.Add(Path.GetFileName(outputPath));
            }

            var clipNote = clip is { DurationSeconds: > 0 } c
                ? $" (clip {FormatTime(c.StartSeconds)}–{FormatTime(c.EndSeconds)})"
                : string.Empty;
            StatusText = exported.Count == 0
                ? "Nothing exported: the song has no notes for that hand."
                : $"Exported {string.Join(", ", exported)}{clipNote}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Export cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = "Export failed.";
            MessageBox.Show($"Export failed:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _exportCts = null;
            IsExporting = false;
            TaskProgress = null;
        }
    }

    private static string FormatTimeLeft(double? seconds)
    {
        if (seconds is not { } s)
            return string.Empty;

        var time = TimeSpan.FromSeconds(Math.Ceiling(s));
        return time.TotalHours >= 1
            ? $" — about {(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00} left"
            : $" — about {time.Minutes}:{time.Seconds:00} left";
    }

    /// <summary>The export choices shared by the video and audio exports, with the clip applied.</summary>
    private BatchRenderOptions CreateExportOptions(
        MidiSong songToExport, bool exportPianoSound, string outputFolder, out ShortsClip? clip)
    {
        var options = new BatchRenderOptions
        {
            Width = SelectedExportResolution.Width,
            Height = SelectedExportResolution.Height,
            Fps = SelectedExportFps,
            Crf = SelectedExportQuality.Crf,
            VideoPreset = SelectedExportQuality.Preset,
            VideoEncoder = SelectedExportEncoder.Value,
            NormalizeLoudness = NormalizeLoudness,
            NoteSpeedPixelsPerSecond = NoteSpeed,
            OutputFolder = outputFolder,
            LeftHandColor = (LeftHandColor.R, LeftHandColor.G, LeftHandColor.B),
            RightHandColor = (RightHandColor.R, RightHandColor.G, RightHandColor.B),
            ShowTitleCard = !string.IsNullOrWhiteSpace(VideoTitle),
            TitleText = VideoTitle,
            NoteLabelStyle = SelectedNoteLabelStyle.Style,
            ShowFingerNumbers = ShowFingerNumbers,
            FitKeyboardToNotes = FitKeyboardToSong,
            ShowChordNames = ShowChordNames,
            ShowDifficulty = ShowDifficulty,
            ShowEffects = ShowEffects,
            ShowSheetMusicInVideo = ShowSheetMusicInVideo,
            Particles = SelectedParticleStyle.Style,
            ParticleAmount = SelectedParticleAmount.Amount,
            ShowLedStrip = ShowLedStrip,
            NoteShape = SelectedNoteShape.Shape,
            Perspective = Perspective,
            ShowHands = ShowHands,
            BackgroundImagePaths = BackgroundImagePaths,
            WatermarkText = string.IsNullOrWhiteSpace(WatermarkText) ? null : WatermarkText.Trim(),
            // Transcribed songs keep their original audio (or the video's soundtrack) in the MP4.
            // With export sound "Piano (SoundFont)" they get the notes synthesized instead.
            AudioPath = songToExport.SourceType == SongSourceType.Audio && !(exportPianoSound && HasSoundFont)
                ? songToExport.FilePath
                : null,
            // MIDI songs get a synthesized soundtrack (chosen SoundFont, else the bundled piano).
            SoundFontPath = EffectiveSoundFontPath,
            OverlayVideoPath = ShowSourceVideo && File.Exists(songToExport.SourceVideoPath)
                ? songToExport.SourceVideoPath
                : null,
            OverlayVideoOffsetSeconds = SourceVideoOffsetSeconds,
            OverlayVideoLayout = SelectedSourceVideoLayout.Layout,
            OverlayVideoFit = new OverlayVideoFit(SourceVideoFitX, SourceVideoFitY, SourceVideoFitScale, SourceVideoRotationDegrees)
        };

        clip = null;
        if (SelectedExportClip.TargetSeconds is { } targetSeconds)
        {
            clip = ShortsClipFinder.Find(songToExport, targetSeconds);
            options.ClipStartSeconds = clip.StartSeconds;
            options.ClipLengthSeconds = clip.DurationSeconds;
        }

        return options;
    }

    private async void ExportAudio()
    {
        if (Song is not { } songToExport || IsExporting)
            return;

        bool hasRecording = songToExport.SourceType == SongSourceType.Audio;
        if (songToExport.Notes.Count == 0 && !hasRecording)
            return;

        bool exportPianoSound = hasRecording && !SelectedExportSound.UseOriginalAudio;
        if (exportPianoSound && !HasSoundFont)
        {
            var answer = MessageBox.Show(
                "Exporting with piano sound needs a piano SoundFont (.sf2) file.\n\n" +
                "Yes = choose a SoundFont now and export with piano sound\n" +
                "No = export with the original recording\n" +
                "Cancel = don't export",
                "Piano sound needs a SoundFont",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) return;
            if (answer == MessageBoxResult.Yes)
            {
                ChooseSoundFont();
                if (!HasSoundFont) return;
            }
        }

        var dialog = new SaveFileDialog
        {
            Filter = "MP3 audio (*.mp3)|*.mp3|WAV audio (*.wav)|*.wav",
            Title = "Export the soundtrack as audio",
            FileName = $"{Path.GetFileNameWithoutExtension(songToExport.FileName)}.mp3",
            DefaultExt = ".mp3",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true) return;

        var options = CreateExportOptions(
            songToExport, exportPianoSound, Path.GetDirectoryName(dialog.FileName) ?? string.Empty, out var clip);
        options.AudioPath = hasRecording && !(exportPianoSound && HasSoundFont) ? songToExport.FilePath : null;

        IsExporting = true;
        StatusText = "Exporting audio...";
        using var cancellation = new CancellationTokenSource();
        _exportCts = cancellation;
        try
        {
            var exporter = new AudioExporter();
            await exporter.ExportAsync(songToExport, dialog.FileName, options, cancellation.Token);
            var clipNote = clip is { DurationSeconds: > 0 } c
                ? $" (clip {FormatTime(c.StartSeconds)}–{FormatTime(c.EndSeconds)})"
                : string.Empty;
            StatusText = $"Exported audio to {Path.GetFileName(dialog.FileName)}{clipNote}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Audio export cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = "Audio export failed.";
            MessageBox.Show($"Could not export audio:\n{ex.Message}", "Export audio",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _exportCts = null;
            IsExporting = false;
        }
    }

    private void SaveMidi()
    {
        if (Song is not { Notes.Count: > 0 } song)
            return;

        var dialog = new SaveFileDialog
        {
            Filter = "MIDI file (*.mid)|*.mid|All files (*.*)|*.*",
            Title = "Save notes as MIDI",
            FileName = $"{Path.GetFileNameWithoutExtension(song.FileName)}.mid",
            DefaultExt = ".mid",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            MidiWriter.Write(song, dialog.FileName);
            StatusText = $"Saved {song.Notes.Count} notes to {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save MIDI file:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = GetIdleStatusText();
        }
    }

    private void SaveMusicXml()
    {
        if (Song is not { Notes.Count: > 0 } song)
            return;

        var dialog = new SaveFileDialog
        {
            Filter = "MusicXML score (*.musicxml)|*.musicxml|All files (*.*)|*.*",
            Title = "Save notes as a MusicXML score",
            FileName = $"{Path.GetFileNameWithoutExtension(song.FileName)}.musicxml",
            DefaultExt = ".musicxml",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            MusicXmlWriter.WriteToFile(song, dialog.FileName);
            StatusText = $"Saved {song.Notes.Count} notes to {Path.GetFileName(dialog.FileName)} (open it in MuseScore or print it)";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save the MusicXML score:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText = GetIdleStatusText();
        }
    }

    private ITranscriptionEngine GetTranscriptionEngine()
    {
        if (SelectedTranscriptionMode.Mode == TranscriptionMode.Melody)
            return _melodyTranscriber;

        if (SelectedTranscriptionMode.Mode == TranscriptionMode.PianoTranskun)
        {
            if (_transkunTranscriber == null || _transkunTranscriber.UseDirectMl != UseGpuTranscription)
            {
                _transkunTranscriber?.Dispose();
                _transkunTranscriber = new TranskunTranscriber(useDirectMl: UseGpuTranscription);
            }
            return _transkunTranscriber;
        }

        var piano = _pianoTranscriber ??= new BasicPitchTranscriber();
        piano.Options = piano.Options with
        {
            OnsetThreshold = OnsetThreshold,
            FrameThreshold = FrameThreshold,
            MinimumNoteLengthMilliseconds = MinimumNoteLengthMs,
            SuppressOvertones = CleanUpPianoNotes
        };
        return piano;
    }

    private async Task CheckForUpdatesAsync()
    {
        var current = CurrentAppVersion();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UpdateChecker.ReleasesApiUrl);
            request.Headers.UserAgent.ParseAdd("SeeMusicClone");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await UpdateHttp.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                MessageBox.Show(
                    $"GitHub answered {(int)response.StatusCode}. Check your connection and try again.",
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var json = await response.Content.ReadAsStringAsync();
            var result = UpdateChecker.Evaluate(current, json);
            if (result.Status == UpdateStatus.Available && result.ReleaseUrl is not null)
            {
                var answer = MessageBox.Show(
                    $"{result.Message}\n\nOpen the release page to download it?",
                    "Check for updates", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (answer == MessageBoxResult.Yes)
                {
                    Process.Start(new ProcessStartInfo(result.ReleaseUrl) { UseShellExecute = true });
                }
                return;
            }
            MessageBox.Show(
                result.Message, "Check for updates", MessageBoxButton.OK,
                result.Status == UpdateStatus.UpToDate ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            MessageBox.Show(
                $"Could not check for updates. Check your connection and try again.\n\n{ex.Message}",
                "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string CurrentAppVersion()
    {
        var assembly = typeof(MainViewModel).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
               ?? assembly.GetName().Version?.ToString(3)
               ?? "0.0.0";
    }

    public void Dispose()
    {
        _audioTranscriptionCts?.Cancel();
        _exportCts?.Cancel();
        _uiTimer.Stop();
        _audioNoteDetector.PitchDetected -= OnAudioPitchDetected;
        _audioNoteDetector.CaptureStopped -= OnAudioCaptureStopped;
        _audioNoteDetector.Dispose();
        _midiKeyboardListener.NotePressed -= OnMidiKeyPressed;
        _midiKeyboardListener.NoteReleased -= OnMidiKeyReleased;
        _midiKeyboardListener.Dispose();
        _ghostNotes.Dispose();
        _pianoTranscriber?.Dispose();
        _transkunTranscriber?.Dispose();
        _playback.Dispose();
        MediaAudioExtractor.DeleteExtractedAudio(_tempSongFilePath);
        _tempSongFilePath = null;
    }

    private void SeekTo(double seconds)
    {
        if (Song == null)
        {
            SetCurrentTime(0);
            return;
        }

        var clampedSeconds = Math.Clamp(seconds, 0, Song.DurationSeconds);
        CancelWaitForKeys();
        _playback.CurrentTimeSeconds = clampedSeconds;
        SetCurrentTime(clampedSeconds);
        TimeAdvanced?.Invoke(this, EventArgs.Empty);
    }

    private void SeekBy(double seconds)
    {
        SeekTo(CurrentTime + seconds);
    }

    private void SetCurrentTime(double seconds)
    {
        if (SetField(ref _currentTime, seconds, nameof(CurrentTime)))
        {
            OnPropertyChanged(nameof(CurrentTimeDisplay));
            OnPropertyChanged(nameof(VisualTime));
        }
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            seconds = 0;

        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }

    private string GetIdleStatusText()
    {
        if (Song != null)
            return $"Loaded {Song.FileName} — {Song.Notes.Count} notes, {Song.DurationSeconds:0.0}s";

        return AudioInputDevices.Count == 0
            ? "No microphone input was found."
            : "Open a MIDI or audio file to begin.";
    }

    private const string AudioPatterns = "*.wav;*.mp3;*.aiff;*.aif;*.wma;*.m4a;*.aac";
    private static readonly string SheetMusicPatterns = string.Join(";",
        MusicXmlLoader.Extensions.Concat(AudiverisRunner.InputExtensions).Select(e => "*" + e));
    private static readonly string VideoPatterns =
        string.Join(";", MediaAudioExtractor.VideoExtensions.Select(e => "*" + e));

    private static bool IsMidiFile(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return extension.Equals(".mid", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".midi", StringComparison.OrdinalIgnoreCase);
    }

    private string MatchDetectedOnset(PitchDetectionResult pitch, double inputLatencySeconds)
    {
        if (Song == null)
            return $"{pitch.NoteName} onset";

        if (Math.Abs(pitch.CentsOffset) > PitchToleranceCents)
            return $"{pitch.NoteName} outside pitch tolerance";

        var correctedHitTime = Math.Clamp(VisualTime - inputLatencySeconds, 0, Song.DurationSeconds);
        var timingToleranceSeconds = TimingToleranceMs / 1000.0;
        var match = _scoreTracker.MatchNote(pitch.MidiNoteNumber, correctedHitTime, timingToleranceSeconds);
        if (match == null)
            return $"{pitch.NoteName} no match at {FormatTime(correctedHitTime)}";

        RaiseScoreChanged();
        CheckWaitComplete();
        return $"{pitch.NoteName} matched {FormatSignedMilliseconds(match.Value.DeltaSeconds)}";
    }

    /// <summary>Starts an undoable note edit: the current notes become the undo step.</summary>
    public void BeginNoteEdit()
    {
        if (Song == null)
            return;

        _undoNotes.Add(Song.Notes.ToList());
        if (_undoNotes.Count > MaxUndoSteps)
            _undoNotes.RemoveAt(0);
        _redoNotes.Clear();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Shows an edited note list straight away (called on every drag step).</summary>
    public void ApplyNoteEdit(IReadOnlyList<PianoNote> notes, string action)
    {
        if (Song == null)
            return;

        var sorted = notes.OrderBy(n => n.StartTimeSeconds).ThenBy(n => n.NoteNumber).ToList();
        var duration = Math.Max(Song.DurationSeconds, sorted.Count > 0 ? sorted.Max(n => n.EndTimeSeconds) : 0);
        _notesEdited = true;
        Song = new MidiSong
        {
            FilePath = Song.FilePath,
            Notes = sorted,
            DurationSeconds = duration,
            SourceType = Song.SourceType,
            SustainPedal = Song.SustainPedal,
            SourceVideoPath = Song.SourceVideoPath
        };
        OnPropertyChanged(nameof(Notes));
        _scoreTracker.Reset(sorted);
        _practiceAttemptRecorded = false;
        RaiseScoreChanged();
        StatusText = $"{action}: {sorted.Count} notes.";
    }

    /// <summary>Finishes a note edit and lets playback pick up the edited notes.</summary>
    public void CompleteNoteEdit()
    {
        if (Song == null || !_notesEdited)
            return;

        ReloadPlaybackForEditedNotes();
    }

    private void UndoNoteEdit()
    {
        if (_undoNotes.Count == 0 || Song == null)
            return;

        _redoNotes.Add(Song.Notes.ToList());
        var previous = _undoNotes[^1];
        _undoNotes.RemoveAt(_undoNotes.Count - 1);
        RestoreNotes(previous);
        StatusText = $"Undid note edit: {Song.Notes.Count} notes.";
    }

    private void RedoNoteEdit()
    {
        if (_redoNotes.Count == 0 || Song == null)
            return;

        _undoNotes.Add(Song.Notes.ToList());
        var next = _redoNotes[^1];
        _redoNotes.RemoveAt(_redoNotes.Count - 1);
        RestoreNotes(next);
        StatusText = $"Redid note edit: {Song.Notes.Count} notes.";
    }

    private void RestoreNotes(IReadOnlyList<PianoNote> notes)
    {
        if (Song == null)
            return;

        var duration = Math.Max(Song.DurationSeconds, notes.Count > 0 ? notes.Max(n => n.EndTimeSeconds) : 0);
        _notesEdited = true;
        Song = new MidiSong
        {
            FilePath = Song.FilePath,
            Notes = notes.ToList(),
            DurationSeconds = duration,
            SourceType = Song.SourceType,
            SustainPedal = Song.SustainPedal,
            SourceVideoPath = Song.SourceVideoPath
        };
        OnPropertyChanged(nameof(Notes));
        _scoreTracker.Reset(notes);
        _practiceAttemptRecorded = false;
        RaiseScoreChanged();
        ReloadPlaybackForEditedNotes();
    }

    private void QuantizeNotes()
    {
        if (Song is not { Notes.Count: > 0 })
            return;

        var grid = SelectedQuantizeGrid;
        BeginNoteEdit();
        ApplyNoteEdit(NoteEditor.Quantize(Song.Notes, grid.Seconds), $"Quantized to {grid.DisplayName}");
        CompleteNoteEdit();
    }

    private void TransposeSong(int semitones)
    {
        if (Song is not { Notes.Count: > 0 } song)
            return;

        var outOfRange = SongTransposer.CountOutOfRange(song.Notes, semitones);
        BeginNoteEdit();
        ApplyNoteEdit(SongTransposer.Transpose(song.Notes, semitones), semitones > 0 ? "Moved up 1 semitone" : "Moved down 1 semitone");
        CompleteNoteEdit();
        if (outOfRange > 0)
            StatusText = $"{StatusText} ({outOfRange} note{(outOfRange == 1 ? string.Empty : "s")} outside the 88 keys dropped).";
    }

    /// <summary>Reloads playback from the edited notes, keeping the position and play state.</summary>
    private void ReloadPlaybackForEditedNotes()
    {
        if (Song == null)
            return;

        bool wasPlaying = IsPlaying;
        double position = Math.Clamp(CurrentTime, 0, Song.DurationSeconds);
        CancelWaitForKeys();
        _playback.Stop();
        _uiTimer.Stop();
        IsPlaying = false;
        LoadPlayback();
        _playback.Speed = PlaybackSpeed;
        _playback.CurrentTimeSeconds = position;
        if (wasPlaying)
        {
            _playback.Play();
            _uiTimer.Start();
            IsPlaying = true;
        }
    }

    private void SetLoopStart()
    {
        _practiceLoop.SetStart(CurrentTime);
        RaiseLoopChanged();
        StatusText = _practiceLoop.EndSeconds.HasValue
            ? $"Looping {LoopStatusDisplay}."
            : $"Loop start set to {FormatTime(_practiceLoop.StartSeconds!.Value)}. Move to the end of the section and click Set B.";
    }

    private void SetLoopEnd()
    {
        if (!_practiceLoop.SetEnd(CurrentTime))
        {
            StatusText = $"Set B is at {FormatTime(CurrentTime)}; it must be after Set A. Move the playhead later and click Set B again.";
            return;
        }

        IsLoopEnabled = true;
        RaiseLoopChanged();
        StatusText = $"Looping {LoopStatusDisplay}.";
    }

    private void ClearLoop()
    {
        _practiceLoop.Clear();
        IsLoopEnabled = false;
        RaiseLoopChanged();
        StatusText = GetIdleStatusText();
    }

    private void RaiseLoopChanged()
    {
        OnPropertyChanged(nameof(LoopStatusDisplay));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Jumps back to A and makes the loop section ready to be scored again.</summary>
    private void JumpToLoopStart()
    {
        var start = _practiceLoop.StartSeconds ?? 0;
        var end = _practiceLoop.EndSeconds ?? Song?.DurationSeconds ?? 0;
        CancelWaitForKeys();
        _scoreTracker.ResetRange(start, end);
        RaiseScoreChanged();
        SeekTo(start);
    }

    /// <summary>
    /// Wait for keys: pauses playback when the next pending score note is reached, until the
    /// player plays it (all notes of a chord together) on the MIDI keyboard or microphone.
    /// </summary>
    private void PauseForNextNote()
    {
        if (_isWaitingForKeys || Song == null)
            return;

        PianoNote? next = null;
        foreach (var (note, judgement) in _scoreTracker.Judgements)
        {
            if (judgement != NoteJudgement.Pending)
                continue;
            if (next == null || note.StartTimeSeconds < next.StartTimeSeconds)
                next = note;
        }

        if (next == null || CurrentTime < next.StartTimeSeconds)
            return;

        _waitingNotes.Clear();
        foreach (var (note, judgement) in _scoreTracker.Judgements)
        {
            if (judgement == NoteJudgement.Pending &&
                note.StartTimeSeconds >= next.StartTimeSeconds &&
                note.StartTimeSeconds - next.StartTimeSeconds <= WaitChordWindowSeconds)
            {
                _waitingNotes.Add(note);
            }
        }

        if (_waitingNotes.Count == 0)
            return;

        _isWaitingForKeys = true;
        _playback.Pause();
        _uiTimer.Stop();
        IsPlaying = false;
        StatusText = $"Waiting for {string.Join(" + ", _waitingNotes.Select(n => PitchDetectionResult.GetNoteName(n.NoteNumber)))} — play it to continue.";
    }

    private void CheckWaitComplete()
    {
        if (!_isWaitingForKeys)
            return;

        foreach (var note in _waitingNotes)
        {
            if (_scoreTracker.Judgements[note] != NoteJudgement.Hit)
                return;
        }

        CancelWaitForKeys();
        if (Song == null)
            return;

        StatusText = "All keys played — continuing.";
        _playback.Play();
        _uiTimer.Start();
        IsPlaying = true;
    }

    private void CancelWaitForKeys()
    {
        _isWaitingForKeys = false;
        _waitingNotes.Clear();
    }

    private static string GetRealtimeDebugText(PitchDetectionResult? pitch)
    {
        return pitch == null
            ? "--"
            : $"{pitch.NoteName} {pitch.FrequencyHz:0.0} Hz";
    }

    private void PickHandColor(bool isRightHand)
    {
        var current = isRightHand ? RightHandColor : LeftHandColor;
        using var dialog = new Forms.ColorDialog
        {
            FullOpen = true,
            Color = Drawing.Color.FromArgb(current.R, current.G, current.B)
        };

        if (dialog.ShowDialog() != Forms.DialogResult.OK)
            return;

        var selected = Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
        if (isRightHand)
            RightHandColor = selected;
        else
            LeftHandColor = selected;
    }

    /// <summary>Presets live next to the user settings: %LOCALAPPDATA%\SeeMusicClone\look-presets.json.</summary>
    private static string GetLookPresetsPath()
    {
        return Path.Combine(Path.GetDirectoryName(GetUserSettingsPath())!, LookPresetStore.FileName);
    }

    private void LoadLookPresets()
    {
        LookPresets.Clear();
        foreach (var preset in LookPresetStore.LoadFromFile(GetLookPresetsPath()))
            LookPresets.Add(preset);
    }

    /// <summary>Practice history lives next to the user settings: %LOCALAPPDATA%\SeeMusicClone\practice-stats.json.</summary>
    private static string GetPracticeStatsPath()
    {
        return Path.Combine(Path.GetDirectoryName(GetUserSettingsPath())!, PracticeProgress.FileName);
    }

    private void LoadPracticeProgress()
    {
        _practiceAttempts = PracticeProgress.LoadFromFile(GetPracticeStatsPath());
        RaisePracticeBestChanged();
    }

    /// <summary>
    /// Saves the finished practice run to the history, once per score reset: every note judged, or
    /// the song played to its end while listening for the practice input (microphone or MIDI keyboard).
    /// </summary>
    private void RecordPracticeAttemptIfNeeded()
    {
        if (_practiceAttemptRecorded || Song is not { } song)
            return;
        if (!IsListeningForAudio && !IsListeningForMidiKeyboard)
            return;

        int judged = ScoreHitCount + ScoreMissedCount;
        if (judged == 0)
            return;

        bool allJudged = judged >= ScoreTotalCount;
        bool reachedEnd = song.DurationSeconds > 0 && CurrentTime >= song.DurationSeconds;
        if (!allJudged && !reachedEnd)
            return;

        var songKey = PracticeProgress.SongKeyFor(song.FilePath);
        if (string.IsNullOrEmpty(songKey))
            return;

        _practiceAttemptRecorded = true;
        var previous = PracticeProgress.SummaryFor(_practiceAttempts, songKey);
        var attempt = new PracticeAttempt
        {
            SongKey = songKey,
            SongName = song.FileName,
            CompletedAt = DateTimeOffset.Now,
            Hits = ScoreHitCount,
            Missed = ScoreMissedCount
        };
        _practiceAttempts = PracticeProgress.Record(_practiceAttempts, attempt);
        bool saved = PracticeProgress.SaveToFile(GetPracticeStatsPath(), _practiceAttempts);
        RaisePracticeBestChanged();

        if (!saved)
        {
            StatusText = $"Could not save practice progress to {PracticeProgress.FileName}.";
            return;
        }

        var summary = PracticeProgress.SummaryFor(_practiceAttempts, songKey);
        bool newBest = previous == null
            || attempt.AccuracyPercent > previous.BestAccuracyPercent
            || (attempt.AccuracyPercent == previous.BestAccuracyPercent && attempt.Hits > previous.BestHits);
        StatusText = newBest
            ? $"Practice saved: {attempt.Hits}/{attempt.Total} hit ({attempt.AccuracyPercent}%) — new best! {summary?.Attempts} run{(summary?.Attempts == 1 ? string.Empty : "s")} so far."
            : $"Practice saved: {attempt.Hits}/{attempt.Total} hit ({attempt.AccuracyPercent}%). Best: {summary?.BestAccuracyPercent}% ({summary?.BestHits}/{summary?.BestTotal}).";
    }

    /// <summary>The current look as a preset under the given name.</summary>
    private LookPreset CaptureLookPreset(string name) => new()
    {
        Name = name,
        LeftHandColor = ToHex(LeftHandColor),
        RightHandColor = ToHex(RightHandColor),
        NoteLabelStyle = SelectedNoteLabelStyle.Style.ToString(),
        ShowFingerNumbers = ShowFingerNumbers,
        ShowSheetMusic = ShowSheetMusic,
        ShowSheetMusicInVideo = ShowSheetMusicInVideo,
        ShowEffects = ShowEffects,
        Particles = SelectedParticleStyle.Style.ToString(),
        ParticleAmount = SelectedParticleAmount.Amount.ToString(),
        ShowLedStrip = ShowLedStrip,
        NoteShape = SelectedNoteShape.Shape.ToString(),
        Perspective = Perspective,
        ShowHands = ShowHands,
        FitKeyboardToSong = FitKeyboardToSong,
        ShowChordNames = ShowChordNames,
        ShowDifficulty = ShowDifficulty,
        BackgroundImagePaths = BackgroundImagePaths.ToList(),
        WatermarkText = string.IsNullOrWhiteSpace(WatermarkText) ? null : WatermarkText
    };

    /// <summary>Puts a preset's colours, labels, toggles, background and watermark onto the live view and exports.</summary>
    private void ApplyLookPreset(LookPreset preset)
    {
        if (TryParseColor(preset.LeftHandColor, out var left))
            LeftHandColor = left;
        if (TryParseColor(preset.RightHandColor, out var right))
            RightHandColor = right;

        SelectedNoteLabelStyle = NoteLabelOptions.FirstOrDefault(o => o.Style.ToString() == preset.NoteLabelStyle) ?? NoteLabelOptions[0];
        ShowFingerNumbers = preset.ShowFingerNumbers;
        ShowSheetMusic = preset.ShowSheetMusic;
        ShowSheetMusicInVideo = preset.ShowSheetMusicInVideo;
        ShowEffects = preset.ShowEffects;
        SelectedParticleStyle = ParticleStyleOptions.FirstOrDefault(o => o.Style.ToString() == preset.Particles) ?? ParticleStyleOptions[0];
        SelectedParticleAmount = ParticleAmountOptions.FirstOrDefault(o => o.Amount.ToString() == preset.ParticleAmount) ?? ParticleAmountOptions[1];
        ShowLedStrip = preset.ShowLedStrip;
        SelectedNoteShape = NoteShapeOptions.FirstOrDefault(o => o.Shape.ToString() == preset.NoteShape) ?? NoteShapeOptions[0];
        Perspective = preset.Perspective;
        ShowHands = preset.ShowHands;
        FitKeyboardToSong = preset.FitKeyboardToSong;
        ShowChordNames = preset.ShowChordNames;
        ShowDifficulty = preset.ShowDifficulty;

        // Background pictures removed from disk since the preset was saved are skipped.
        BackgroundImagePaths = preset.BackgroundImagePaths.Where(File.Exists).ToArray();
        WatermarkText = preset.WatermarkText ?? string.Empty;

        int missing = preset.BackgroundImagePaths.Count - BackgroundImagePaths.Count;
        StatusText = missing > 0
            ? $"Look preset '{preset.Name}' applied ({missing} background picture{(missing == 1 ? " was" : "s were")} not found and skipped)."
            : $"Look preset '{preset.Name}' applied.";
    }

    private void SaveLookPreset()
    {
        var name = LookPresetStore.NormalizeName(PresetName);
        if (name == null)
        {
            StatusText = "Type a name for the look preset first.";
            return;
        }

        bool replacing = LookPresetStore.Find(LookPresets, name) != null;
        var updated = LookPresetStore.Upsert(LookPresets.ToList(), CaptureLookPreset(name));
        if (!LookPresetStore.SaveToFile(GetLookPresetsPath(), updated))
        {
            StatusText = $"Could not save the look preset to {LookPresetStore.FileName}.";
            return;
        }

        LookPresets.Clear();
        foreach (var preset in updated)
            LookPresets.Add(preset);
        SelectedLookPreset = LookPresetStore.Find(LookPresets, name);
        PresetName = name;
        StatusText = replacing
            ? $"Look preset '{name}' updated."
            : $"Look preset '{name}' saved.";
    }

    private void DeleteLookPreset()
    {
        if (SelectedLookPreset is not { } selected)
            return;

        var updated = LookPresetStore.Remove(LookPresets.ToList(), selected.Name);
        if (!LookPresetStore.SaveToFile(GetLookPresetsPath(), updated))
        {
            StatusText = $"Could not update {LookPresetStore.FileName}.";
            return;
        }

        LookPresets.Clear();
        foreach (var preset in updated)
            LookPresets.Add(preset);
        SelectedLookPreset = null;
        PresetName = string.Empty;
        StatusText = $"Look preset '{selected.Name}' deleted.";
    }

    /// <summary>Back to the starting look: default colours and toggles, letter labels, no background or watermark.</summary>
    private void ResetLook()
    {
        LeftHandColor = ToColor(NoteColorPalette.DefaultLeftHandColor);
        RightHandColor = ToColor(NoteColorPalette.DefaultRightHandColor);
        SelectedNoteLabelStyle = NoteLabelOptions[0];
        ShowFingerNumbers = false;
        ShowSheetMusic = false;
        ShowSheetMusicInVideo = false;
        ShowEffects = true;
        SelectedParticleStyle = ParticleStyleOptions[0];
        SelectedParticleAmount = ParticleAmountOptions[1];
        ShowLedStrip = false;
        SelectedNoteShape = NoteShapeOptions[0];
        Perspective = false;
        ShowHands = false;
        FitKeyboardToSong = true;
        ShowChordNames = false;
        ShowDifficulty = true;
        BackgroundImagePaths = Array.Empty<string>();
        WatermarkText = string.Empty;
        StatusText = "Look reset to the defaults.";
    }

    private void ResetSourceVideoFit()
    {
        SourceVideoFitX = 0;
        SourceVideoFitY = 0;
        SourceVideoFitScale = 1;
        SourceVideoRotationDegrees = 0;
    }

    private void LoadUserSettings()
    {
        try
        {
            _isLoadingSettings = true;
            var path = GetUserSettingsPath();
            if (!File.Exists(path))
                return;

            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<UserSettings>(json);
            if (TryParseColor(settings?.LeftHandColor, out var left))
                LeftHandColor = left;
            if (TryParseColor(settings?.RightHandColor, out var right))
                RightHandColor = right;

            var savedMode = TranscriptionModes.FirstOrDefault(m => m.Mode.ToString() == settings?.TranscriptionMode);
            if (savedMode != null)
                SelectedTranscriptionMode = savedMode;

            var savedResolution = ExportResolutions.FirstOrDefault(r => r.DisplayName == settings?.ExportResolution);
            if (savedResolution != null)
                SelectedExportResolution = savedResolution;

            if (settings?.ExportFps is { } savedFps && ExportFpsOptions.Contains(savedFps))
                SelectedExportFps = savedFps;

            var savedQuality = ExportQualities.FirstOrDefault(q => q.DisplayName == settings?.ExportQuality);
            if (savedQuality != null)
                SelectedExportQuality = savedQuality;

            var savedEncoder = ExportEncoderOptions.FirstOrDefault(o => o.DisplayName == settings?.ExportEncoder);
            if (savedEncoder != null)
                SelectedExportEncoder = savedEncoder;

            if (settings?.NormalizeLoudness is { } savedNormalizeLoudness)
                _normalizeLoudness = savedNormalizeLoudness;

            if (!string.IsNullOrWhiteSpace(settings?.AudiverisPath))
                _audiverisPath = settings.AudiverisPath;

            if (settings?.PlayPianoSound is { } savedPlayPianoSound)
                _playPianoSound = savedPlayPianoSound;

            var savedExportSound = ExportSoundOptions.FirstOrDefault(o => o.DisplayName == settings?.ExportSound);
            if (savedExportSound != null)
                _selectedExportSound = savedExportSound;

            var savedExportHands = ExportHandsOptions.FirstOrDefault(o => o.DisplayName == settings?.ExportHands);
            if (savedExportHands != null)
                _selectedExportHands = savedExportHands;

            var savedExportClip = ExportClipOptions.FirstOrDefault(o => o.DisplayName == settings?.ExportClip);
            if (savedExportClip != null)
                _selectedExportClip = savedExportClip;

            if (settings?.ShowSourceVideo is { } savedShowSourceVideo)
                ShowSourceVideo = savedShowSourceVideo;
            if (settings?.SourceVideoOffsetSeconds is { } savedSourceVideoOffset)
                SourceVideoOffsetSeconds = savedSourceVideoOffset;
            var savedSourceVideoLayout = SourceVideoLayouts.FirstOrDefault(o => o.DisplayName == settings?.SourceVideoLayout);
            if (savedSourceVideoLayout != null)
                _selectedSourceVideoLayout = savedSourceVideoLayout;
            if (settings?.SourceVideoFitX is { } savedFitX)
                SourceVideoFitX = savedFitX;
            if (settings?.SourceVideoFitY is { } savedFitY)
                SourceVideoFitY = savedFitY;
            if (settings?.SourceVideoFitScale is { } savedFitScale)
                SourceVideoFitScale = savedFitScale;
            if (settings?.SourceVideoRotationDegrees is { } savedRotation)
                SourceVideoRotationDegrees = savedRotation;

            if (!string.IsNullOrWhiteSpace(settings?.SoundFontPath))
                SoundFontPath = settings.SoundFontPath;

            var savedLabelStyle = NoteLabelOptions.FirstOrDefault(o => o.Style.ToString() == settings?.NoteLabelStyle);
            if (savedLabelStyle != null)
                SelectedNoteLabelStyle = savedLabelStyle;
            else if (settings?.ShowNoteLabels is { } savedShowNoteLabels)
                SelectedNoteLabelStyle = savedShowNoteLabels ? NoteLabelOptions[0] : NoteLabelOptions[2];

            if (settings?.ShowEffects is { } savedShowEffects)
                ShowEffects = savedShowEffects;
            if (ParticleStyleOptions.Any(o => o.Style.ToString() == settings?.ParticleStyle))
                SelectedParticleStyle = ParticleStyleOptions.First(o => o.Style.ToString() == settings!.ParticleStyle);
            if (ParticleAmountOptions.Any(o => o.Amount.ToString() == settings?.ParticleAmount))
                SelectedParticleAmount = ParticleAmountOptions.First(o => o.Amount.ToString() == settings!.ParticleAmount);
            if (settings?.ShowLedStrip is { } savedShowLedStrip)
                ShowLedStrip = savedShowLedStrip;
            if (NoteShapeOptions.Any(o => o.Shape.ToString() == settings?.NoteShape))
                SelectedNoteShape = NoteShapeOptions.First(o => o.Shape.ToString() == settings!.NoteShape);
            if (settings?.Perspective is { } savedPerspective)
                Perspective = savedPerspective;
            if (settings?.ShowHands is { } savedShowHands)
                ShowHands = savedShowHands;
            if (settings?.ShowFingerNumbers is { } savedShowFingerNumbers)
                ShowFingerNumbers = savedShowFingerNumbers;
            if (settings?.ShowSheetMusic is { } savedShowSheetMusic)
                ShowSheetMusic = savedShowSheetMusic;
            if (settings?.ShowSheetMusicInVideo is { } savedShowSheetMusicInVideo)
                ShowSheetMusicInVideo = savedShowSheetMusicInVideo;
            if (settings?.FitKeyboardToSong is { } savedFitKeyboard)
                FitKeyboardToSong = savedFitKeyboard;

            if (settings?.ChordNamesOnVideo is { } savedShowChordNames)
                ShowChordNames = savedShowChordNames;

            if (settings?.ShowDifficulty is { } savedShowDifficulty)
                ShowDifficulty = savedShowDifficulty;
            // Older settings files kept a single BackgroundImagePath.
            var savedBackgrounds = settings?.BackgroundImagePaths
                ?? (settings?.BackgroundImagePath is { } single ? new List<string> { single } : null);
            if (savedBackgrounds != null)
                BackgroundImagePaths = savedBackgrounds.Where(File.Exists).ToArray();
            if (settings?.WatermarkText != null)
                WatermarkText = settings.WatermarkText;

            if (settings?.OnsetThreshold is { } savedOnsetThreshold)
                OnsetThreshold = Math.Clamp(savedOnsetThreshold, 0.05, 1.0);
            if (settings?.FrameThreshold is { } savedFrameThreshold)
                FrameThreshold = Math.Clamp(savedFrameThreshold, 0.05, 1.0);
            if (settings?.CleanUpPianoNotes is { } savedCleanUp)
                CleanUpPianoNotes = savedCleanUp;
            if (settings?.UseGpuTranscription is { } savedUseGpu)
                _useGpuTranscription = savedUseGpu;
            if (settings?.WaitForKeys is { } savedWaitForKeys)
                _waitForKeys = savedWaitForKeys;
            if (settings?.ShowGhostNotes is { } savedShowGhostNotes)
                _showGhostNotes = savedShowGhostNotes;
            _savedMidiOutputDeviceName = settings?.MidiOutputDevice;

            if (settings?.MinimumNoteLengthMs is { } savedMinimumNoteLengthMs)
                MinimumNoteLengthMs = Math.Clamp(savedMinimumNoteLengthMs, 0, 400);
        }
        catch
        {
            // Invalid user settings should not block the app from starting.
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }

    private void SaveUserSettings()
    {
        if (_isLoadingSettings)
            return;

        try
        {
            var path = GetUserSettingsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var settings = new UserSettings
            {
                LeftHandColor = ToHex(LeftHandColor),
                RightHandColor = ToHex(RightHandColor),
                TranscriptionMode = SelectedTranscriptionMode.Mode.ToString(),
                ExportResolution = SelectedExportResolution.DisplayName,
                ExportFps = SelectedExportFps,
                ExportQuality = SelectedExportQuality.DisplayName,
                ExportEncoder = SelectedExportEncoder.DisplayName,
                NormalizeLoudness = NormalizeLoudness,
                SoundFontPath = SoundFontPath,
                ShowSourceVideo = ShowSourceVideo,
                SourceVideoOffsetSeconds = SourceVideoOffsetSeconds,
                SourceVideoLayout = SelectedSourceVideoLayout.DisplayName,
                SourceVideoFitX = SourceVideoFitX,
                SourceVideoFitY = SourceVideoFitY,
                SourceVideoFitScale = SourceVideoFitScale,
                SourceVideoRotationDegrees = SourceVideoRotationDegrees,
                PlayPianoSound = PlayPianoSound,
                ExportSound = SelectedExportSound.DisplayName,
                ExportHands = SelectedExportHands.DisplayName,
                ExportClip = SelectedExportClip.DisplayName,
                AudiverisPath = _audiverisPath,
                NoteLabelStyle = SelectedNoteLabelStyle.Style.ToString(),
                ShowFingerNumbers = ShowFingerNumbers,
                ShowSheetMusic = ShowSheetMusic,
                ShowSheetMusicInVideo = ShowSheetMusicInVideo,
                ShowEffects = ShowEffects,
                ParticleStyle = SelectedParticleStyle.Style.ToString(),
                ParticleAmount = SelectedParticleAmount.Amount.ToString(),
                ShowLedStrip = ShowLedStrip,
                NoteShape = SelectedNoteShape.Shape.ToString(),
                Perspective = Perspective,
                ShowHands = ShowHands,
                FitKeyboardToSong = FitKeyboardToSong,
                ChordNamesOnVideo = ShowChordNames,
                ShowDifficulty = ShowDifficulty,
                BackgroundImagePaths = BackgroundImagePaths.ToList(),
                WatermarkText = WatermarkText,
                OnsetThreshold = OnsetThreshold,
                FrameThreshold = FrameThreshold,
                MinimumNoteLengthMs = MinimumNoteLengthMs,
                CleanUpPianoNotes = CleanUpPianoNotes,
                UseGpuTranscription = UseGpuTranscription,
                WaitForKeys = WaitForKeys,
                ShowGhostNotes = ShowGhostNotes,
                MidiOutputDevice = SelectedMidiOutputDevice?.Name
            };
            File.WriteAllText(path, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Persisting UI preferences is best-effort.
        }
    }

    private static string GetUserSettingsPath()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(folder, "SeeMusicClone", "settings.json");
    }

    private static Color ToColor((byte R, byte G, byte B) color)
    {
        return Color.FromRgb(color.R, color.G, color.B);
    }

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static string ToHex(Color color)
    {
        return FormattableString.Invariant($"#{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    private static bool TryParseColor(string? value, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var hex = value.Trim().TrimStart('#');
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return false;

        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static string FormatSignedMilliseconds(double seconds)
    {
        var milliseconds = seconds * 1000.0;
        return $"{milliseconds:+0;-0;0} ms";
    }

    private sealed class UserSettings
    {
        public string? LeftHandColor { get; set; }

        public string? RightHandColor { get; set; }

        public string? TranscriptionMode { get; set; }

        public string? ExportResolution { get; set; }

        public int? ExportFps { get; set; }

        public string? ExportQuality { get; set; }

        public string? ExportEncoder { get; set; }

        public bool? NormalizeLoudness { get; set; }

        public string? SoundFontPath { get; set; }

        public bool? ShowSourceVideo { get; set; }

        public double? SourceVideoOffsetSeconds { get; set; }

        public string? SourceVideoLayout { get; set; }

        public double? SourceVideoFitX { get; set; }

        public double? SourceVideoFitY { get; set; }

        public double? SourceVideoFitScale { get; set; }

        public double? SourceVideoRotationDegrees { get; set; }

        public bool? PlayPianoSound { get; set; }

        public string? ExportSound { get; set; }

        public string? ExportHands { get; set; }

        public string? ExportClip { get; set; }

        public string? AudiverisPath { get; set; }

        /// <summary>What the key labels are: "Letter", "Solfege" or "None".</summary>
        public string? NoteLabelStyle { get; set; }

        /// <summary>Read only, from settings files saved before the label style was chosen.</summary>
        public bool? ShowNoteLabels { get; set; }

        public bool? ShowFingerNumbers { get; set; }

        public bool? ShowSheetMusic { get; set; }

        public bool? ShowSheetMusicInVideo { get; set; }

        public bool? ShowEffects { get; set; }

        /// <summary>"Sparks", "Streaks", "Rays" or "Embers".</summary>
        public string? ParticleStyle { get; set; }

        /// <summary>"Light", "Normal" or "Dense".</summary>
        public string? ParticleAmount { get; set; }

        public bool? ShowLedStrip { get; set; }

        /// <summary>"Bar", "Crystal" or "Block".</summary>
        public string? NoteShape { get; set; }

        public bool? Perspective { get; set; }

        public bool? ShowHands { get; set; }

        public bool? FitKeyboardToSong { get; set; }

        // Renamed from ShowChordNames when the default went OFF, so older saved "on" values are dropped.
        public bool? ChordNamesOnVideo { get; set; }

        public bool? ShowDifficulty { get; set; }

        /// <summary>Read only, from settings files saved before several backgrounds were allowed.</summary>
        public string? BackgroundImagePath { get; set; }

        public List<string>? BackgroundImagePaths { get; set; }

        public string? WatermarkText { get; set; }

        public double? OnsetThreshold { get; set; }

        public double? FrameThreshold { get; set; }

        public double? MinimumNoteLengthMs { get; set; }

        public bool? CleanUpPianoNotes { get; set; }

        public bool? UseGpuTranscription { get; set; }

        public bool? WaitForKeys { get; set; }

        public bool? ShowGhostNotes { get; set; }

        public string? MidiOutputDevice { get; set; }
    }
}
