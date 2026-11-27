using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Converts Basic Pitch onset/frame activation maps into discrete notes.
/// Kept free of ONNX and file IO so the note logic can be unit tested against hand-built maps.
/// </summary>
public static class BasicPitchNoteBuilder
{
    private const int InferredOnsetLookback = 2;

    public static IReadOnlyList<PianoNote> Build(
        PitchActivationMap onsets,
        PitchActivationMap frames,
        BasicPitchOptions options,
        double frameDurationSeconds)
    {
        ArgumentNullException.ThrowIfNull(onsets);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameDurationSeconds);
        options.Validate();

        if (onsets.FrameCount != frames.FrameCount || onsets.PitchCount != frames.PitchCount)
            throw new ArgumentException("Onset and frame maps must have the same shape.", nameof(frames));

        if (frames.FrameCount == 0)
            return Array.Empty<PianoNote>();

        var minimumNoteFrames = Math.Max(
            1,
            (int)Math.Round(options.MinimumNoteLengthMilliseconds / 1000.0 / frameDurationSeconds));

        var effectiveOnsets = options.InferOnsets ? InferOnsets(onsets, frames) : onsets;
        var remainingEnergy = frames.Clone();
        var notes = new List<PianoNote>();

        foreach (var (startFrame, pitch) in FindOnsetPeaks(effectiveOnsets, options.OnsetThreshold))
        {
            AppendNoteFrom(
                startFrame, pitch, frames, remainingEnergy, options, minimumNoteFrames,
                frameDurationSeconds, notes);
        }

        if (options.UseMelodiaTrick)
        {
            AppendMelodiaNotes(
                frames, remainingEnergy, options, minimumNoteFrames, frameDurationSeconds, notes);
        }

        // Piano clean-up: re-join held notes first, so overtone checks see their full length.
        if (options.MergeRetriggers)
            notes = NoteCleanup.MergeRetriggers(
                notes, onsets, frames, frameDurationSeconds,
                options.RetriggerMinimumRise, options.RetriggerOnsetConfidence);
        if (options.SuppressOvertones)
            notes = NoteCleanup.SuppressOvertones(notes, options.OvertoneEnergyRatio);

        notes.Sort(static (left, right) =>
        {
            var byTime = left.StartTimeSeconds.CompareTo(right.StartTimeSeconds);
            return byTime != 0 ? byTime : left.NoteNumber.CompareTo(right.NoteNumber);
        });

        return notes;
    }

    /// <summary>
    /// Adds onsets implied by a sharp rise in sustain energy. The onset head misses attacks that
    /// happen while other notes are already ringing, which is most of piano playing.
    /// </summary>
    private static PitchActivationMap InferOnsets(PitchActivationMap onsets, PitchActivationMap frames)
    {
        var inferred = new PitchActivationMap(frames.FrameCount, frames.PitchCount);
        var maxRise = 0.0f;

        for (var frame = InferredOnsetLookback; frame < frames.FrameCount; frame++)
        {
            for (var pitch = 0; pitch < frames.PitchCount; pitch++)
            {
                // Smallest rise across the lookback distances, so a single noisy frame cannot
                // fake an attack on its own.
                var rise = float.MaxValue;
                for (var lookback = 1; lookback <= InferredOnsetLookback; lookback++)
                    rise = Math.Min(rise, frames[frame, pitch] - frames[frame - lookback, pitch]);

                if (rise <= 0)
                    continue;

                inferred[frame, pitch] = rise;
                if (rise > maxRise)
                    maxRise = rise;
            }
        }

        var onsetMax = onsets.Max();
        if (maxRise <= 0 || onsetMax <= 0)
            return onsets;

        var scale = onsetMax / maxRise;
        var combined = new PitchActivationMap(frames.FrameCount, frames.PitchCount);

        for (var frame = 0; frame < frames.FrameCount; frame++)
        {
            for (var pitch = 0; pitch < frames.PitchCount; pitch++)
                combined[frame, pitch] = Math.Max(onsets[frame, pitch], inferred[frame, pitch] * scale);
        }

        return combined;
    }

    /// <summary>
    /// Onset peaks, latest first. Later notes are claimed before earlier ones so that a long
    /// sustained note cannot swallow a shorter re-strike of the same key that happens inside it.
    /// </summary>
    private static List<(int Frame, int Pitch)> FindOnsetPeaks(PitchActivationMap onsets, double threshold)
    {
        var peaks = new List<(int Frame, int Pitch)>();

        for (var frame = 1; frame < onsets.FrameCount - 1; frame++)
        {
            for (var pitch = 0; pitch < onsets.PitchCount; pitch++)
            {
                var value = onsets[frame, pitch];
                if (value < threshold)
                    continue;

                if (value > onsets[frame - 1, pitch] && value > onsets[frame + 1, pitch])
                    peaks.Add((frame, pitch));
            }
        }

        peaks.Sort(static (left, right) => right.Frame.CompareTo(left.Frame));
        return peaks;
    }

    private static void AppendNoteFrom(
        int startFrame,
        int pitch,
        PitchActivationMap frames,
        PitchActivationMap remainingEnergy,
        BasicPitchOptions options,
        int minimumNoteFrames,
        double frameDurationSeconds,
        List<PianoNote> notes)
    {
        var midiNote = PianoLayoutHelper.LowestNote + pitch;
        if (midiNote < options.MinimumMidiNote || midiNote > options.MaximumMidiNote)
            return;

        var endFrame = FindNoteEnd(remainingEnergy, startFrame, pitch, options);
        if (endFrame - startFrame <= minimumNoteFrames)
            return;

        ConsumeEnergy(remainingEnergy, startFrame, endFrame, pitch);
        notes.Add(CreateNote(frames, startFrame, endFrame, pitch, midiNote, frameDurationSeconds));
    }

    /// <summary>
    /// Walks forward from an onset until sustain energy has stayed below threshold for
    /// <see cref="BasicPitchOptions.EnergyToleranceFrames"/> frames, then backs up to the last
    /// frame that was still sounding. The tolerance is what keeps a decaying piano note from
    /// being chopped into pieces every time its level dips.
    /// </summary>
    private static int FindNoteEnd(
        PitchActivationMap remainingEnergy,
        int startFrame,
        int pitch,
        BasicPitchOptions options)
    {
        var frame = startFrame;
        var framesBelowThreshold = 0;

        while (frame < remainingEnergy.FrameCount && framesBelowThreshold < options.EnergyToleranceFrames)
        {
            framesBelowThreshold = remainingEnergy[frame, pitch] < options.FrameThreshold
                ? framesBelowThreshold + 1
                : 0;

            frame++;
        }

        return frame - framesBelowThreshold;
    }

    /// <summary>
    /// Zeroes the energy a note used up, including the two neighbouring semitones. Model
    /// activations bleed one bin either side, and without this the bleed becomes phantom
    /// semitone notes next to every real one.
    /// </summary>
    private static void ConsumeEnergy(PitchActivationMap remainingEnergy, int startFrame, int endFrame, int pitch)
    {
        for (var frame = startFrame; frame < endFrame; frame++)
        {
            remainingEnergy[frame, pitch] = 0;
            if (pitch > 0)
                remainingEnergy[frame, pitch - 1] = 0;
            if (pitch < remainingEnergy.PitchCount - 1)
                remainingEnergy[frame, pitch + 1] = 0;
        }
    }

    /// <summary>
    /// Turns leftover sustained energy that no onset claimed into notes, strongest region first.
    /// </summary>
    private static void AppendMelodiaNotes(
        PitchActivationMap frames,
        PitchActivationMap remainingEnergy,
        BasicPitchOptions options,
        int minimumNoteFrames,
        double frameDurationSeconds,
        List<PianoNote> notes)
    {
        while (true)
        {
            var (peakFrame, peakPitch, peakValue) = FindStrongestRemaining(remainingEnergy);
            if (peakValue < options.FrameThreshold)
                return;

            remainingEnergy[peakFrame, peakPitch] = 0;

            var startFrame = WalkBack(remainingEnergy, peakFrame, peakPitch, options);
            var endFrame = FindNoteEnd(remainingEnergy, peakFrame, peakPitch, options);
            if (endFrame - startFrame <= minimumNoteFrames)
            {
                ConsumeEnergy(remainingEnergy, startFrame, Math.Max(endFrame, startFrame + 1), peakPitch);
                continue;
            }

            var midiNote = PianoLayoutHelper.LowestNote + peakPitch;
            ConsumeEnergy(remainingEnergy, startFrame, endFrame, peakPitch);

            if (midiNote < options.MinimumMidiNote || midiNote > options.MaximumMidiNote)
                continue;

            notes.Add(CreateNote(frames, startFrame, endFrame, peakPitch, midiNote, frameDurationSeconds));
        }
    }

    private static (int Frame, int Pitch, float Value) FindStrongestRemaining(PitchActivationMap remainingEnergy)
    {
        var bestFrame = 0;
        var bestPitch = 0;
        var bestValue = 0.0f;

        for (var frame = 0; frame < remainingEnergy.FrameCount; frame++)
        {
            for (var pitch = 0; pitch < remainingEnergy.PitchCount; pitch++)
            {
                if (remainingEnergy[frame, pitch] <= bestValue)
                    continue;

                bestValue = remainingEnergy[frame, pitch];
                bestFrame = frame;
                bestPitch = pitch;
            }
        }

        return (bestFrame, bestPitch, bestValue);
    }

    private static int WalkBack(
        PitchActivationMap remainingEnergy,
        int fromFrame,
        int pitch,
        BasicPitchOptions options)
    {
        var frame = fromFrame;
        var framesBelowThreshold = 0;

        while (frame > 0 && framesBelowThreshold < options.EnergyToleranceFrames)
        {
            framesBelowThreshold = remainingEnergy[frame - 1, pitch] < options.FrameThreshold
                ? framesBelowThreshold + 1
                : 0;

            frame--;
        }

        return frame + framesBelowThreshold;
    }

    private static PianoNote CreateNote(
        PitchActivationMap frames,
        int startFrame,
        int endFrame,
        int pitch,
        int midiNote,
        double frameDurationSeconds)
    {
        var energySum = 0.0;
        for (var frame = startFrame; frame < endFrame; frame++)
            energySum += frames[frame, pitch];

        var meanEnergy = energySum / (endFrame - startFrame);

        return new PianoNote
        {
            NoteNumber = midiNote,
            StartTimeSeconds = startFrame * frameDurationSeconds,
            DurationSeconds = (endFrame - startFrame) * frameDurationSeconds,
            Velocity = (int)Math.Clamp(Math.Round(meanEnergy * 127.0), 1, 127),
            Channel = 0
        };
    }
}
