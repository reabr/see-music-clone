using System.Globalization;
using System.IO;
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

    // Staff positions of the key-signature symbols: sharps F C G D A E B, flats B E A D G C F.
    private static readonly int[] TrebleSharpPositions = { 8, 5, 9, 6, 3, 7, 4 };
    private static readonly int[] BassSharpPositions = { 6, 3, 7, 4, 1, 5, 2 };
    private static readonly int[] TrebleFlatPositions = { 4, 7, 3, 6, 2, 5, 1 };
    private static readonly int[] BassFlatPositions = { 2, 5, 1, 4, 0, 3, -1 };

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

    // Bravura (SMuFL) when the bundled font file loads; Segoe UI Symbol is only the fallback.
    private static readonly Lazy<Typeface?> BravuraTypeface = new(LoadBravuraTypeface);

    private static SheetMusicGlyphs Glyphs =>
        BravuraTypeface.Value is null ? SheetMusicGlyphs.Fallback : SheetMusicGlyphs.MusicFont;

    private static Typeface? LoadBravuraTypeface()
    {
        try
        {
            if (!SheetMusicFont.Exists)
                return null;

            string? directory = Path.GetDirectoryName(SheetMusicFont.FilePath);
            if (string.IsNullOrEmpty(directory))
                return null;

            var family = new FontFamily(new Uri(directory + Path.DirectorySeparatorChar), "./#" + SheetMusicFont.FamilyName);
            var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            // WPF falls back to a system font without complaint when the family cannot be loaded, so
            // check that the font really carries the SMuFL clef before trusting it.
            return typeface.TryGetGlyphTypeface(out var glyphTypeface)
                   && glyphTypeface.CharacterToGlyphMap.ContainsKey(SheetMusicFont.TrebleClef[0])
                ? typeface
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
    private static readonly Typeface BoldTypeface =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private const double HeaderHeight = 30;
    private const double ProgressHeight = 16;

    // Up to three systems are shown (the current measure and the next two); the spacing between
    // staff lines shrinks from 20 to 6 as the panel gets shorter, and fewer systems are shown below that.
    private const int MaxSystems = 3;
    private const double MinSpacing = 6;
    private const double MaxSpacing = 20;

    /// <summary>Height of one system row in staff steps (spacing units): 4 + 2 gap + 4 for the staves, plus margins.</summary>
    private const double RowSteps = 15;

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
        int currentIndex = score.MeasureIndexAt(CurrentTime);
        var measure = score.Measures[currentIndex];
        double pixelsPerDip = GetPixelsPerDip();

        DrawHeader(dc, score, measure, width, pixelsPerDip);

        // Staff geometry: the two staves with one white-key step (spacing/2) per diatonic step,
        // and middle C sitting exactly one ledger line between them. The panel holds up to three
        // systems stacked vertically: the measure being played on top, the next measures below it,
        // and the page scrolls one system up when playback moves to the next measure.
        // Each row is 15 steps tall: the 10 steps of the two staves and 2.5 steps of margin above and
        // below for ledger lines and notes that sit off the staff.
        double available = height - HeaderHeight - ProgressHeight;
        int rows = Math.Clamp((int)Math.Floor(available / (MinSpacing * RowSteps)), 1, MaxSystems);
        double spacing = Math.Clamp(available / (rows * RowSteps), MinSpacing, MaxSpacing);
        double lineStep = spacing / 2;
        double rowHeight = available / rows;

        // Clefs, key signature and the 4/4 meter sit left of the first note of every system: the clef
        // at 14-40, the key signature from 46 on (pushed right when the music-font clef is wider), the
        // meter after it, and room left of an accidental on the first note of the bar.
        var key = score.Key;
        double keyX = Glyphs.IsMusicFont ? Math.Max(46, 14 + spacing * 2.85 + spacing * 0.3) : 46;
        double keyStep = KeySymbolStep(key, spacing, pixelsPerDip);
        double meterCx = keyX + key.AccidentalCount * keyStep + spacing * 1.1;
        double left = meterCx + spacing * 2.7;
        double right = 14;
        double usable = Math.Max(1, width - left - right);

        for (int row = 0; row < rows; row++)
        {
            int index = currentIndex + row;
            if (index >= score.Measures.Count)
                break;

            // The page scrolls: row 0 is always the measure being played, the rows below are the next ones.
            // The ten steps of the two staves (4 + 2 gap + 4) are centred in the row, which leaves room
            // above and below for ledger lines and for notes that sit just off the staff.
            double top = HeaderHeight + row * rowHeight + Math.Max(0, (rowHeight - 10 * spacing) / 2);
            double trebleTop = top;
            double trebleBottom = trebleTop + 4 * spacing;
            double bassTop = trebleBottom + 2 * spacing;
            double bassBottom = bassTop + 4 * spacing;

            var rowMeasure = score.Measures[index];
            DrawStaves(dc, width, trebleTop, trebleBottom, bassTop, bassBottom, spacing);
            DrawClefsAndMeter(dc, trebleTop, trebleBottom, bassTop, bassBottom, spacing, pixelsPerDip, key, keyStep, meterCx, keyX);

            var layouts = rowMeasure.Chords
                .Select(chord => CreateLayout(chord, left, usable, lineStep, trebleBottom, bassBottom))
                .ToList();

            DrawBeams(dc, rowMeasure, layouts, spacing);
            foreach (var layout in layouts)
                DrawChord(dc, layout, spacing);
            DrawTies(dc, layouts, spacing, left, width - 10);

            if (row == 0)
                DrawPlayLine(dc, rowMeasure, left, usable, trebleTop - spacing, bassBottom + spacing);
        }

        if (Notes.Count == 0)
            DrawEmptyHint(dc, width, height, pixelsPerDip);

        DrawProgress(dc, measure, width, height);
    }

    private void DrawEmptyHint(DrawingContext dc, double width, double height, double pixelsPerDip)
    {
        var hint = new FormattedText(
            "Open a song to see its score here, in step with the falling notes",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 12.5,
            new SolidColorBrush(MutedTextColor), pixelsPerDip);
        double cx = Math.Max(hint.Width / 2 + 14, width / 2);
        double cy = (HeaderHeight + height - ProgressHeight) / 2;
        dc.DrawText(hint, new Point(cx - hint.Width / 2, cy - hint.Height / 2));
    }

    /// <summary>Where a chord lands on the staff: its x, the y of every head and its staff's bottom line.</summary>
    private sealed class ChordLayout
    {
        public required SheetChord Chord { get; init; }
        public required double X { get; init; }
        public required double[] Ys { get; init; }
        public required double StaffBottom { get; init; }
    }

    private static ChordLayout CreateLayout(
        SheetChord chord, double left, double usable, double lineStep, double trebleBottom, double bassBottom)
    {
        double x = left + chord.StartDivision / (double)SheetMusicScore.MeasureDivisions * usable;
        double staffBottom = chord.Staff == SheetStaff.Treble ? trebleBottom : bassBottom;
        return new ChordLayout
        {
            Chord = chord,
            X = x,
            StaffBottom = staffBottom,
            Ys = chord.Heads.Select(h => staffBottom - h.StaffPosition * lineStep).ToArray()
        };
    }

    private Color NoteColorOf(SheetChord chord)
    {
        if (chord.IsActiveAt(CurrentTime))
            return chord.Staff == SheetStaff.Treble ? RightHandColor : LeftHandColor;
        bool played = chord.Heads.All(h => h.Note.EndTimeSeconds <= CurrentTime);
        return played ? PlayedNoteColor : FutureNoteColor;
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

        if (BravuraTypeface.Value is { } bravura)
        {
            // Tempo mark: the quarter note in the music font, then the text on the same baseline.
            var tail = new FormattedText(
                $" = {SheetMusicScore.TempoBpm:0}  ·  {SheetMusicScore.BeatsPerMeasure}/4",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, 12, brush, pixelsPerDip);
            double rightEdge = width - 14;
            dc.DrawText(tail, new Point(rightEdge - tail.Width, 8));
            var note = new FormattedText(
                SheetMusicFont.QuarterNote, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bravura, 12.5, brush, pixelsPerDip);
            dc.DrawText(note, new Point(rightEdge - tail.Width - note.Width, 8 + tail.Baseline - note.Baseline));
            return;
        }

        var right = new FormattedText(
            $"{SheetMusicGlyphs.Fallback.QuarterNote} = {SheetMusicScore.TempoBpm:0}  ·  {SheetMusicScore.BeatsPerMeasure}/4",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, 12, brush, pixelsPerDip);
        dc.DrawText(right, new Point(width - 14 - right.Width, 8));
    }

    private void DrawStaves(
        DrawingContext dc, double width,
        double trebleTop, double trebleBottom, double bassTop, double bassBottom,
        double spacing)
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
    }

    private static void DrawClefsAndMeter(
        DrawingContext dc,
        double trebleTop, double trebleBottom, double bassTop, double bassBottom,
        double spacing, double pixelsPerDip, KeySignature key, double keyStep, double meterCx, double keyX)
    {
        var ink = new SolidColorBrush(BarLineColor);
        var glyphs = Glyphs;
        var treblePositions = key.IsFlatKey ? TrebleFlatPositions : TrebleSharpPositions;
        var bassPositions = key.IsFlatKey ? BassFlatPositions : BassSharpPositions;
        double lineStep = spacing / 2;

        if (BravuraTypeface.Value is { } bravura)
        {
            // SMuFL clefs: the baseline is on the line the clef names — G4 (second from the bottom) for the
            // treble clef and F3 (second from the top) for the bass clef.
            double em = SheetMusicFont.EmSize(spacing);
            var trebleClef = FormattedMusicGlyph(glyphs.TrebleClef, bravura, em, ink, pixelsPerDip);
            dc.DrawText(trebleClef, new Point(14, trebleBottom - spacing - trebleClef.Baseline));
            var bassClef = FormattedMusicGlyph(glyphs.BassClef, bravura, em, ink, pixelsPerDip);
            dc.DrawText(bassClef, new Point(14, bassTop + spacing - bassClef.Baseline));

            // Key signature: sharps or flats in order, each with its baseline on the staff line or space it names.
            int count = key.AccidentalCount;
            if (count > 0)
            {
                string glyph = key.IsFlatKey ? SheetMusicFont.Flat : SheetMusicFont.Sharp;
                for (int i = 0; i < count; i++)
                {
                    double cx = keyX + i * keyStep + keyStep / 2;
                    DrawMusicGlyphCentered(dc, glyph, bravura, em, cx, trebleBottom - treblePositions[i] * lineStep, ink, pixelsPerDip);
                    DrawMusicGlyphCentered(dc, glyph, bravura, em, cx, bassBottom - bassPositions[i] * lineStep, ink, pixelsPerDip);
                }
            }
        }
        else
        {
            double clefSize = spacing * 4.2;

            // Treble clef curls around the G4 line (second from the bottom); bass clef around F3 (second from the top).
            var treble = new FormattedText(glyphs.TrebleClef, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, clefSize, ink, pixelsPerDip);
            dc.DrawText(treble, new Point(14, trebleBottom - spacing - treble.Height / 2));

            var bass = new FormattedText(glyphs.BassClef, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, clefSize, ink, pixelsPerDip);
            dc.DrawText(bass, new Point(14, bassTop + spacing - bass.Height / 2));

            // Key signature: sharps or flats in order, each on the staff line or space it names.
            int count = key.AccidentalCount;
            if (count > 0)
            {
                string glyph = key.IsFlatKey ? SheetMusicGlyphs.Fallback.Flat : SheetMusicGlyphs.Fallback.Sharp;
                for (int i = 0; i < count; i++)
                {
                    var sign = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, spacing * 2.0, ink, pixelsPerDip);
                    double x = keyX + i * keyStep + (keyStep - sign.Width) / 2;
                    dc.DrawText(sign, new Point(x, trebleBottom - treblePositions[i] * lineStep - sign.Height / 2));
                    dc.DrawText(sign, new Point(x, bassBottom - bassPositions[i] * lineStep - sign.Height / 2));
                }
            }
        }

        // 4/4 on both staves after the key signature: the two digits fill the four spaces of each staff.
        double meterSize = spacing * 1.9;
        foreach (double top in new[] { trebleTop, bassTop })
        {
            var upper = new FormattedText("4", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, meterSize, ink, pixelsPerDip);
            var lower = new FormattedText("4", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, meterSize, ink, pixelsPerDip);
            dc.DrawText(upper, new Point(meterCx - upper.Width / 2, top + spacing - upper.Height / 2));
            dc.DrawText(lower, new Point(meterCx - lower.Width / 2, top + 3 * spacing - lower.Height / 2));
        }
    }

    /// <summary>Horizontal advance of one key-signature symbol (measured, so the meter lands right after it).</summary>
    private static double KeySymbolStep(KeySignature key, double spacing, double pixelsPerDip)
    {
        if (key.AccidentalCount == 0)
            return 0;

        if (BravuraTypeface.Value is { } bravura)
        {
            string smufl = key.IsFlatKey ? SheetMusicFont.Flat : SheetMusicFont.Sharp;
            var music = FormattedMusicGlyph(smufl, bravura, SheetMusicFont.EmSize(spacing), Brushes.White, pixelsPerDip);
            return music.Width * 1.06;
        }

        string glyph = key.IsFlatKey ? SheetMusicGlyphs.Fallback.Flat : SheetMusicGlyphs.Fallback.Sharp;
        var sign = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicTypeface, spacing * 2.0, Brushes.White, pixelsPerDip);
        return sign.Width * 0.85;
    }

    private static FormattedText FormattedMusicGlyph(string glyph, Typeface typeface, double emSize, Brush brush, double pixelsPerDip) =>
        new(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, emSize, brush, pixelsPerDip);

    /// <summary>
    /// Places a SMuFL glyph the way the font registers it: the baseline lies on <paramref name="baselineY"/>
    /// (the staff position the glyph belongs to) and the ink is centred horizontally on <paramref name="cx"/>.
    /// </summary>
    private static void DrawMusicGlyphCentered(
        DrawingContext dc, string glyph, Typeface typeface, double emSize, double cx, double baselineY, Brush brush, double pixelsPerDip)
    {
        var text = FormattedMusicGlyph(glyph, typeface, emSize, brush, pixelsPerDip);
        dc.DrawText(text, new Point(cx - text.Width / 2, baselineY - text.Baseline));
    }

    private void DrawChord(DrawingContext dc, ChordLayout layout, double spacing)
    {
        var chord = layout.Chord;
        double x = layout.X;
        double[] ys = layout.Ys;
        double staffBottom = layout.StaffBottom;
        double lineStep = spacing / 2;

        Color noteColor = NoteColorOf(chord);
        // Written value from the core: dotted lengths keep their base (dotted quarter = quarter value).
        int baseDivisions = chord.BaseDivisions;
        bool hollow = baseDivisions >= 960;        // half note and whole note have open heads
        bool hasStem = baseDivisions < 1920 && chord.BeamLevel == 0; // beamed chords get their stems from DrawBeams
        int flags = baseDivisions >= 480 ? 0 : baseDivisions >= 240 ? 1 : baseDivisions >= 120 ? 2 : 3;

        double headWidth = spacing * 1.15;
        double headHeight = spacing * 0.82;

        // Ledger lines: every second step beyond the staff is a short line.
        var noteBrush = new SolidColorBrush(noteColor);
        noteBrush.Freeze();

        if (chord.IsActiveAt(CurrentTime))
        {
            foreach (double y in ys)
            {
                var glow = new SolidColorBrush(Color.FromArgb(70, noteColor.R, noteColor.G, noteColor.B));
                dc.DrawEllipse(glow, null, new Point(x, y), headWidth * 1.15, headHeight * 1.25);
            }
        }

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
        // Beamed chords get their stems and beams from DrawBeams instead.
        if (hasStem)
        {
            bool stemUp = chord.StemUp;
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

        // Augmentation dots: to the right of the head, lifted into the space above when the head sits on a line.
        if (chord.IsDotted)
        {
            double radius = Math.Max(1.2, spacing * 0.21);
            double dotX = x + headWidth * 0.95;
            for (int i = 0; i < chord.Heads.Count; i++)
            {
                bool onLine = chord.Heads[i].StaffPosition % 2 == 0;
                double dotY = onLine ? ys[i] - lineStep : ys[i];
                dc.DrawEllipse(noteBrush, null, new Point(dotX, dotY), radius, radius);
            }
        }

        // Accidentals sit to the left of the heads: sharp, flat or natural as the key signature requires
        // (staggered left when a chord has more than one).
        double pixelsPerDip = GetPixelsPerDip();
        var glyphs = Glyphs;
        var signFace = BravuraTypeface.Value ?? MusicTypeface;
        double signSize = glyphs.IsMusicFont ? SheetMusicFont.EmSize(spacing) : spacing * 2.0;
        int accidentalIndex = 0;
        for (int i = 0; i < chord.Heads.Count; i++)
        {
            var head = chord.Heads[i];
            if (head.Accidental == NoteAccidental.None)
                continue;

            string glyph = glyphs.Accidental(head.Accidental);
            var sign = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, signFace, signSize, noteBrush, pixelsPerDip);
            double rightEdge = x - headWidth * 0.9 - (accidentalIndex % 2) * spacing * 0.8;
            // SMuFL registration: the baseline sits at the head's staff position and the ink ends at the right edge.
            dc.DrawText(sign, new Point(rightEdge - sign.Width, glyphs.IsMusicFont ? ys[i] - sign.Baseline : ys[i] - sign.Height / 2));
            accidentalIndex++;
        }
    }

    /// <summary>
    /// Stems and beams of one measure: every beam group gets stems up (or down) to a shared beam line,
    /// a primary beam across the whole group, and shorter beams for the chords that carry them.
    /// </summary>
    private void DrawBeams(DrawingContext dc, SheetMeasure measure, IReadOnlyList<ChordLayout> layouts, double spacing)
    {
        if (measure.BeamGroups.Count == 0)
            return;

        var layoutByChord = new Dictionary<SheetChord, ChordLayout>(ReferenceEqualityComparer.Instance);
        foreach (var layout in layouts)
            layoutByChord[layout.Chord] = layout;

        double headWidth = spacing * 1.15;
        double thickness = spacing * 0.5;
        double gap = spacing * 0.3;
        double pitch = thickness + gap;
        double stemWidth = Math.Max(1.2, spacing * 0.16);

        foreach (var group in measure.BeamGroups)
        {
            var groupLayouts = group.Chords.Select(c => layoutByChord[c]).ToList();
            bool stemUp = group.StemUp;
            double stemOffset = (stemUp ? 0.48 : -0.48) * headWidth;
            double[] stemXs = groupLayouts.Select(l => l.X + stemOffset).ToArray();

            // Inner edge of the primary beam, placed 3.4 spaces beyond the group's outermost head.
            double edgeY = stemUp
                ? groupLayouts.Min(l => l.Ys.Min()) - 3.4 * spacing
                : groupLayouts.Max(l => l.Ys.Max()) + 3.4 * spacing;

            // Stems: from each chord's far head to the outermost beam.
            double stemEndY = stemUp
                ? edgeY + (group.Beams - 1) * pitch + thickness
                : edgeY - (group.Beams - 1) * pitch - thickness;
            for (int i = 0; i < groupLayouts.Count; i++)
            {
                var stem = new Pen(new SolidColorBrush(NoteColorOf(group.Chords[i])), stemWidth)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Flat
                };
                stem.Freeze();
                double baseY = stemUp ? groupLayouts[i].Ys.Max() : groupLayouts[i].Ys.Min();
                dc.DrawLine(stem, new Point(stemXs[i], baseY), new Point(stemXs[i], stemEndY));
            }

            // Beam ink follows the group state: sounding chords light it in the hand colour,
            // a group still to come is bright, a finished one is dimmed.
            var activeChord = group.Chords.FirstOrDefault(c => c.IsActiveAt(CurrentTime));
            Color beamColor = activeChord is not null ? NoteColorOf(activeChord)
                : group.Chords.Any(c => c.Heads.Any(h => h.Note.EndTimeSeconds > CurrentTime)) ? FutureNoteColor
                : PlayedNoteColor;
            var beamBrush = new SolidColorBrush(beamColor);
            beamBrush.Freeze();

            // Primary beam across the whole group.
            dc.DrawRectangle(beamBrush, null, new Rect(
                stemXs[0], stemUp ? edgeY : edgeY - thickness, stemXs[^1] - stemXs[0], thickness));

            // Extra beams: contiguous runs of chords that need that many beams; a run of one gets a stub.
            for (int level = 2; level <= group.Beams; level++)
            {
                double offset = (level - 1) * pitch;
                double y = stemUp ? edgeY + offset : edgeY - offset - thickness;
                int i = 0;
                while (i < groupLayouts.Count)
                {
                    if (group.Chords[i].BeamLevel < level) { i++; continue; }
                    int j = i;
                    while (j + 1 < groupLayouts.Count && group.Chords[j + 1].BeamLevel >= level)
                        j++;

                    if (j > i)
                    {
                        dc.DrawRectangle(beamBrush, null, new Rect(stemXs[i], y, stemXs[j] - stemXs[i], thickness));
                    }
                    else
                    {
                        double stub = spacing;
                        bool towardRight = i < groupLayouts.Count - 1;
                        dc.DrawRectangle(beamBrush, null, towardRight
                            ? new Rect(stemXs[i], y, stub, thickness)
                            : new Rect(stemXs[i] - stub, y, stub, thickness));
                    }
                    i = j + 1;
                }
            }
        }
    }

    /// <summary>
    /// Ties over the bar lines: a note held past the closing bar line leaves an arc from its head
    /// toward the right edge, and the continuation at the start of the next system receives an arc
    /// coming in from the left. Ties sit on the side away from the stem.
    /// </summary>
    private void DrawTies(DrawingContext dc, IReadOnlyList<ChordLayout> layouts, double spacing, double left, double rightEdge)
    {
        double headWidth = spacing * 1.15;
        double incomingStartX = left - spacing * 1.7;
        double outgoingEndX = rightEdge - spacing * 0.35;
        double penWidth = Math.Max(1.2, spacing * 0.15);

        foreach (var layout in layouts)
        {
            var chord = layout.Chord;
            var brush = new SolidColorBrush(NoteColorOf(chord));
            brush.Freeze();
            double controlOffset = (chord.StemUp ? 1 : -1) * spacing * 1.25;

            for (int i = 0; i < chord.Heads.Count; i++)
            {
                var head = chord.Heads[i];
                double y = layout.Ys[i];
                if (head.TiedFromPrevious)
                    DrawTie(dc, incomingStartX, layout.X - headWidth * 0.55, y, controlOffset, penWidth, brush);
                if (head.TiedToNext)
                    DrawTie(dc, layout.X + headWidth * 0.55, outgoingEndX, y, controlOffset, penWidth, brush);
            }
        }
    }

    private static void DrawTie(DrawingContext dc, double x1, double x2, double y, double controlOffset, double penWidth, Brush brush)
    {
        if (x2 - x1 < 2)
            return;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x1, y), isFilled: false, isClosed: false);
            ctx.QuadraticBezierTo(new Point((x1 + x2) / 2, y + controlOffset), new Point(x2, y), isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        var pen = new Pen(brush, penWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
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