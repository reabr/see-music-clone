using System.Windows;
using System.Windows.Media;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;
using SeeMusicClone.Core.Scoring;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace SeeMusicClone.App.Controls;

/// <summary>
/// Draws notes falling toward the keyboard beneath it. A note reaches the keyboard
/// exactly at CurrentTime == note.StartTimeSeconds. NoteSpeed controls how many
/// pixels correspond to one second of fall time (bind this to a slider for
/// "adjustable note speed").
/// </summary>
public sealed class FallingNotesControl : FrameworkElement
{
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<PianoNote>), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(Array.Empty<PianoNote>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CurrentTimeProperty = DependencyProperty.Register(
        nameof(CurrentTime), typeof(double), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NoteSpeedProperty = DependencyProperty.Register(
        nameof(NoteSpeed), typeof(double), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(140.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LeftHandColorProperty = DependencyProperty.Register(
        nameof(LeftHandColor), typeof(Color), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(Color.FromRgb(79, 195, 247), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RightHandColorProperty = DependencyProperty.Register(
        nameof(RightHandColor), typeof(Color), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(Color.FromRgb(255, 138, 101), FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly IReadOnlyDictionary<PianoNote, NoteJudgement> EmptyJudgements =
        new Dictionary<PianoNote, NoteJudgement>();

    public static readonly DependencyProperty NoteJudgementsProperty = DependencyProperty.Register(
        nameof(NoteJudgements), typeof(IReadOnlyDictionary<PianoNote, NoteJudgement>), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(EmptyJudgements, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyDictionary<PianoNote, NoteJudgement> NoteJudgements
    {
        get => (IReadOnlyDictionary<PianoNote, NoteJudgement>)GetValue(NoteJudgementsProperty);
        set => SetValue(NoteJudgementsProperty, value);
    }

    public IReadOnlyList<PianoNote> Notes
    {
        get => (IReadOnlyList<PianoNote>)GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    public double CurrentTime
    {
        get => (double)GetValue(CurrentTimeProperty);
        set => SetValue(CurrentTimeProperty, value);
    }

    /// <summary>Pixels of fall distance per second. Higher = faster falling notes.</summary>
    public double NoteSpeed
    {
        get => (double)GetValue(NoteSpeedProperty);
        set => SetValue(NoteSpeedProperty, value);
    }

    public Color LeftHandColor
    {
        get => (Color)GetValue(LeftHandColorProperty);
        set => SetValue(LeftHandColorProperty, value);
    }

    public Color RightHandColor
    {
        get => (Color)GetValue(RightHandColorProperty);
        set => SetValue(RightHandColorProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 18, 24)), null, new Rect(0, 0, width, height));

        var keys = PianoLayout.Compute(width, height);
        var keyByNote = keys.ToDictionary(k => k.NoteNumber);
        var nextSameKeyStartTimes = NoteRenderStyle.BuildNextSameKeyStartTimes(Notes);
        foreach (var note in Notes)
        {
            double secondsUntilHit = note.StartTimeSeconds - CurrentTime;
            double bottomY = height - secondsUntilHit * NoteSpeed;
            double fullHeightPx = note.DurationSeconds * NoteSpeed;
            double topY = bottomY - fullHeightPx;
            topY += NoteRenderStyle.GetSameKeyGapTrim(note, nextSameKeyStartTimes, NoteSpeed, fullHeightPx);

            if (bottomY < 0 || topY > height) continue;
            if (!keyByNote.TryGetValue(note.NoteNumber, out var key)) continue;

            NoteJudgements.TryGetValue(note, out var judgement);
            Color baseColor;
            if (judgement == NoteJudgement.Hit)
            {
                baseColor = Color.FromRgb(76, 175, 80);
            }
            else if (judgement == NoteJudgement.Missed)
            {
                baseColor = Color.FromRgb(229, 57, 53);
            }
            else
            {
                var noteColor = NoteColorPalette.GetRgb(
                    note.NoteNumber,
                    (LeftHandColor.R, LeftHandColor.G, LeftHandColor.B),
                    (RightHandColor.R, RightHandColor.G, RightHandColor.B));
                baseColor = Color.FromRgb(noteColor.R, noteColor.G, noteColor.B);
            }

            double noteY = Math.Max(0, topY);
            double noteBottom = Math.Min(height, bottomY);
            double noteHeight = noteBottom - noteY;
            if (noteHeight <= 0) continue;

            var noteRect = new Rect(key.X + 1, noteY, Math.Max(1, key.Width - 2), noteHeight);

            var gradientBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
        {
            new GradientStop(LightenColor(baseColor, 0.35), 0.0),
            new GradientStop(baseColor, 0.5),
            new GradientStop(DarkenColor(baseColor, 0.25), 1.0)
        }
            };

            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(60, baseColor.R, baseColor.G, baseColor.B)),
                null,
                Inflate(noteRect, 1),
                5, 5);

            dc.DrawRoundedRectangle(gradientBrush, null, noteRect, 3, 3);
        }
    }
    private static Color LightenColor(Color c, double amount)
    {
        return Color.FromRgb(
            (byte)Math.Min(255, c.R + (255 - c.R) * amount),
            (byte)Math.Min(255, c.G + (255 - c.G) * amount),
            (byte)Math.Min(255, c.B + (255 - c.B) * amount));
    }

    private static Color DarkenColor(Color c, double amount)
    {
        return Color.FromRgb(
            (byte)(c.R * (1 - amount)),
            (byte)(c.G * (1 - amount)),
            (byte)(c.B * (1 - amount)));
    }

    private static Rect Inflate(Rect r, double amount)
    {
        return new Rect(r.X - amount, r.Y - amount, r.Width + amount * 2, r.Height + amount * 2);
    }
}
