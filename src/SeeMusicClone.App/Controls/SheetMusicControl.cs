using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using FontFamily = System.Windows.Media.FontFamily;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace SeeMusicClone.App.Controls;

/// <summary>
/// A live piano score beside the falling notes: the measure being played on two staves
/// (right hand treble, left hand bass). Notes sounding now are lit in their hand colour,
/// notes already played are dimmed, upcoming notes are bright, and a play line sweeps the
/// bar in step with playback. It follows the same 120 BPM 4/4 grid as the MusicXML export.
/// </summary>
public sealed class SheetMusicControl : FrameworkElement
{
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<PianoNote>), typeof(SheetMusicControl),
        new FrameworkPropertyMetadata(Array.Empty<PianoNote>(), FrameworkPropertyMetadataOptions.AffectsRender, OnNotesChanged));

    public static readonly DependencyProperty CurrentTimeProperty = DependencyProperty.Register(
        nameof(CurrentTime), typeof(double), typeof(SheetMusicControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LeftHandColorProperty = DependencyProperty.Register(
        nameof(LeftHandColor), typeof(Color), typeof(SheetMusicControl),
        new FrameworkPropertyMetadata(Color.FromRgb(79, 195, 247), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RightHandColorProperty = DependencyProperty.Register(
        nameof(RightHandColor), typeof(Color), typeof(SheetMusicControl),
        new FrameworkPropertyMetadata(Color.FromRgb(255, 138, 101), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<PianoNote> Notes
    {
        get => (IReadOnlyList<PianoNote>)GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    /// <summary>Playback time (the same clock the falling notes use).</summary>
    public double CurrentTime
    {
        get => (double)GetValue(CurrentTimeProperty);
        set => SetValue(CurrentTimeProperty, value);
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

    private SheetMusicScore? _score;

    // Glyphs from Segoe UI Symbol (shipped with Windows): treble and bass clef, sharp, quarter note.
    private const string TrebleClef = "\U0001D11E";
    private const string BassClef = "\U0001D122";
    private const string SharpSign = "\u266F";
    private const string QuarterNote = "\u2669";

    private static readonly Color PanelColor = Color.FromRgb(16, 15, 19);
    private static readonly Color PanelBorderColor = Color.FromRgb(58, 54, 60);
    private static readonly Color StaffLineColor = Color.FromRgb(92, 87, 100);
    private static readonly Color BarLineColor = Color.FromRgb(138, 132, 146);
    private static readonly Color FutureNoteColor = Color.FromRgb(238, 244, 250);
    private static readonly Color PlayedNoteColor = Color.FromRgb(106, 101, 112);
    private static readonly Color MutedTextColor = Color.FromRgb(170, 163, 173);
    private static readonly Color AccentColor = Color.FromRgb(79, 195, 247);

    private static readonly Typeface MusicTypeface =
        new(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface BoldTypeface =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private const double HeaderHeight = 30;
    private const double ProgressHeight = 16;

    private static void OnNotesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (SheetMusicControl)d;
        control._score = null;
        control.InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        DrawPanel(dc, width, height);

        _score ??= SheetMusicScore.Build(Notes);
        var score = _score;
        var measure = score.MeasureAt(CurrentTime);
        double pixelsPerDip = GetPixelsPerDip();

        DrawHeader(dc, score, measure, width, pixelsPerDip);

        // Staff geometry: the two staves with one white-key step (spacing/2) per diatonic step,
        // and middle C sitting exactly one ledger line between them.
        double available = height - HeaderHeight - ProgressHeight;
        double spacing = Math.Clamp(available / 12.5, 6, 20);
        double lineStep = spacing / 2;
        // The whole system (11 steps: 4 + 2 gap + 4, plus a margin above and below) centred in the panel.
        double top = HeaderHeight + Math.Max(0, (available - 11 * spacing) / 2);
        double trebleTop = top + spacing;
        double trebleBottom = trebleTop + 4 * spacing;
        double bassTop = trebleBottom + 2 * spacing;
        double bassBottom = bassTop + 4 * spacing;

        // Clefs and the 4/4 signature sit left of the first note: 12-36 for the clef, ~46-66 for the meter,
        // and room left of a sharp on the first beat.
        double left = 110;
        double right = 14;
        double usable = Math.Max(1, width - left - right);

        DrawStaves(dc, width, trebleTop, trebleBottom, bassTop, bassBottom, left, pixelsPerDip, spacing);
        DrawClefsAndMeter(dc, trebleTop, trebleBottom, bassTop, bassBottom, spacing, pixelsPerDip);

        foreach (var chord in measure.Chords)
            DrawChord(dc, chord, left, usable, lineStep, trebleBottom, bassBottom, spacing);

        DrawPlayLine(dc, measure, left, usable, trebleTop - spacing, bassBottom + spacing);
        DrawProgress(dc, measure, width, height);
    }

    private double GetPixelsPerDip()
    {
        try
        {
            return VisualTreeHelper.GetDpi(this).PixelsPerDip;
        }
        catch (InvalidOperationException)
        {
            // Not connected to a window (e.g. rendered off-screen): a plain 1.0 is fine.
            return 1.0;
        }
    }

    private void DrawPanel(DrawingContext dc, double width, double height)
    {
        var panel = new SolidColorBrush(PanelColor);
        var border = new Pen(new SolidColorBrush(PanelBorderColor), 1);
        dc.DrawRoundedRectangle(panel, border, new Rect(0.5, 0.5, width - 1, height - 1), 8, 8);
    }

    private void DrawHeader(DrawingContext dc, SheetMusicScore score, SheetMeasure measure, double width, double pixelsPerDip)
    {
        var brush = new SolidColorBrush(MutedTextColor);
        var left = new FormattedText(
            $"Measure {measure.Number} / {score.Measures.Count}",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 12, brush, pixelsPerDip);
        dc.DrawText(left, new Point(14, 8));

        var right = new FormattedText(
            $"{QuarterNote} = {SheetMusicScore.TempoBpm:0}  ·  {SheetMusicScore.BeatsPerMeasure}/4",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, 12, brush, pixelsPerDip);
        dc.DrawText(right, new Point(width - 14 - right.Width, 8));
    }

    private void DrawStaves(
        DrawingContext dc, double width,
        double trebleTop, double trebleBottom, double bassTop, double bassBottom,
        double left, double pixelsPerDip, double spacing)
    {
        var linePen = new Pen(new SolidColorBrush(StaffLineColor), 1);
        linePen.Freeze();

        for (int i = 0; i < 5; i++)
        {
            double ty = trebleTop + i * spacing;
            double by = bassTop + i * spacing;
            dc.DrawLine(linePen, new Point(12, ty), new Point(width - 10, ty));
            dc.DrawLine(linePen, new Point(12, by), new Point(width - 10, by));
        }

        // Closing bar line and the thin system-start line by the clefs.
        var barPen = new Pen(new SolidColorBrush(BarLineColor), 1.6);
        barPen.Freeze();
        dc.DrawLine(barPen, new Point(width - 10, trebleTop), new Point(width - 10, trebleBottom));
        dc.DrawLine(barPen, new Point(width - 10, bassTop), new Point(width - 10, bassBottom));
        dc.DrawLine(barPen, new Point(12, trebleTop), new Point(12, trebleBottom));
        dc.DrawLine(barPen, new Point(12, bassTop), new Point(12, bassBottom));

        if (Notes.Count == 0)
        {
            var hint = new FormattedText(
                "Open a song to see its score here, in step with the falling notes",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 12.5,
                new SolidColorBrush(MutedTextColor), pixelsPerDip);
            dc.DrawText(hint, new Point(Math.Max(left, width / 2 - hint.Width / 2), (trebleBottom + bassTop) / 2 - hint.Height / 2));
        }
    }

    private static void DrawClefsAndMeter(
        DrawingContext dc,
        double trebleTop, double trebleBottom, double bassTop, double bassBottom,
        double spacing, double pixelsPerDip)
    {
        var ink = new SolidColorBrush(BarLineColor);
        double clefSize = spacing * 4.2;

        // Treble clef curls around the G4 line (second from the bottom); bass clef around F3 (second from the top).
        var treble = new FormattedText(TrebleClef, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, clefSize, ink, pixelsPerDip);
        dc.DrawText(treble, new Point(14, trebleBottom - spacing - treble.Height / 2));

        var bass = new FormattedText(BassClef, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, clefSize, ink, pixelsPerDip);
        dc.DrawText(bass, new Point(14, bassTop + spacing - bass.Height / 2));

        // 4/4 on both staves: the two digits fill the four spaces of each staff.
        double meterSize = spacing * 1.9;
        foreach (double top in new[] { trebleTop, bassTop })
        {
            var upper = new FormattedText("4", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, meterSize, ink, pixelsPerDip);
            var lower = new FormattedText("4", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, meterSize, ink, pixelsPerDip);
            double cx = 56;
            dc.DrawText(upper, new Point(cx - upper.Width / 2, top + spacing - upper.Height / 2));
            dc.DrawText(lower, new Point(cx - lower.Width / 2, top + 3 * spacing - lower.Height / 2));
        }
    }

    private void DrawChord(
        DrawingContext dc, SheetChord chord,
        double left, double usable, double lineStep, double trebleBottom, double bassBottom, double spacing)
    {
        double x = left + chord.StartDivision / (double)SheetMusicScore.MeasureDivisions * usable;
        double staffBottom = chord.Staff == SheetStaff.Treble ? trebleBottom : bassBottom;

        bool active = chord.IsActiveAt(CurrentTime);
        bool played = !active && chord.Heads.All(h => h.Note.EndTimeSeconds <= CurrentTime);
        Color noteColor = active
            ? (chord.Staff == SheetStaff.Treble ? RightHandColor : LeftHandColor)
            : played ? PlayedNoteColor : FutureNoteColor;

        int length = chord.LengthDivisions;
        bool hollow = length >= 960;         // half note and whole note have open heads
        bool hasStem = length < 1920;        // a whole note has no stem
        int flags = length < 120 ? 3 : length < 240 ? 2 : length < 480 ? 1 : 0;

        double headWidth = spacing * 1.15;
        double headHeight = spacing * 0.82;

        // Notes' y positions and the staff positions that need ledger lines.
        var ys = chord.Heads.Select(h => staffBottom - h.StaffPosition * lineStep).ToArray();
        bool stemUp = chord.Heads.Average(h => h.StaffPosition) < 4; // below the middle line -> stem up

        var noteBrush = new SolidColorBrush(noteColor);
        noteBrush.Freeze();

        if (active)
        {
            foreach (double y in ys)
            {
                var glow = new SolidColorBrush(Color.FromArgb(70, noteColor.R, noteColor.G, noteColor.B));
                dc.DrawEllipse(glow, null, new Point(x, y), headWidth * 1.15, headHeight * 1.25);
            }
        }

        // Ledger lines: every second step beyond the staff is a short line.
        var ledgerPen = new Pen(noteBrush, 1.2);
        ledgerPen.Freeze();
        foreach (int position in chord.Heads.Select(h => h.StaffPosition))
        {
            for (int p = -2; p >= position; p -= 2)
                DrawLedger(dc, ledgerPen, x, staffBottom - p * lineStep, spacing);
            for (int p = 10; p <= position; p += 2)
                DrawLedger(dc, ledgerPen, x, staffBottom - p * lineStep, spacing);
        }

        // Stems and flags first, then the heads on top so stems come out of the head edge.
        if (hasStem)
        {
            double stemX = stemUp ? x + headWidth * 0.48 : x - headWidth * 0.48;
            double tipY = stemUp ? ys.Min() - 3.4 * spacing : ys.Max() + 3.4 * spacing;
            double baseY = stemUp ? ys.Max() : ys.Min();
            var stemPen = new Pen(noteBrush, Math.Max(1.2, spacing * 0.16)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            stemPen.Freeze();
            dc.DrawLine(stemPen, new Point(stemX, baseY), new Point(stemX, tipY));

            for (int i = 0; i < flags; i++)
                DrawFlag(dc, stemX, tipY + (stemUp ? i : -i) * spacing * 0.85, spacing, stemUp, noteBrush);
        }

        var headPen = new Pen(noteBrush, hollow ? Math.Max(1.6, spacing * 0.2) : 1);
        headPen.Freeze();
        var holeBrush = new SolidColorBrush(PanelColor);
        foreach (double y in ys)
        {
            if (hollow)
                dc.DrawEllipse(holeBrush, headPen, new Point(x, y), headWidth / 2, headHeight / 2);
            else
                dc.DrawEllipse(noteBrush, null, new Point(x, y), headWidth / 2, headHeight / 2);
        }

        // Sharps sit to the left of the heads (staggered down when a chord has more than one).
        double pixelsPerDip = GetPixelsPerDip();
        int sharpIndex = 0;
        for (int i = 0; i < chord.Heads.Count; i++)
        {
            if (!chord.Heads[i].IsSharp)
                continue;

            var sharp = new FormattedText(SharpSign, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, spacing * 2.0, noteBrush, pixelsPerDip);
            double sharpX = x - headWidth * 0.9 - sharp.Width - (sharpIndex % 2) * spacing * 0.8;
            dc.DrawText(sharp, new Point(sharpX, ys[i] - sharp.Height / 2));
            sharpIndex++;
        }
    }

    private static void DrawLedger(DrawingContext dc, Pen pen, double centerX, double y, double spacing)
    {
        double half = spacing * 0.85;
        dc.DrawLine(pen, new Point(centerX - half, y), new Point(centerX + half, y));
    }

    /// <summary>One flag curling off the stem tip (stem up: to the right and down; stem down: right and up).</summary>
    private static void DrawFlag(DrawingContext dc, double stemX, double tipY, double spacing, bool stemUp, Brush brush)
    {
        double f = spacing * 1.05;
        double dirY = stemUp ? 1 : -1;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(stemX, tipY), isFilled: false, isClosed: false);
            ctx.QuadraticBezierTo(
                new Point(stemX + f * 1.25, tipY + dirY * f * 0.12),
                new Point(stemX + f * 0.9, tipY + dirY * f * 0.55), isStroked: true, isSmoothJoin: true);
            ctx.QuadraticBezierTo(
                new Point(stemX + f * 0.7, tipY + dirY * f * 0.85),
                new Point(stemX + f * 0.35, tipY + dirY * f * 1.15), isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        var pen = new Pen(brush, Math.Max(1.4, spacing * 0.22)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private void DrawPlayLine(DrawingContext dc, SheetMeasure measure, double left, double usable, double top, double bottom)
    {
        double progress = (CurrentTime - measure.StartSeconds) / SheetMusicScore.MeasureSeconds;
        if (progress < 0 || progress > 1)
            return;

        double x = left + progress * usable;
        var glow = new Pen(new SolidColorBrush(Color.FromArgb(55, AccentColor.R, AccentColor.G, AccentColor.B)), 5);
        glow.Freeze();
        var pen = new Pen(new SolidColorBrush(AccentColor), 1.5);
        pen.Freeze();
        dc.DrawLine(glow, new Point(x, top), new Point(x, bottom));
        dc.DrawLine(pen, new Point(x, top), new Point(x, bottom));
    }

    private void DrawProgress(DrawingContext dc, SheetMeasure measure, double width, double height)
    {
        double progress = Math.Clamp((CurrentTime - measure.StartSeconds) / SheetMusicScore.MeasureSeconds, 0, 1);
        double barY = height - ProgressHeight + 4;
        double barHeight = 4;
        double left = 14, right = 14;

        var track = new SolidColorBrush(Color.FromRgb(42, 39, 46));
        dc.DrawRoundedRectangle(track, null, new Rect(left, barY, width - left - right, barHeight), 2, 2);
        if (progress > 0)
            dc.DrawRoundedRectangle(new SolidColorBrush(AccentColor), null, new Rect(left, barY, (width - left - right) * progress, barHeight), 2, 2);
    }
}