using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Turns one or more MusicXML files into a single MIDI song the rest of the app can play,
/// export and save. Several files (e.g. the movements Audiveris writes for a long PDF)
/// are joined end to end.
/// </summary>
public static class SheetMusicImporter
{
    public static MidiSong ImportToMidi(IReadOnlyList<string> scorePaths, string midiPath)
    {
        ArgumentNullException.ThrowIfNull(scorePaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(midiPath);
        if (scorePaths.Count == 0)
            throw new ArgumentException("At least one score is required.", nameof(scorePaths));

        var notes = new List<PianoNote>();
        double offset = 0;

        foreach (var path in scorePaths)
        {
            var song = MusicXmlLoader.Load(path);
            notes.AddRange(song.Notes.Select(n => new PianoNote
            {
                NoteNumber = n.NoteNumber,
                StartTimeSeconds = n.StartTimeSeconds + offset,
                DurationSeconds = n.DurationSeconds,
                Velocity = n.Velocity,
                Channel = n.Channel,
                Hand = n.Hand
            }));
            offset += song.DurationSeconds;
        }

        if (notes.Count == 0)
            throw new InvalidDataException("No playable notes were found in the sheet music.");

        var folder = Path.GetDirectoryName(midiPath);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        MidiWriter.Write(notes, midiPath);

        return new MidiSong
        {
            FilePath = midiPath,
            Notes = notes,
            DurationSeconds = Math.Max(offset, notes.Max(n => n.EndTimeSeconds)),
            SourceType = SongSourceType.Midi
        };
    }

    /// <summary>A fresh temp path named after the score, so titles and Save MIDI read naturally.</summary>
    public static string CreateTempMidiPath(string sourcePath)
    {
        var folder = Path.Combine(Path.GetTempPath(), "SeeMusicClone", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, Path.GetFileNameWithoutExtension(sourcePath) + ".mid");
    }
}
