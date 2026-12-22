using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;
using NAudio.Wave;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Playback;

/// <summary>
/// Drives audio playback of a loaded MIDI file and exposes the current
/// playback position so the UI can drive the falling-notes animation in sync.
/// Speed is adjustable in real time (0.25x - 3x etc) via DryWetMidi's own Speed property,
/// which also correctly slows/speeds up the actual MIDI audio output.
/// </summary>
public sealed class PlaybackController : IDisposable
{
    private IOutputDevice? _outputDevice;
    private MeltySynth.SoundFont? _soundFont;
    private string? _loadedSoundFontPath;
    private Melanchall.DryWetMidi.Multimedia.Playback? _playback;
    private MidiFile? _midiFile;
    private AudioFileReader? _audioReader;
    private WaveOutEvent? _audioOutput;
    private double _speed = 1.0;

    /// <summary>
    /// SoundFont (.sf2) that plays MIDI songs and transcribed notes; null uses the Windows synth.
    /// Takes effect at the next <see cref="Load"/> or <see cref="LoadNotes"/>.
    /// </summary>
    public string? SoundFontPath { get; set; }

    /// <summary>Why the last load fell back to the Windows synth, or null when it did not.</summary>
    public string? SoundFontError { get; private set; }

    /// <summary>True when a song is loaded that plays through a synth rather than a recording.</summary>
    public bool IsSynthesized => _playback != null;

    public bool IsPlaying => _playback?.IsRunning == true || _audioOutput?.PlaybackState == PlaybackState.Playing;

    public bool SupportsVariableSpeed => _audioReader == null;

    public double Speed
    {
        get => _playback?.Speed ?? _speed;
        set
        {
            _speed = Math.Clamp(value, 0.1, 4.0);
            if (_playback != null)
                _playback.Speed = _speed;
        }
    }

    public double CurrentTimeSeconds
    {
        get
        {
            if (_playback != null)
            {
                var time = _playback.GetCurrentTime<MetricTimeSpan>();
                return time.TotalMicroseconds / 1_000_000.0;
            }

            return _audioReader?.CurrentTime.TotalSeconds ?? 0;
        }
        set
        {
            if (_playback != null)
            {
                var micros = (long)(value * 1_000_000);
                _playback.MoveToTime(new MetricTimeSpan(micros));
            }
            else if (_audioReader != null)
            {
                _audioReader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(value, 0, _audioReader.TotalTime.TotalSeconds));
            }
        }
    }

    /// <summary>Loads a MIDI or audio file and prepares the matching output device.</summary>
    public void Load(string filePath, int outputDeviceIndex = 0)
    {
        Stop();

        try
        {
            if (IsMidiFile(filePath))
            {
                _midiFile = MidiFile.Read(filePath);

                _outputDevice = OpenOutputDevice(outputDeviceIndex);

                _playback = _midiFile.GetPlayback(_outputDevice);
                _playback.Speed = _speed;
                return;
            }

            _audioReader = new AudioFileReader(filePath);
            _audioOutput = new WaveOutEvent();
            _audioOutput.Init(_audioReader);
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Plays <paramref name="notes"/> through the MIDI synthesizer instead of a file, so a song
    /// transcribed from a recording can be heard as piano (and its speed changed).
    /// </summary>
    public void LoadNotes(IReadOnlyList<PianoNote> notes, int outputDeviceIndex = 0, IReadOnlyList<PedalSpan>? sustainPedal = null)
    {
        Stop();

        try
        {
            _midiFile = Midi.MidiWriter.Build(notes, sustainPedal: sustainPedal);

            _outputDevice = OpenOutputDevice(outputDeviceIndex);

            _playback = _midiFile.GetPlayback(_outputDevice);
            _playback.Speed = _speed;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>The SoundFont piano when one is set and works, else the Windows synth, else null.</summary>
    private IOutputDevice? OpenOutputDevice(int outputDeviceIndex)
    {
        if (!string.IsNullOrWhiteSpace(SoundFontPath))
        {
            try
            {
                return new SoundFontOutputDevice(GetSoundFont(SoundFontPath));
            }
            catch (Exception ex)
            {
                // A damaged .sf2 or a missing sound card must not stop the song from opening.
                SoundFontError = ex.Message;
            }
        }

        return OutputDevice.GetAll().Any() ? OutputDevice.GetByIndex(outputDeviceIndex) : null;
    }

    /// <summary>Keeps the last SoundFont loaded, since reading a large .sf2 takes a while.</summary>
    private MeltySynth.SoundFont GetSoundFont(string path)
    {
        if (_soundFont == null || !string.Equals(_loadedSoundFontPath, path, StringComparison.OrdinalIgnoreCase))
        {
            _soundFont = null;
            _soundFont = new MeltySynth.SoundFont(path);
            _loadedSoundFontPath = path;
        }

        return _soundFont;
    }

    public void Play()
    {
        _playback?.Start();
        _audioOutput?.Play();
    }

    public void Pause()
    {
        _playback?.Stop();
        _audioOutput?.Pause();
    }

    public void Stop()
    {
        _playback?.Stop();
        _playback?.Dispose();
        _playback = null;
        _midiFile = null;

        SoundFontError = null;
        (_outputDevice as IDisposable)?.Dispose();
        _outputDevice = null;

        _audioOutput?.Stop();
        _audioOutput?.Dispose();
        _audioOutput = null;

        _audioReader?.Dispose();
        _audioReader = null;
    }

    public void Dispose() => Stop();

    private static bool IsMidiFile(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return extension.Equals(".mid", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".midi", StringComparison.OrdinalIgnoreCase);
    }
}
