using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;
using SkiaSharp;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Draws the sheet-music panel into exported video frames with SkiaSharp, the same score the live
/// view shows: the measure being played on two staves (right hand treble, left hand bass), with the
/// key signature, beams, dots and accidentals from <see cref="SheetMusicScore"/>. Sounding notes are
/// lit in their hand colour, played notes are dimmed, upcoming notes are bright, and a play line
/// sweeps the bar in step with the falling notes.
/// </summary>
public static class SheetMusicOverlay
{
    private static readonly SKColor PanelColor = new(16, 15, 19, 236);
    private static readonly SKColor PanelBorderColor = new(58, 54, 60);
    private static readonly SKColor StaffLineColor = new(92, 87, 100);
    private static readonly SKColor BarLineColor = new(138, 132, 146);
    private static readonly SKColor FutureNoteColor = new(238, 244, 250);
    private static readonly SKColor PlayedNoteColor = new(106, 101, 112);
    private static readonly SKColor MutedTextColor = new(170, 163, 173);
    private static readonly SKColor AccentColor = new(79, 195, 247);

    // Staff positions of the key-signature symbols: sharps F C G D A E B, flats B E A D G C F.
    private static readonly int[] TrebleSharpPositions = { 8, 5, 9, 6, 3, 7, 4 };
    private static readonly int[] BassSharpPositions = { 6, 3, 7, 4, 1, 5, 2 };
    private static readonly int[] TrebleFlatPositions = { 4, 7, 3, 6, 2, 5, 1 };
    private static readonly int[] BassFlatPositions = { 2, 5, 1, 4, 0, 3, -1 };

    private static SKTypeface? _musicTypeface;
    private static SKTypeface? _textTypeface;

    // Bravura (SMuFL) when the bundled font file loads; Segoe UI Symbol is only the fallback.
    private static readonly Lazy<SKTypeface?> Bravura = new(() =>
        SheetMusicFont.Exists ? SKTypeface.FromFile(SheetMusicFont.FilePath) : null);

    private static SheetMusicGlyphs Glyphs => Bravura.Value is null ? SheetMusicGlyphs.Fallback : SheetMusicGlyphs.MusicFont;

    private static SKTypeface MusicTypeface =>
        Bravura.Value ?? (_musicTypeface ??= SKTypeface.FromFamilyName("Segoe UI Symbol") ?? SKTypeface.Default);

    private static SKTypeface TextTypeface =>
        _textTypeface ??= SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                          ?? SKTypeface.Default;

    /// <summary>
    /// Where the panel sits in a frame: the top-left corner. It takes a little under half the width
    /// in landscape frames and nearly the full width in portrait (Shorts) frames.
    /// </summary>
    public static SKRect PanelRect(int frameWidth, int frameHeight)
    {
        float margin = Math.Max(8, Math.Min(frameWidth, frameHeight) * 0.02f);
        float width = frameHeight > frameWidth
            ? frameWidth - 2 * margin
            : Math.Min(frameWidth * 0.46f, frameHeight * 0.95f);
        return new SKRect(margin, margin, margin + width, margin + width * 0.52f);
    }

    /// <summary>Draws the measure sounding at <paramref name="timeSeconds"/> in the panel.</summary>
    public static void Draw(SKCanvas canvas, SheetMusicScore score, double timeSeconds, SKRect panel, SKColor leftHandColor, SKColor rightHandColor)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(score);

        float spacing = panel.Height / 17f; // 2 header + 2.5 top margin + 10 staves + 2.5 bottom margin
        float lineStep = spacing / 2f;
        float headerHeight = spacing * 2f;

        using (var fill = new SKPaint { IsAntialias = true, Color = PanelColor })
            canvas.DrawRoundRect(panel, spacing * 0.5f, spacing * 0.5f, fill);
        using (var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1f, spacing * 0.06f),
            Color = PanelBorderColor
        })
            canvas.DrawRoundRect(panel, spacing * 0.5f, spacing * 0.5f, border);

        var measure = score.MeasureAt(timeSeconds);
        DrawHeader(canvas, score, measure, panel, spacing, headerHeight);

        float trebleTop = panel.Top + headerHeight + 2.5f * spacing;
        float trebleBottom = trebleTop + 4 * spacing;
        float bassTop = trebleBottom + 2 * spacing;
        float bassBottom = bassTop + 4 * spacing;

        var key = score.Key;
        float keyX = panel.Left + spacing * 3.65f;
        float keyStep = KeySymbolStep(key, spacing);
        float meterCx = keyX + key.AccidentalCount * keyStep + spacing * 1.1f;
        float left = meterCx + spacing * 2.7f;
        float right = panel.Right - spacing * 0.9f;
        float usable = Math.Max(1f, right - left);

        DrawStaves(canvas, panel, trebleTop, trebleBottom, bassTop, bassBottom, spacing);
        DrawClefs(canvas, panel.Left, trebleTop, trebleBottom, bassTop, bassBottom, spacing);
        DrawKeySignature(canvas, key, keyX, keyStep, trebleBottom, bassBottom, spacing, lineStep);
        DrawMeter(canvas, meterCx, trebleTop, bassTop, spacing, lineStep);

        var layouts = new List<ChordLayout>(measure.Chords.Count);
        foreach (var chord in measure.Chords)
        {
            float x = left + chord.StartDivision / (float)SheetMusicScore.MeasureDivisions * usable;
            float staffBottom = chord.Staff == SheetStaff.Treble ? trebleBottom : bassBottom;
            layouts.Add(new ChordLayout(chord, x, staffBottom, chord.Heads.Select(h => staffBottom - h.StaffPosition * lineStep).ToArray()));
        }

        DrawBeams(canvas, measure, layouts, spacing, timeSeconds, leftHandColor, rightHandColor);
        foreach (var layout in layouts)
            DrawChord(canvas, layout, spacing, timeSeconds, leftHandColor, rightHandColor);
        DrawTies(canvas, layouts, spacing, left, right, timeSeconds, leftHandColor, rightHandColor);

        DrawPlayLine(canvas, measure, timeSeconds, left, usable, trebleTop - spacing, bassBottom + spacing, spacing);
    }

    private readonly record struct ChordLayout(SheetChord Chord, float X, float StaffBottom, float[] Ys);

    private static SKRect Oval(float cx, float cy, float rx, float ry) => new(cx - rx, cy - ry, cx + rx, cy + ry);

    private static void DrawTextCentered(SKCanvas canvas, string text, float cx, float cy, SKPaint paint)
    {
        var metrics = paint.FontMetrics;
        float baseline = cy - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText(text, cx - paint.MeasureText(text) / 2f, baseline, paint);
    }

    private static SKColor NoteColor(SheetChord chord, double timeSeconds, SKColor leftHandColor, SKColor rightHandColor)
    {
        if (chord.IsActiveAt(timeSeconds))
            return chord.Staff == SheetStaff.Treble ? rightHandColor : leftHandColor;
        bool played = chord.Heads.All(h => h.Note.EndTimeSeconds <= timeSeconds);
        return played ? PlayedNoteColor : FutureNoteColor;
    }

    private static void DrawHeader(SKCanvas canvas, SheetMusicScore score, SheetMeasure measure, SKRect panel, float spacing, float headerHeight)
    {
        float cy = panel.Top + headerHeight * 0.5f;
        using var text = new SKPaint { IsAntialias = true, Typeface = TextTypeface, TextSize = spacing * 0.72f, Color = MutedTextColor };
        var metrics = text.FontMetrics;
        float baseline = cy - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText($"Measure {measure.Number} / {score.Measures.Count}", panel.Left + spacing * 0.5f, baseline, text);

        float rightEdge = panel.Right - spacing * 0.5f;
        if (Bravura.Value is { } bravura)
        {
            using var tempo = new SKPaint
            {
                IsAntialias = true,
                Typeface = TextTypeface,
                TextSize = spacing * 0.72f,
                TextAlign = SKTextAlign.Right,
                Color = MutedTextColor
            };
            string tail = $" = {SheetMusicScore.TempoBpm:0}  ·  {SheetMusicScore.BeatsPerMeasure}/4";
            canvas.DrawText(tail, rightEdge, baseline, tempo);

            // metNoteQuarterUp: its stem rises 3.5 staff spaces above the baseline and its head dips 0.56
            // below, so the middle of the note sits 0.37 em above the baseline; centre that on the header line.
            using var note = new SKPaint { IsAntialias = true, Typeface = bravura, TextSize = spacing * 0.75f, Color = MutedTextColor };
            float noteAdvance = note.MeasureText(SheetMusicFont.QuarterNote);
            canvas.DrawText(SheetMusicFont.QuarterNote, rightEdge - tempo.MeasureText(tail) - noteAdvance, cy + spacing * 0.75f * 0.37f, note);
            return;
        }

        using var fallback = new SKPaint
        {
            IsAntialias = true,
            Typeface = MusicTypeface,
            TextSize = spacing * 0.72f,
            TextAlign = SKTextAlign.Right,
            Color = MutedTextColor
        };
        canvas.DrawText(
            $"{SheetMusicGlyphs.Fallback.QuarterNote} = {SheetMusicScore.TempoBpm:0}  ·  {SheetMusicScore.BeatsPerMeasure}/4",
            rightEdge, baseline, fallback);
    }

    private static void DrawStaves(SKCanvas canvas, SKRect panel, float trebleTop, float trebleBottom, float bassTop, float bassBottom, float spacing)
    {
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, spacing * 0.05f), Color = StaffLineColor };
        for (int i = 0; i < 5; i++)
        {
            float ty = trebleTop + i * spacing;
            float by = bassTop + i * spacing;
            canvas.DrawLine(panel.Left + spacing * 0.4f, ty, panel.Right - spacing * 0.4f, ty, line);
            canvas.DrawLine(panel.Left + spacing * 0.4f, by, panel.Right - spacing * 0.4f, by, line);
        }

        // Thin system-start line by the clefs and the closing bar line.
        using var bar = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1.4f, spacing * 0.09f), Color = BarLineColor };
        float startX = panel.Left + spacing * 0.4f;
        float endX = panel.Right - spacing * 0.4f;
        canvas.DrawLine(startX, trebleTop, startX, trebleBottom, bar);
        canvas.DrawLine(startX, bassTop, startX, bassBottom, bar);
        canvas.DrawLine(endX, trebleTop, endX, trebleBottom, bar);
        canvas.DrawLine(endX, bassTop, endX, bassBottom, bar);
    }

    private static void DrawClefs(SKCanvas canvas, float panelLeft, float trebleTop, float trebleBottom, float bassTop, float bassBottom, float spacing)
    {
        float clefCx = panelLeft + spacing * 2.0f;
        if (Bravura.Value is { } bravura)
        {
            // SMuFL clefs: the baseline is on the line the clef names — G4 (second from the bottom) for
            // the treble clef and F3 (second from the top) for the bass clef.
            using var music = new SKPaint { IsAntialias = true, Typeface = bravura, TextSize = spacing * 4f, Color = BarLineColor };
            DrawMusicGlyphCentered(canvas, music, SheetMusicFont.TrebleClef, clefCx, trebleBottom - spacing);
            DrawMusicGlyphCentered(canvas, music, SheetMusicFont.BassClef, clefCx, bassTop + spacing);
            return;
        }

        using var ink = new SKPaint { IsAntialias = true, Typeface = MusicTypeface, TextSize = spacing * 4.2f, Color = BarLineColor };
        // The treble clef curls around the G4 line (second from the bottom); the bass clef around F3 (second from the top).
        DrawTextCentered(canvas, SheetMusicGlyphs.Fallback.TrebleClef, clefCx, trebleBottom - spacing, ink);
        DrawTextCentered(canvas, SheetMusicGlyphs.Fallback.BassClef, clefCx, bassTop + spacing, ink);
    }

    /// <summary>
    /// Places a SMuFL glyph the way the font registers it: the baseline lies on <paramref name="baselineY"/>
    /// (the staff position the glyph belongs to) and the ink is centred horizontally on <paramref name="cx"/>.
    /// </summary>
    private static void DrawMusicGlyphCentered(SKCanvas canvas, SKPaint paint, string glyph, float cx, float baselineY)
    {
        var bounds = new SKRect();
        paint.MeasureText(glyph, ref bounds);
        canvas.DrawText(glyph, cx - (bounds.Left + bounds.Right) / 2f, baselineY, paint);
    }

    /// <summary>Horizontal advance of one key-signature symbol at this staff scale.</summary>
    private static float KeySymbolStep(KeySignature key, float spacing)
    {
        if (key.AccidentalCount == 0)
            return 0;

        if (Bravura.Value is { } bravura)
        {
            using var music = new SKPaint { Typeface = bravura, TextSize = spacing * 4f };
            return music.MeasureText(key.IsFlatKey ? SheetMusicFont.Flat : SheetMusicFont.Sharp) * 1.06f;
        }

        using var sign = new SKPaint { Typeface = MusicTypeface, TextSize = spacing * 2f };
        return sign.MeasureText(key.IsFlatKey ? SheetMusicGlyphs.Fallback.Flat : SheetMusicGlyphs.Fallback.Sharp) * 0.85f;
    }

    private static void DrawKeySignature(SKCanvas canvas, KeySignature key, float keyX, float keyStep, float trebleBottom, float bassBottom, float spacing, float lineStep)
    {
        int count = key.AccidentalCount;
        if (count == 0)
            return;

        var treblePositions = key.IsFlatKey ? TrebleFlatPositions : TrebleSharpPositions;
        var bassPositions = key.IsFlatKey ? BassFlatPositions : BassSharpPositions;

        if (Bravura.Value is { } bravura)
        {
            string smufl = key.IsFlatKey ? SheetMusicFont.Flat : SheetMusicFont.Sharp;
            using var music = new SKPaint { IsAntialias = true, Typeface = bravura, TextSize = spacing * 4f, Color = BarLineColor };
            for (int i = 0; i < count; i++)
            {
                float cx = keyX + i * keyStep + keyStep / 2f;
                DrawMusicGlyphCentered(canvas, music, smufl, cx, trebleBottom - treblePositions[i] * lineStep);
                DrawMusicGlyphCentered(canvas, music, smufl, cx, bassBottom - bassPositions[i] * lineStep);
            }
            return;
        }

        string glyph = key.IsFlatKey ? SheetMusicGlyphs.Fallback.Flat : SheetMusicGlyphs.Fallback.Sharp;
        using var sign = new SKPaint { IsAntialias = true, Typeface = MusicTypeface, TextSize = spacing * 2f, Color = BarLineColor };
        for (int i = 0; i < count; i++)
        {
            float cx = keyX + i * keyStep + keyStep / 2f;
            DrawTextCentered(canvas, glyph, cx, trebleBottom - treblePositions[i] * lineStep, sign);
            DrawTextCentered(canvas, glyph, cx, bassBottom - bassPositions[i] * lineStep, sign);
        }
    }

    private static void DrawMeter(SKCanvas canvas, float meterCx, float trebleTop, float bassTop, float spacing, float lineStep)
    {
        using var digit = new SKPaint { IsAntialias = true, Typeface = TextTypeface, TextSize = spacing * 1.9f, Color = BarLineColor };
        foreach (float top in new[] { trebleTop, bassTop })
        {
            DrawTextCentered(canvas, "4", meterCx, top + 2 * lineStep, digit);
            DrawTextCentered(canvas, "4", meterCx, top + 6 * lineStep, digit);
        }
    }

    private static void DrawChord(SKCanvas canvas, ChordLayout layout, float spacing, double timeSeconds, SKColor leftHandColor, SKColor rightHandColor)
    {
        var chord = layout.Chord;
        float x = layout.X;
        float[] ys = layout.Ys;
        float lineStep = spacing / 2f;

        SKColor noteColor = NoteColor(chord, timeSeconds, leftHandColor, rightHandColor);
        int baseDivisions = chord.BaseDivisions;
        bool hollow = baseDivisions >= 960;                          // half note and whole note have open heads
        bool hasStem = baseDivisions < 1920 && chord.BeamLevel == 0; // beamed chords get their stems from DrawBeams
        int flags = baseDivisions >= 480 ? 0 : baseDivisions >= 240 ? 1 : baseDivisions >= 120 ? 2 : 3;

        float headWidth = spacing * 1.15f;
        float headHeight = spacing * 0.82f;

        using var notePaint = new SKPaint { IsAntialias = true, Color = noteColor };

        if (chord.IsActiveAt(timeSeconds))
        {
            using var glow = new SKPaint { IsAntialias = true, Color = noteColor.WithAlpha(70) };
            foreach (float y in ys)
                canvas.DrawOval(Oval(x, y, headWidth * 1.15f, headHeight * 1.25f), glow);
        }

        // Ledger lines: every second step beyond the staff is a short line.
        using (var ledger = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, spacing * 0.08f), Color = noteColor })
        {
            foreach (int position in chord.Heads.Select(h => h.StaffPosition))
            {
                for (int p = -2; p >= position; p -= 2)
                    canvas.DrawLine(x - spacing * 0.85f, layout.StaffBottom - p * lineStep, x + spacing * 0.85f, layout.StaffBottom - p * lineStep, ledger);
                for (int p = 10; p <= position; p += 2)
                    canvas.DrawLine(x - spacing * 0.85f, layout.StaffBottom - p * lineStep, x + spacing * 0.85f, layout.StaffBottom - p * lineStep, ledger);
            }
        }

        // Stems and flags first, then the heads on top so stems come out of the head edge.
        if (hasStem)
        {
            bool stemUp = chord.StemUp;
            float stemX = stemUp ? x + headWidth * 0.48f : x - headWidth * 0.48f;
            float tipY = stemUp ? ys.Min() - 3.4f * spacing : ys.Max() + 3.4f * spacing;
            float baseY = stemUp ? ys.Max() : ys.Min();
            using (var stem = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1.2f, spacing * 0.16f),
                StrokeCap = SKStrokeCap.Round,
                Color = noteColor
            })
                canvas.DrawLine(stemX, baseY, stemX, tipY, stem);

            for (int i = 0; i < flags; i++)
                DrawFlag(canvas, stemX, tipY + (stemUp ? i : -i) * spacing * 0.85f, spacing, stemUp, noteColor);
        }

        using var headFill = new SKPaint { IsAntialias = true, Color = noteColor };
        using var headStroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = hollow ? Math.Max(1.6f, spacing * 0.2f) : 1f,
            Color = noteColor
        };
        foreach (float y in ys)
        {
            var head = Oval(x, y, headWidth / 2f, headHeight / 2f);
            if (hollow)
                canvas.DrawOval(head, headStroke);
            else
                canvas.DrawOval(head, headFill);
        }

        // Augmentation dots: to the right of the head, lifted into the space above when the head sits on a line.
        if (chord.IsDotted)
        {
            float radius = Math.Max(1.2f, spacing * 0.21f);
            float dotX = x + headWidth * 0.95f;
            for (int i = 0; i < chord.Heads.Count; i++)
            {
                bool onLine = chord.Heads[i].StaffPosition % 2 == 0;
                float dotY = onLine ? ys[i] - lineStep : ys[i];
                canvas.DrawOval(Oval(dotX, dotY, radius, radius), headFill);
            }
        }

        // Accidentals sit to the left of the heads: sharp, flat or natural as the key signature requires
        // (staggered left when a chord has more than one).
        var glyphs = Glyphs;
        using var signPaint = new SKPaint
        {
            IsAntialias = true,
            Typeface = Bravura.Value ?? MusicTypeface,
            TextSize = glyphs.IsMusicFont ? spacing * 4f : spacing * 2f,
            Color = noteColor
        };
        int accidentalIndex = 0;
        for (int i = 0; i < chord.Heads.Count; i++)
        {
            var head = chord.Heads[i];
            if (head.Accidental == NoteAccidental.None)
                continue;

            string glyph = glyphs.Accidental(head.Accidental);
            float rightEdge = x - headWidth * 0.9f - (accidentalIndex % 2) * spacing * 0.8f;
            if (glyphs.IsMusicFont)
            {
                // SMuFL registration: the baseline sits at the head's staff position and the ink ends at the right edge.
                var bounds = new SKRect();
                signPaint.MeasureText(glyph, ref bounds);
                canvas.DrawText(glyph, rightEdge - bounds.Right, ys[i], signPaint);
            }
            else
            {
                float width = signPaint.MeasureText(glyph);
                DrawTextCentered(canvas, glyph, rightEdge - width / 2f, ys[i], signPaint);
            }
            accidentalIndex++;
        }
    }

    /// <summary>
    /// Ties over the bar lines: a note held past the closing bar line leaves an arc from its head
    /// toward the right edge, and the continuation at the start of the measure receives an arc
    /// coming in from the left. Ties sit on the side away from the stem.
    /// </summary>
    private static void DrawTies(SKCanvas canvas, IReadOnlyList<ChordLayout> layouts, float spacing, float left, float right, double timeSeconds, SKColor leftHandColor, SKColor rightHandColor)
    {
        float headWidth = spacing * 1.15f;
        float incomingStartX = left - spacing * 1.7f;
        float outgoingEndX = right + spacing * 0.45f;

        foreach (var layout in layouts)
        {
            var chord = layout.Chord;
            SKColor color = NoteColor(chord, timeSeconds, leftHandColor, rightHandColor);
            float controlOffset = (chord.StemUp ? 1f : -1f) * spacing * 1.25f;

            for (int i = 0; i < chord.Heads.Count; i++)
            {
                var head = chord.Heads[i];
                float y = layout.Ys[i];
                if (head.TiedFromPrevious)
                    DrawTie(canvas, incomingStartX, layout.X - headWidth * 0.55f, y, controlOffset, spacing, color);
                if (head.TiedToNext)
                    DrawTie(canvas, layout.X + headWidth * 0.55f, outgoingEndX, y, controlOffset, spacing, color);
            }
        }
    }

    private static void DrawTie(SKCanvas canvas, float x1, float x2, float y, float controlOffset, float spacing, SKColor color)
    {
        if (x2 - x1 < 2f)
            return;

        using var path = new SKPath();
        path.MoveTo(x1, y);
        path.QuadTo((x1 + x2) / 2f, y + controlOffset, x2, y);
        using var pen = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.2f, spacing * 0.15f),
            StrokeCap = SKStrokeCap.Round,
            Color = color
        };
        canvas.DrawPath(path, pen);
    }

    /// <summary>One flag curling off the stem tip (stem up: to the right and down; stem down: right and up).</summary>
    private static void DrawFlag(SKCanvas canvas, float stemX, float tipY, float spacing, bool stemUp, SKColor color)
    {
        float f = spacing * 1.05f;
        float dirY = stemUp ? 1 : -1;

        using var path = new SKPath();
        path.MoveTo(stemX, tipY);
        path.QuadTo(stemX + f * 1.25f, tipY + dirY * f * 0.12f, stemX + f * 0.9f, tipY + dirY * f * 0.55f);
        path.QuadTo(stemX + f * 0.7f, tipY + dirY * f * 0.85f, stemX + f * 0.35f, tipY + dirY * f * 1.15f);
        using var pen = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.4f, spacing * 0.22f),
            StrokeCap = SKStrokeCap.Round,
            Color = color
        };
        canvas.DrawPath(path, pen);
    }

    /// <summary>Stems and beams of one measure, shared beam lines for every group (as in the live view).</summary>
    private static void DrawBeams(SKCanvas canvas, SheetMeasure measure, IReadOnlyList<ChordLayout> layouts, float spacing, double timeSeconds, SKColor leftHandColor, SKColor rightHandColor)
    {
        if (measure.BeamGroups.Count == 0)
            return;

        var layoutByChord = new Dictionary<SheetChord, ChordLayout>(ReferenceEqualityComparer.Instance);
        foreach (var layout in layouts)
            layoutByChord[layout.Chord] = layout;

        float headWidth = spacing * 1.15f;
        float thickness = spacing * 0.5f;
        float gap = spacing * 0.3f;
        float pitch = thickness + gap;
        float stemWidth = Math.Max(1.2f, spacing * 0.16f);

        foreach (var group in measure.BeamGroups)
        {
            var groupLayouts = group.Chords.Select(c => layoutByChord[c]).ToList();
            bool stemUp = group.StemUp;
            float stemOffset = (stemUp ? 0.48f : -0.48f) * headWidth;
            float[] stemXs = groupLayouts.Select(l => l.X + stemOffset).ToArray();

            // Inner edge of the primary beam, placed 3.4 spaces beyond the group's outermost head.
            float edgeY = stemUp
                ? groupLayouts.Min(l => l.Ys.Min()) - 3.4f * spacing
                : groupLayouts.Max(l => l.Ys.Max()) + 3.4f * spacing;
            float stemEndY = stemUp
                ? edgeY + (group.Beams - 1) * pitch + thickness
                : edgeY - (group.Beams - 1) * pitch - thickness;

            for (int i = 0; i < groupLayouts.Count; i++)
            {
                using var stem = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = stemWidth,
                    StrokeCap = SKStrokeCap.Round,
                    Color = NoteColor(group.Chords[i], timeSeconds, leftHandColor, rightHandColor)
                };
                float baseY = stemUp ? groupLayouts[i].Ys.Max() : groupLayouts[i].Ys.Min();
                canvas.DrawLine(stemXs[i], baseY, stemXs[i], stemEndY, stem);
            }

            // Beam ink follows the group state: sounding chords light it in the hand colour,
            // a group still to come is bright, a finished one is dimmed.
            var activeChord = group.Chords.FirstOrDefault(c => c.IsActiveAt(timeSeconds));
            SKColor beamColor = activeChord is not null ? NoteColor(activeChord, timeSeconds, leftHandColor, rightHandColor)
                : group.Chords.Any(c => c.Heads.Any(h => h.Note.EndTimeSeconds > timeSeconds)) ? FutureNoteColor
                : PlayedNoteColor;
            using var beam = new SKPaint { IsAntialias = true, Color = beamColor };

            float primaryY = stemUp ? edgeY : edgeY - thickness;
            canvas.DrawRect(new SKRect(stemXs[0], primaryY, stemXs[^1], primaryY + thickness), beam);

            for (int level = 2; level <= group.Beams; level++)
            {
                float offset = (level - 1) * pitch;
                float y = stemUp ? edgeY + offset : edgeY - offset - thickness;
                int i = 0;
                while (i < groupLayouts.Count)
                {
                    if (group.Chords[i].BeamLevel < level) { i++; continue; }
                    int j = i;
                    while (j + 1 < groupLayouts.Count && group.Chords[j + 1].BeamLevel >= level)
                        j++;

                    if (j > i)
                    {
                        canvas.DrawRect(new SKRect(stemXs[i], y, stemXs[j], y + thickness), beam);
                    }
                    else
                    {
                        float stub = spacing;
                        bool towardRight = i < groupLayouts.Count - 1;
                        canvas.DrawRect(towardRight
                            ? new SKRect(stemXs[i], y, stemXs[i] + stub, y + thickness)
                            : new SKRect(stemXs[i] - stub, y, stemXs[i], y + thickness), beam);
                    }
                    i = j + 1;
                }
            }
        }
    }

    private static void DrawPlayLine(SKCanvas canvas, SheetMeasure measure, double timeSeconds, float left, float usable, float top, float bottom, float spacing)
    {
        float progress = (float)((timeSeconds - measure.StartSeconds) / SheetMusicScore.MeasureSeconds);
        if (progress < 0 || progress > 1)
            return;

        float x = left + progress * usable;
        using var glow = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2f, spacing * 0.33f),
            Color = AccentColor.WithAlpha(55)
        };
        using var line = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1f, spacing * 0.1f),
            Color = AccentColor
        };
        canvas.DrawLine(x, top, x, bottom, glow);
        canvas.DrawLine(x, top, x, bottom, line);
    }
}
