using System.Globalization;
using SkiaSharp;
using SeeMusicClone.Core.Analysis;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Draws video frames (falling notes + keyboard) with SkiaSharp for MP4 export. Optional effects:
/// shaded glowing notes, a light burst and sparks where notes hit the keys, a gradient or image
/// background, and a channel watermark.
/// </summary>
public sealed class FrameRenderer : IDisposable
{
    public int Width { get; }
    public int Height { get; }
    public double NoteSpeedPixelsPerSecond { get; set; } = 140; // how fast notes fall
    public double KeyboardHeight { get; set; }
    public SKColor LeftHandColor { get; set; } = ToSkColor(NoteColorPalette.DefaultLeftHandColor);
    public SKColor RightHandColor { get; set; } = ToSkColor(NoteColorPalette.DefaultRightHandColor);
    /// <summary>What the white keys are labelled with: letter names, solfège, or nothing.</summary>
    public NoteLabelStyle NoteLabelStyle { get; set; } = NoteLabelStyle.Letter;

    /// <summary>Whether the white keys show any label (kept as the on/off toggle over <see cref="NoteLabelStyle"/>).</summary>
    public bool ShowNoteLabels
    {
        get => NoteLabelStyle != NoteLabelStyle.None;
        set
        {
            if (!value)
                NoteLabelStyle = NoteLabelStyle.None;
            else if (NoteLabelStyle == NoteLabelStyle.None)
                NoteLabelStyle = NoteLabelStyle.Letter;
        }
    }

    /// <summary>
    /// Suggested finger per note (1 = thumb ... 5 = little finger), from <see cref="FingerAssigner"/>,
    /// drawn on each falling note. Null draws none.
    /// </summary>
    public IReadOnlyDictionary<PianoNote, int>? FingerNumbers { get; set; }

    /// <summary>Keys drawn across the frame width. Defaults to all 88; narrow it to zoom in.</summary>
    public (int Lowest, int Highest) KeyRange { get; set; } = (PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote);

    /// <summary>Glow, key-hit light bursts and sparks. Off gives the plain classic look.</summary>
    public bool ShowEffects { get; set; } = true;

    /// <summary>Shape of the particles thrown up from struck keys (while <see cref="ShowEffects"/> is on).</summary>
    public ParticleStyle Particles { get; set; } = ParticleStyle.Sparks;

    /// <summary>How many particles each struck key gives off.</summary>
    public ParticleDensity ParticleAmount { get; set; } = ParticleDensity.Normal;

    /// <summary>Simulated LED strip just above the keys: each LED lights in the hand colour of the key played.</summary>
    public bool ShowLedStrip { get; set; }

    /// <summary>Shape of the falling notes: the classic bar, a faceted crystal or a 3D block.</summary>
    public NoteBodyShape NoteShape { get; set; } = NoteBodyShape.Bar;

    /// <summary>3D depth: notes fall down lanes that narrow towards a vanishing point above the keyboard.</summary>
    public bool Perspective { get; set; }

    /// <summary>Animated 2D hands (fingertips on the keys of the notes being played), from <see cref="VirtualHands"/>.</summary>
    public bool ShowHands { get; set; }

    /// <summary>Draw the live sheet-music panel (the measure being played) in the top-left corner.</summary>
    public bool ShowSheetMusic { get; set; }

    /// <summary>Optional text (e.g. channel name) drawn in the top-right corner.</summary>
    public string? WatermarkText { get; set; }

    /// <summary>
    /// Leave everything the notes, keys and effects do not paint transparent instead of drawing the
    /// dark gradient or background pictures, so a full-frame source video can show behind the notes
    /// (ffmpeg overlays these frames on the footage). The title card stays opaque.
    /// </summary>
    public bool TransparentBackground { get; set; }

    /// <summary>
    /// Draw the keyboard (keys, labels, LED strip, hit line and virtual hands). Off leaves the
    /// bottom area empty so a keyboard-aligned source video can show its own keyboard there.
    /// </summary>
    public bool ShowKeyboard { get; set; } = true;

    /// <summary>
    /// Optional background pictures behind the falling notes, dimmed for readability. With several,
    /// each shows for <see cref="BackgroundSlideSeconds"/> and cross-fades into the next.
    /// </summary>
    public IReadOnlyList<string> BackgroundImagePaths
    {
        get => _backgroundImagePaths;
        set
        {
            value ??= Array.Empty<string>();
            if (_backgroundImagePaths.SequenceEqual(value))
                return;
            _backgroundImagePaths = value.ToArray();
            DisposeBackgroundImages();
        }
    }

    /// <summary>Chords to name above the keyboard (current chord big, next one small). Empty draws none.</summary>
    public IReadOnlyList<ChordSpan> Chords { get; set; } = Array.Empty<ChordSpan>();

    /// <summary>Difficulty shown on the title card and as a badge during the first seconds. Null draws none.</summary>
    public DifficultyRating? Difficulty { get; set; }

    /// <summary>How long the difficulty badge stays in the corner once the notes start.</summary>
    public double DifficultyBadgeSeconds { get; set; } = 6.0;

    /// <summary>Single-picture shortcut for <see cref="BackgroundImagePaths"/>.</summary>
    public string? BackgroundImagePath
    {
        get => _backgroundImagePaths.Count > 0 ? _backgroundImagePaths[0] : null;
        set => BackgroundImagePaths = string.IsNullOrWhiteSpace(value) ? Array.Empty<string>() : new[] { value };
    }

    /// <summary>Seconds each background picture stays before fading to the next (several pictures only).</summary>
    public double BackgroundSlideSeconds { get; set; } = double.PositiveInfinity;

    private static readonly SKColor BackgroundTop = new(24, 22, 34);
    private static readonly SKColor BackgroundBottom = new(10, 10, 14);
    private static readonly SKColor WhiteKeyColor = new(250, 250, 250);
    private static readonly SKColor BlackKeyColor = new(20, 20, 20);
    private static readonly SKColor LabelColor = new(70, 70, 76, 150);
    private static readonly SKTypeface LabelTypeface =
        SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

    // Background pictures are darkened this much so notes stay readable on any image.
    private const byte BackgroundImageDim = 150;

    // Width of a black-key note in tall frames, as a share of a white key.
    private const double PortraitBlackNoteWidthOfWhiteKey = 0.8;

    private IReadOnlyList<string> _backgroundImagePaths = Array.Empty<string>();
    // Score for the sheet-music overlay, built once for the note list it was built from.
    private SheetMusicScore? _sheetScore;
    private IReadOnlyList<PianoNote>? _sheetScoreNotes;
    // Fingering for the virtual hands, assigned once for the note list it was assigned from.
    private IReadOnlyDictionary<PianoNote, int>? _handFingerNumbers;
    private IReadOnlyList<PianoNote>? _handFingerNotes;
    // Pictures decoded on first use and pre-cropped to the frame size; ones that failed are left out.
    private SKBitmap[]? _backgroundImages;

    public FrameRenderer(int width, int height)
    {
        Width = width;
        Height = height;
        KeyboardHeight = height * 0.18;
    }

    public void Dispose()
    {
        DisposeBackgroundImages();
    }

    private void DisposeBackgroundImages()
    {
        if (_backgroundImages != null)
            foreach (var image in _backgroundImages)
                image.Dispose();
        _backgroundImages = null;
    }

    /// <summary>Renders a static title card (e.g. song name) as raw BGRA8888 bytes, same format as RenderFrame.</summary>
    public byte[] RenderTitleFrame(string title)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        DrawBackground(canvas, Height, timeSeconds: 0);

        using var typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        using var titlePaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White,
            TextAlign = SKTextAlign.Center,
            TextSize = Height * 0.07f,
            Typeface = typeface
        };

        var maxWidth = Width * 0.86f;
        var textWidth = titlePaint.MeasureText(title);
        if (textWidth > maxWidth)
            titlePaint.TextSize *= maxWidth / textWidth;

        var metrics = titlePaint.FontMetrics;
        var baselineY = Height / 2f - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText(title, Width / 2f, baselineY, titlePaint);

        using var accentPaint = new SKPaint
        {
            IsAntialias = true,
            Color = LeftHandColor.WithAlpha(160),
            StrokeWidth = Math.Max(2, Height * 0.004f)
        };
        var lineY = baselineY + metrics.Descent + Height * 0.035f;
        var lineHalfWidth = Math.Min(maxWidth, titlePaint.MeasureText(title) + Height * 0.06f) / 2f;
        canvas.DrawLine(Width / 2f - lineHalfWidth, lineY, Width / 2f + lineHalfWidth, lineY, accentPaint);

        if (Difficulty != null)
            DrawDifficulty(canvas, Difficulty, Width / 2f, lineY + Height * 0.05f, centered: true, alpha: 1f);

        DrawWatermark(canvas);
        return ToBytes(surface);
    }

    /// <summary>
    /// KeyboardHeight, but never taller than a real piano key is for its width (about 1:6.5).
    /// On narrow frames (Shorts) the keys are thin, and a full-height keyboard turns them into
    /// long sticks and steals room from the falling notes.
    /// </summary>
    private double GetKeyboardHeight()
    {
        int whiteKeys = 0;
        for (int n = KeyRange.Lowest; n <= KeyRange.Highest; n++)
            if (!PianoLayoutHelper.IsBlackKey(n)) whiteKeys++;
        if (whiteKeys == 0) return KeyboardHeight;

        double proportional = Width / (double)whiteKeys * 6.5;
        return Math.Min(KeyboardHeight, Math.Max(Height * 0.1, proportional));
    }

    /// <summary>Renders a single frame at the given playback time and returns raw BGRA8888 bytes.</summary>
    public byte[] RenderFrame(IReadOnlyList<PianoNote> notes, double timeSeconds)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;

        double keyboardHeight = GetKeyboardHeight();
        double fallAreaHeight = Height - keyboardHeight;
        // Full-frame source video: the footage is the background, so the canvas stays transparent.
        if (!TransparentBackground)
            DrawBackground(canvas, (float)fallAreaHeight, timeSeconds);

        var keys = PianoLayout.Compute(Width, keyboardHeight, lowestNote: KeyRange.Lowest, highestNote: KeyRange.Highest);
        var keyByNote = keys.ToDictionary(k => k.NoteNumber);
        var nextSameKeyStartTimes = NoteRenderStyle.BuildNextSameKeyStartTimes(notes);
        var activeKeyStates = ActiveNoteCalculator.GetActiveKeyStates(notes, timeSeconds);
        float whiteKeyWidth = (float)keys.Where(k => !k.IsBlack).Average(k => k.Width);

        using (var paint = new SKPaint { IsAntialias = true })
        using (var fingerPaint = FingerNumbers != null
            ? new SKPaint { IsAntialias = true, Color = SKColors.White, TextAlign = SKTextAlign.Center, Typeface = LabelTypeface }
            : null)
        using (var fingerShadowPaint = FingerNumbers != null
            ? new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 140), TextAlign = SKTextAlign.Center, Typeface = LabelTypeface }
            : null)
        {
            // Falling notes: a note reaches the keyboard (y = fallAreaHeight) exactly at its StartTime.
            foreach (var note in notes)
            {
                double secondsUntilHit = note.StartTimeSeconds - timeSeconds;
                double noteBottomY = fallAreaHeight - secondsUntilHit * NoteSpeedPixelsPerSecond;
                double fullHeightPx = note.DurationSeconds * NoteSpeedPixelsPerSecond;
                double noteTopY = noteBottomY - fullHeightPx;
                double visualNoteTopY = noteTopY + NoteRenderStyle.GetSameKeyGapTrim(note, nextSameKeyStartTimes, NoteSpeedPixelsPerSecond, fullHeightPx);

                if (noteBottomY < 0 || visualNoteTopY > fallAreaHeight) continue; // off-screen
                if (!keyByNote.TryGetValue(note.NoteNumber, out var key)) continue;

                var color = GetNoteColor(note.IsRightHand);

                // Full-length note, same as the live view. In tall frames (Shorts) the keys are
                // narrow, so black-key notes are widened to read as clearly as white-key ones.
                double noteX = key.X;
                double noteWidth = key.Width;
                if (key.IsBlack && Height > Width)
                {
                    noteWidth = Math.Max(key.Width, whiteKeyWidth * PortraitBlackNoteWidthOfWhiteKey);
                    noteX = key.X + (key.Width - noteWidth) / 2;
                }

                var headRect = new SKRect(
                    (float)(noteX + 1),
                    (float)Math.Max(0, visualNoteTopY),
                    (float)(noteX + noteWidth - 1),
                    (float)Math.Min(fallAreaHeight, noteBottomY));
                if (headRect.Height > 0)
                {
                    if (NoteShape == NoteBodyShape.Bar && !Perspective)
                        DrawNoteHead(canvas, paint, headRect, color);
                    else
                        DrawStyledNote(canvas, paint, headRect, color, Width / 2f, (float)fallAreaHeight);
                }

                if (fingerPaint != null && FingerNumbers!.TryGetValue(note, out int finger))
                    DrawFingerNumber(canvas, headRect, finger, fingerPaint, fingerShadowPaint!);
            }

            if (ShowEffects)
                DrawHitEffects(canvas, notes, timeSeconds, keyByNote, activeKeyStates, (float)fallAreaHeight, whiteKeyWidth);

            if (ShowKeyboard)
            {
                // Keyboard: white keys first, then black keys on top.
                double keyboardTop = fallAreaHeight;
                using var labelPaint = NoteLabelStyle != NoteLabelStyle.None
                    ? new SKPaint { IsAntialias = true, Color = LabelColor, TextAlign = SKTextAlign.Center, Typeface = LabelTypeface }
                    : null;

                paint.Color = new SKColor(12, 12, 16);
                canvas.DrawRect(new SKRect(0, (float)keyboardTop, Width, Height), paint);

                foreach (var key in keys.Where(k => !k.IsBlack))
                {
                    activeKeyStates.TryGetValue(key.NoteNumber, out var state);
                    var offset = GetPressOffset(state);
                    var keyTop = keyboardTop + offset;
                    DrawKeyGlow(canvas, paint, key.X, keyTop, key.Width - 1, Height - keyTop, state, 6);

                    paint.Color = state == null ? WhiteKeyColor : Blend(WhiteKeyColor, GetNoteColor(state.IsRightHand), 0.52 * state.GlowAmount);
                    canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width - 1), (float)Height), paint);

                    paint.Color = new SKColor(180, 180, 180);
                    paint.Style = SKPaintStyle.Stroke;
                    canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width - 1), (float)Height), paint);
                    paint.Style = SKPaintStyle.Fill;

                    if (labelPaint != null)
                    {
                        labelPaint.TextSize = (float)Math.Clamp(key.Width * 0.42, 8, 15);
                        canvas.DrawText(
                            PianoLayoutHelper.GetNoteLabel(key.NoteNumber, NoteLabelStyle),
                            (float)(key.X + key.Width / 2),
                            (float)Height - 10,
                            labelPaint);
                    }
                }

                foreach (var key in keys.Where(k => k.IsBlack))
                {
                    activeKeyStates.TryGetValue(key.NoteNumber, out var state);
                    var offset = GetPressOffset(state);
                    var keyTop = keyboardTop + offset;
                    DrawKeyGlow(canvas, paint, key.X, keyTop, key.Width, key.Height, state, 5);

                    paint.Color = state == null ? BlackKeyColor : Blend(BlackKeyColor, GetNoteColor(state.IsRightHand), 0.72 * state.GlowAmount);
                    canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width), (float)(keyTop + key.Height)), paint);
                }

                if (ShowLedStrip)
                    DrawLedStrip(canvas, keys, activeKeyStates, (float)keyboardTop, whiteKeyWidth);

                if (ShowEffects)
                    DrawHitLine(canvas, (float)keyboardTop, activeKeyStates.Count > 0);

                if (ShowHands)
                    DrawVirtualHands(canvas, notes, timeSeconds, keyByNote, (float)keyboardTop, whiteKeyWidth);
            }
        }

        if (Chords.Count > 0)
            DrawChordName(canvas, timeSeconds);

        if (ShowSheetMusic)
        {
            if (!ReferenceEquals(_sheetScoreNotes, notes))
            {
                _sheetScore = SheetMusicScore.Build(notes);
                _sheetScoreNotes = notes;
            }

            SheetMusicOverlay.Draw(canvas, _sheetScore!, timeSeconds, SheetMusicOverlay.PanelRect(Width, Height), LeftHandColor, RightHandColor);
        }

        if (Difficulty != null && timeSeconds < DifficultyBadgeSeconds)
        {
            // Fade out over the last second.
            float alpha = (float)Math.Clamp(DifficultyBadgeSeconds - timeSeconds, 0, 1);
            float margin = Math.Min(Width, Height) * 0.03f;
            // The difficulty badge shares the top-left corner with the sheet panel; sit below it.
            float badgeY = ShowSheetMusic ? SheetMusicOverlay.PanelRect(Width, Height).Bottom + margin : margin;
            DrawDifficulty(canvas, Difficulty, margin, badgeY, centered: false, alpha);
        }

        DrawWatermark(canvas);
        return ToBytes(surface);
    }

    private void DrawNoteHead(SKCanvas canvas, SKPaint paint, SKRect rect, SKColor color)
    {
        if (!ShowEffects)
        {
            paint.Color = color;
            canvas.DrawRoundRect(rect, 4, 4, paint);
            return;
        }

        // Soft halo behind the note.
        using (var glow = new SKPaint
        {
            IsAntialias = true,
            Color = color.WithAlpha(90),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(2f, rect.Width * 0.18f))
        })
        {
            canvas.DrawRoundRect(rect, 5, 5, glow);
        }

        // Light top edge to darker bottom, like a lit glossy block.
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(rect.Left, rect.Top),
            new SKPoint(rect.Left, rect.Bottom),
            new[] { Lighten(color, 0.35), color, Darken(color, 0.22) },
            new[] { 0f, 0.45f, 1f },
            SKShaderTileMode.Clamp);
        paint.Shader = shader;
        paint.Color = SKColors.White;
        canvas.DrawRoundRect(rect, 4, 4, paint);
        paint.Shader = null;
    }

    /// <summary>
    /// A note in the chosen shape (bar, crystal or 3D block), drawn in perspective when
    /// <see cref="Perspective"/> is on: its flat rectangle becomes a quad that narrows towards the
    /// top of the frame, and every shape is built from fractions of that quad.
    /// </summary>
    private void DrawStyledNote(SKCanvas canvas, SKPaint paint, SKRect rect, SKColor color, float centerX, float fallAreaHeight)
    {
        var quad = Perspective
            ? PerspectiveView.MapRect(rect.Left, rect.Top, rect.Right, rect.Bottom, centerX, fallAreaHeight)
            : PerspectiveQuad.FromRect(rect.Left, rect.Top, rect.Right, rect.Bottom);

        using var bodyPath = NoteShape == NoteBodyShape.Crystal
            ? PathFromFractions(quad, NoteShapeGeometry.CrystalOutline)
            : PathFromQuad(quad);

        if (ShowEffects)
        {
            // Soft halo behind the note, following its own outline.
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Color = color.WithAlpha(90),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(2f, rect.Width * 0.18f))
            };
            canvas.DrawPath(bodyPath, glow);
        }

        if (NoteShape == NoteBodyShape.Block)
            DrawBlockTopFace(canvas, paint, rect, quad, color, centerX, fallAreaHeight);

        if (NoteShape == NoteBodyShape.Crystal)
        {
            DrawCrystal(canvas, paint, rect, quad, color);
            return;
        }

        paint.Shader = null;
        if (!ShowEffects)
        {
            paint.Color = color;
            canvas.DrawPath(bodyPath, paint);
            return;
        }

        // Bar and block body: light top edge to darker bottom, like a lit glossy block.
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(rect.Left, rect.Top),
            new SKPoint(rect.Left, rect.Bottom),
            new[] { Lighten(color, 0.35), color, Darken(color, 0.22) },
            new[] { 0f, 0.45f, 1f },
            SKShaderTileMode.Clamp);
        paint.Shader = shader;
        paint.Color = SKColors.White;
        canvas.DrawPath(bodyPath, paint);
        paint.Shader = null;
    }

    /// <summary>The lit top face of a 3D block: a trapezoid above the note, narrower at its back edge.</summary>
    private void DrawBlockTopFace(SKCanvas canvas, SKPaint paint, SKRect rect, PerspectiveQuad quad, SKColor color, float centerX, float fallAreaHeight)
    {
        double width = rect.Right - rect.Left;
        double backY = rect.Top - width * NoteShapeGeometry.BlockTopDepth;
        double backLeftX = rect.Left + width * NoteShapeGeometry.BlockTopInset;
        double backRightX = rect.Right - width * NoteShapeGeometry.BlockTopInset;

        var backLeft = Perspective
            ? PerspectiveView.MapPoint(backLeftX, backY, centerX, fallAreaHeight)
            : new PerspectivePoint(backLeftX, backY);
        var backRight = Perspective
            ? PerspectiveView.MapPoint(backRightX, backY, centerX, fallAreaHeight)
            : new PerspectivePoint(backRightX, backY);

        using var path = new SKPath();
        path.MoveTo((float)quad.TopLeft.X, (float)quad.TopLeft.Y);
        path.LineTo((float)quad.TopRight.X, (float)quad.TopRight.Y);
        path.LineTo((float)backRight.X, (float)backRight.Y);
        path.LineTo((float)backLeft.X, (float)backLeft.Y);
        path.Close();

        paint.Shader = null;
        paint.Color = Lighten(color, 0.5);
        canvas.DrawPath(path, paint);
    }

    /// <summary>A faceted gem: darker left facet, lighter right facet, glossy centre panel and a bright ridge.</summary>
    private static void DrawCrystal(SKCanvas canvas, SKPaint paint, SKRect rect, PerspectiveQuad quad, SKColor color)
    {
        paint.Shader = null;

        using var left = PathFromFractions(quad, NoteShapeGeometry.CrystalLeftFacet);
        using var right = PathFromFractions(quad, NoteShapeGeometry.CrystalRightFacet);
        using var center = PathFromFractions(quad, NoteShapeGeometry.CrystalCenterFacet);

        paint.Color = Darken(color, 0.2);
        canvas.DrawPath(left, paint);
        paint.Color = Lighten(color, 0.14);
        canvas.DrawPath(right, paint);

        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(rect.Left, rect.Top),
            new SKPoint(rect.Left, rect.Bottom),
            new[] { Lighten(color, 0.45), color, Darken(color, 0.2) },
            new[] { 0f, 0.45f, 1f },
            SKShaderTileMode.Clamp);
        paint.Shader = shader;
        paint.Color = SKColors.White;
        canvas.DrawPath(center, paint);
        paint.Shader = null;

        // Bright ridge down the middle where the facets meet.
        var ridgeTop = quad.PointAt(0.5, 0.04);
        var ridgeBottom = quad.PointAt(0.5, 0.96);
        using var ridge = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1f, (float)quad.TopWidth * 0.06f),
            StrokeCap = SKStrokeCap.Round,
            Color = Lighten(color, 0.7).WithAlpha(200)
        };
        canvas.DrawLine((float)ridgeTop.X, (float)ridgeTop.Y, (float)ridgeBottom.X, (float)ridgeBottom.Y, ridge);
    }

    private static SKPath PathFromQuad(PerspectiveQuad quad)
    {
        var path = new SKPath();
        path.MoveTo((float)quad.TopLeft.X, (float)quad.TopLeft.Y);
        path.LineTo((float)quad.TopRight.X, (float)quad.TopRight.Y);
        path.LineTo((float)quad.BottomRight.X, (float)quad.BottomRight.Y);
        path.LineTo((float)quad.BottomLeft.X, (float)quad.BottomLeft.Y);
        path.Close();
        return path;
    }

    private static SKPath PathFromFractions(PerspectiveQuad quad, IReadOnlyList<(double X, double Y)> points)
    {
        var path = new SKPath();
        for (int i = 0; i < points.Count; i++)
        {
            var point = quad.PointAt(points[i].X, points[i].Y);
            if (i == 0)
                path.MoveTo((float)point.X, (float)point.Y);
            else
                path.LineTo((float)point.X, (float)point.Y);
        }
        path.Close();
        return path;
    }

    /// <summary>
    /// The suggested finger digit just above the note's bottom edge, where the eye goes as the
    /// note nears the keys. White with a soft dark offset so it reads on any note colour.
    /// </summary>
    private static void DrawFingerNumber(SKCanvas canvas, SKRect noteRect, int finger, SKPaint textPaint, SKPaint shadowPaint)
    {
        float fontSize = Math.Clamp(noteRect.Width * 0.62f, 9f, 22f);
        textPaint.TextSize = fontSize;
        shadowPaint.TextSize = fontSize;
        var metrics = textPaint.FontMetrics;
        float textHeight = metrics.Descent - metrics.Ascent;
        float pad = fontSize * 0.2f;
        if (noteRect.Height < textHeight + pad * 2)
            return;

        string text = finger.ToString(CultureInfo.InvariantCulture);
        float x = noteRect.MidX;
        float baseline = noteRect.Bottom - pad - metrics.Descent;
        float shadowOffset = Math.Max(1f, fontSize * 0.07f);
        canvas.DrawText(text, x + shadowOffset, baseline + shadowOffset, shadowPaint);
        canvas.DrawText(text, x, baseline, textPaint);
    }

    /// <summary>Light burst where notes meet the keys, plus sparks flying up.</summary>
    private void DrawHitEffects(
        SKCanvas canvas,
        IReadOnlyList<PianoNote> notes,
        double timeSeconds,
        IReadOnlyDictionary<int, KeyRect> keyByNote,
        IReadOnlyDictionary<int, ActiveKeyState> activeKeyStates,
        float keyboardTop,
        float whiteKeyWidth)
    {
        using var paint = new SKPaint { IsAntialias = true };

        foreach (var (noteNumber, state) in activeKeyStates)
        {
            if (state.GlowAmount <= 0 || !keyByNote.TryGetValue(noteNumber, out var key))
                continue;

            float cx = (float)(key.X + key.Width / 2);
            float radius = whiteKeyWidth * (1.6f + 0.8f * (float)state.PressAmount);
            var color = GetNoteColor(state.IsRightHand);
            using var shader = SKShader.CreateRadialGradient(
                new SKPoint(cx, keyboardTop),
                radius,
                new[] { color.WithAlpha((byte)(170 * state.GlowAmount)), color.WithAlpha(0) },
                null,
                SKShaderTileMode.Clamp);
            paint.Shader = shader;
            canvas.DrawOval(new SKRect(cx - radius, keyboardTop - radius, cx + radius, keyboardTop + radius * 0.35f), paint);
            paint.Shader = null;
        }

        // Particles add light (Plus blend) so they glow on dark backgrounds instead of greying them.
        using var sparkGlow = new SKPaint
        {
            IsAntialias = true,
            BlendMode = SKBlendMode.Plus,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(1.5f, whiteKeyWidth * 0.12f))
        };
        using var sparkCore = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
        using var trailGlow = new SKPaint
        {
            IsAntialias = true,
            BlendMode = SKBlendMode.Plus,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(1.5f, whiteKeyWidth * 0.1f))
        };
        using var trailCore = new SKPaint
        {
            IsAntialias = true,
            BlendMode = SKBlendMode.Plus,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round
        };
        foreach (var particle in HitEffects.GetParticles(notes, timeSeconds, Particles, ParticleAmount))
        {
            if (!keyByNote.TryGetValue(particle.NoteNumber, out var key))
                continue;

            float x = (float)(key.X + key.Width / 2 + particle.OffsetX * whiteKeyWidth);
            float headY = keyboardTop - (float)(particle.Rise * keyboardTop);
            float tailY = headY + (float)(particle.Length * keyboardTop);
            float r = Math.Max(1.2f, (float)(particle.Size * whiteKeyWidth));
            byte alpha = (byte)(255 * Math.Clamp(particle.Alpha, 0, 1));
            var color = GetNoteColor(particle.IsRightHand);

            if (Particles == ParticleStyle.Rays)
            {
                // A soft beam: bright at its foot (nearest the keyboard), fading to nothing at the head.
                if (tailY - headY < 1f)
                    continue;
                using var shader = SKShader.CreateLinearGradient(
                    new SKPoint(x, headY),
                    new SKPoint(x, tailY),
                    new[] { color.WithAlpha(0), color.WithAlpha(alpha) },
                    null,
                    SKShaderTileMode.Clamp);
                using var rayPaint = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus, Shader = shader };
                canvas.DrawRect(new SKRect(x - r, headY, x + r, tailY), rayPaint);
            }
            else if (Particles == ParticleStyle.Streaks)
            {
                // A thin trail with a rounded head at the top and a dimmer halo around it.
                trailGlow.Color = color.WithAlpha((byte)(alpha * 0.8));
                trailGlow.StrokeWidth = r * 2.4f;
                canvas.DrawLine(x, headY, x, tailY, trailGlow);
                trailCore.Color = Lighten(color, 0.6).WithAlpha(alpha);
                trailCore.StrokeWidth = Math.Max(1.2f, r * 0.9f);
                canvas.DrawLine(x, headY, x, tailY, trailCore);
            }
            else
            {
                // Sparks and embers are glowing dots; embers are a little softer and warmer.
                bool ember = Particles == ParticleStyle.Embers;
                sparkGlow.Color = color.WithAlpha(ember ? (byte)(alpha * 0.85) : alpha);
                canvas.DrawCircle(x, headY, r * (ember ? 2.6f : 2.2f), sparkGlow);
                sparkCore.Color = Lighten(color, ember ? 0.45 : 0.6).WithAlpha(alpha);
                canvas.DrawCircle(x, headY, r * 0.7f, sparkCore);
            }
        }
    }

    /// <summary>
    /// Simulated LED strip on the keyboard's top edge: a dark rail with one LED above each key.
    /// A key that is down lights its LED in the hand colour, with a glow around it and a soft wash
    /// of light rising into the falling notes.
    /// </summary>
    private void DrawLedStrip(
        SKCanvas canvas,
        IReadOnlyList<KeyRect> keys,
        IReadOnlyDictionary<int, ActiveKeyState> activeKeyStates,
        float keyboardTop,
        float whiteKeyWidth)
    {
        float ledHeight = Math.Max(2f, whiteKeyWidth * 0.2f);
        float railTop = keyboardTop - ledHeight * 2.2f;

        using (var rail = new SKPaint { IsAntialias = true, Color = new SKColor(28, 27, 34, 210) })
            canvas.DrawRect(new SKRect(0, railTop, Width, railTop + ledHeight), rail);

        using var led = new SKPaint { IsAntialias = true };
        using var ledGlow = new SKPaint
        {
            IsAntialias = true,
            BlendMode = SKBlendMode.Plus,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(2f, ledHeight * 0.6f))
        };
        float washHeight = keyboardTop * 0.22f;

        foreach (var key in keys)
        {
            activeKeyStates.TryGetValue(key.NoteNumber, out var state);
            float cx = (float)(key.X + key.Width / 2);
            float ledWidth = (float)Math.Max(ledHeight, key.Width * (key.IsBlack ? 0.85 : 0.6));
            var ledRect = new SKRect(cx - ledWidth / 2, railTop + ledHeight * 0.15f, cx + ledWidth / 2, railTop + ledHeight * 0.85f);

            if (state == null || state.GlowAmount <= 0)
            {
                led.Color = new SKColor(72, 70, 82, 170);
                canvas.DrawRoundRect(ledRect, ledHeight * 0.35f, ledHeight * 0.35f, led);
                continue;
            }

            var color = GetNoteColor(state.IsRightHand);
            float glow = (float)Math.Clamp(state.GlowAmount, 0, 1);

            ledGlow.Color = color.WithAlpha((byte)(210 * glow));
            float spread = ledHeight * 1.1f;
            var glowRect = new SKRect(ledRect.Left - spread, ledRect.Top - spread, ledRect.Right + spread, ledRect.Bottom + spread);
            canvas.DrawRoundRect(glowRect, ledHeight, ledHeight, ledGlow);

            led.Color = Lighten(color, 0.35).WithAlpha((byte)(255 * glow));
            canvas.DrawRoundRect(ledRect, ledHeight * 0.35f, ledHeight * 0.35f, led);

            using var washShader = SKShader.CreateLinearGradient(
                new SKPoint(cx, railTop),
                new SKPoint(cx, railTop - washHeight),
                new[] { color.WithAlpha((byte)(95 * glow)), color.WithAlpha(0) },
                null,
                SKShaderTileMode.Clamp);
            using var washPaint = new SKPaint { BlendMode = SKBlendMode.Plus, Shader = washShader };
            float halfWash = (float)(key.Width * 1.6);
            canvas.DrawRect(new SKRect(cx - halfWash, railTop - washHeight, cx + halfWash, railTop), washPaint);
        }
    }

    /// <summary>
    /// The animated 2D hands: each finger is a rounded capsule rising from the key it is on (the
    /// tip touches the key while its note sounds) and each hand has a paler palm behind its fingers.
    /// Left-hand fingers use the left-hand colour, right-hand fingers the right-hand colour.
    /// </summary>
    private void DrawVirtualHands(
        SKCanvas canvas,
        IReadOnlyList<PianoNote> notes,
        double timeSeconds,
        IReadOnlyDictionary<int, KeyRect> keyByNote,
        float keyboardTop,
        float whiteKeyWidth)
    {
        if (!ReferenceEquals(_handFingerNotes, notes))
        {
            _handFingerNumbers = FingerAssigner.Assign(notes);
            _handFingerNotes = notes;
        }

        var fingers = VirtualHands.FingersAt(notes, timeSeconds, _handFingerNumbers!);
        if (fingers.Count == 0)
            return;

        foreach (bool right in new[] { false, true })
        {
            var tips = new List<(VirtualFinger Finger, float X, float BottomY, float Width, float TopY)>();
            foreach (var finger in fingers.Where(f => f.IsRightHand == right).OrderBy(f => f.Finger))
            {
                if (!keyByNote.TryGetValue(finger.FromNote, out var fromKey))
                    continue;

                float fromX = (float)(fromKey.X + fromKey.Width / 2);
                float toX = fromX;
                if (finger.ToNote != finger.FromNote && keyByNote.TryGetValue(finger.ToNote, out var toKey))
                    toX = (float)(toKey.X + toKey.Width / 2);

                float x = fromX + (toX - fromX) * (float)finger.Progress;
                float width = Math.Max(2f, whiteKeyWidth * (float)VirtualHands.FingerWidthInKeys);
                float hover = whiteKeyWidth * (float)VirtualHands.HoverInKeys;
                float bottomY = keyboardTop - (1f - (float)finger.Press) * hover;
                float length = whiteKeyWidth * (float)VirtualHands.FingerLength(finger.Finger);
                tips.Add((finger, x, bottomY, width, bottomY - length));
            }

            if (tips.Count == 0)
                continue;

            var color = GetNoteColor(right);

            // Palm behind the fingers: a wide rounded bar across the visible fingers.
            if (tips.Count >= 2)
            {
                float left = tips.Min(t => t.X - t.Width / 2) - whiteKeyWidth * 0.15f;
                float rightEdge = tips.Max(t => t.X + t.Width / 2) + whiteKeyWidth * 0.15f;
                float palmHeight = whiteKeyWidth * (float)VirtualHands.PalmHeightInKeys;
                float palmTop = tips.Min(t => t.TopY) - palmHeight * 0.55f;
                byte palmAlpha = (byte)Math.Clamp(tips.Max(t => t.Finger.Alpha) * 80, 0, 255);
                using var palm = new SKPaint { IsAntialias = true, Color = color.WithAlpha(palmAlpha) };
                canvas.DrawRoundRect(new SKRect(left, palmTop, rightEdge, palmTop + palmHeight), palmHeight * 0.45f, palmHeight * 0.45f, palm);
            }

            foreach (var (finger, x, bottomY, width, topY) in tips)
            {
                byte alpha = (byte)Math.Clamp((110 + 90 * finger.Press) * finger.Alpha, 0, 255);

                if (finger.Press > 0)
                {
                    // Soft glow where the fingertip meets the pressed key.
                    float radius = width * 1.4f;
                    using var glow = new SKPaint
                    {
                        IsAntialias = true,
                        Color = color.WithAlpha((byte)(150 * finger.Alpha * finger.Press)),
                        MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, width * 0.45f)
                    };
                    canvas.DrawOval(new SKRect(x - radius, bottomY - radius * 0.7f, x + radius, bottomY + radius * 0.7f), glow);
                }

                using (var body = new SKPaint { IsAntialias = true, Color = color.WithAlpha(alpha) })
                    canvas.DrawRoundRect(new SKRect(x - width / 2, topY, x + width / 2, bottomY), width / 2, width / 2, body);

                // Lighter rounded fingertip.
                using var tip = new SKPaint { IsAntialias = true, Color = Lighten(color, 0.35).WithAlpha((byte)(alpha * 0.85f)) };
                canvas.DrawOval(new SKRect(x - width / 2, bottomY - width, x + width / 2, bottomY), tip);
            }
        }
    }

    /// <summary>Thin glowing line along the top of the keyboard, brighter while keys are down.</summary>
    private void DrawHitLine(SKCanvas canvas, float y, bool anyActive)
    {
        var mid = Blend(LeftHandColor, RightHandColor, 0.5);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, y),
            new SKPoint(Width, y),
            new[] { LeftHandColor.WithAlpha(0), LeftHandColor, mid, RightHandColor, RightHandColor.WithAlpha(0) },
            new[] { 0f, 0.2f, 0.5f, 0.8f, 1f },
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Shader = shader,
            StrokeWidth = Math.Max(2f, Height * 0.0025f),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Solid, Math.Max(2f, Height * 0.004f)),
            Color = SKColors.White.WithAlpha(anyActive ? (byte)230 : (byte)120)
        };
        canvas.DrawLine(0, y, Width, y, paint);
    }

    private void DrawBackground(SKCanvas canvas, float fallAreaHeight, double timeSeconds)
    {
        var images = GetBackgroundImages();
        if (images.Count > 0)
        {
            var (current, next, blend) = BackgroundSlideshow.GetSlide(timeSeconds, images.Count, BackgroundSlideSeconds);
            canvas.DrawBitmap(images[current], 0, 0);
            if (blend > 0)
            {
                using var fadePaint = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(blend * 255)) };
                canvas.DrawBitmap(images[next], 0, 0, fadePaint);
            }

            using var dim = new SKPaint { Color = new SKColor(0, 0, 0, BackgroundImageDim) };
            canvas.DrawRect(new SKRect(0, 0, Width, Height), dim);
            return;
        }

        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0),
            new SKPoint(0, fallAreaHeight),
            new[] { BackgroundTop, BackgroundBottom },
            null,
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(new SKRect(0, 0, Width, Height), paint);
    }

    /// <summary>The pictures that loaded, in order, each already cropped and scaled to the frame.</summary>
    private IReadOnlyList<SKBitmap> GetBackgroundImages()
    {
        _backgroundImages ??= _backgroundImagePaths.Select(LoadCoverBitmap).OfType<SKBitmap>().ToArray();
        return _backgroundImages;
    }

    /// <summary>
    /// Decodes a picture and scales it to cover the frame (crop, never stretch), so each video frame
    /// is a plain copy and many large photos do not each keep their full size in memory.
    /// A missing or broken file gives null and is skipped, so it never fails the export.
    /// </summary>
    private SKBitmap? LoadCoverBitmap(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            using var source = SKBitmap.Decode(path);
            if (source == null || source.Width == 0 || source.Height == 0)
                return null;

            float scale = Math.Max((float)Width / source.Width, (float)Height / source.Height);
            float w = source.Width * scale, h = source.Height * scale;
            var dest = new SKRect((Width - w) / 2, (Height - h) / 2, (Width + w) / 2, (Height + h) / 2);

            var cover = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var canvas = new SKCanvas(cover);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            canvas.DrawBitmap(source, dest, paint);
            return cover;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static readonly SKTypeface BoldTypeface =
        SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

    // Seconds a new chord name takes to fade and grow in.
    private const double ChordFadeInSeconds = 0.18;

    /// <summary>
    /// Current chord in a rounded pill at the top centre, with the next chord small and faded
    /// beside it so learners can see the change coming.
    /// </summary>
    private void DrawChordName(SKCanvas canvas, double timeSeconds)
    {
        var current = ChordDetector.At(Chords, timeSeconds);
        if (current == null) return;
        var next = ChordDetector.Next(Chords, timeSeconds);

        float unit = Math.Min(Width, Height);
        float top = unit * 0.05f;
        float textSize = unit * 0.075f;

        float appear = (float)Math.Clamp((timeSeconds - current.StartSeconds) / ChordFadeInSeconds, 0, 1);

        using var textPaint = new SKPaint
        {
            IsAntialias = true,
            Typeface = BoldTypeface,
            TextSize = textSize * (0.85f + 0.15f * appear),
            TextAlign = SKTextAlign.Center,
            Color = SKColors.White.WithAlpha((byte)(255 * appear))
        };

        string mainText = current.Name;
        float mainWidth = textPaint.MeasureText(mainText);
        float padX = textSize * 0.45f, padY = textSize * 0.22f;
        var metrics = textPaint.FontMetrics;
        float textHeight = metrics.Descent - metrics.Ascent;
        var pill = new SKRect(
            Width / 2f - mainWidth / 2 - padX, top,
            Width / 2f + mainWidth / 2 + padX, top + textHeight + 2 * padY);

        using (var pillPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 200) })
            canvas.DrawRoundRect(pill, pill.Height / 2, pill.Height / 2, pillPaint);
        using (var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2, unit * 0.003f),
            Color = Blend(LeftHandColor, RightHandColor, 0.5).WithAlpha((byte)(200 * appear))
        })
            canvas.DrawRoundRect(pill, pill.Height / 2, pill.Height / 2, borderPaint);

        float baseline = top + padY - metrics.Ascent;
        canvas.DrawText(mainText, Width / 2f, baseline, textPaint);

        if (next != null && next.StartSeconds - timeSeconds < 4)
        {
            using var nextPaint = new SKPaint
            {
                IsAntialias = true,
                Typeface = LabelTypeface,
                TextSize = textSize * 0.5f,
                TextAlign = SKTextAlign.Left,
                Color = SKColors.White.WithAlpha(150)
            };
            string nextText = "→ " + next.Name;
            float nextX = pill.Right + textSize * 0.3f;
            float nextBaseline = baseline - textSize * 0.08f;
            var nextMetrics = nextPaint.FontMetrics;
            float nextPad = nextPaint.TextSize * 0.3f;
            var nextBox = new SKRect(
                nextX - nextPad, nextBaseline + nextMetrics.Ascent - nextPad,
                nextX + nextPaint.MeasureText(nextText) + nextPad, nextBaseline + nextMetrics.Descent + nextPad);
            using (var boxPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 160) })
                canvas.DrawRoundRect(nextBox, nextBox.Height / 2, nextBox.Height / 2, boxPaint);
            canvas.DrawText(nextText, nextX, nextBaseline, nextPaint);
        }
    }

    /// <summary>"INTERMEDIATE 6/10" with a 10-segment green-to-red meter and the song's numbers below.</summary>
    private void DrawDifficulty(SKCanvas canvas, DifficultyRating rating, float x, float y, bool centered, float alpha)
    {
        if (alpha <= 0) return;
        float unit = Math.Min(Width, Height);
        float textSize = unit * (centered ? 0.038f : 0.03f);
        byte a = (byte)(255 * alpha);

        using var titlePaint = new SKPaint
        {
            IsAntialias = true,
            Typeface = BoldTypeface,
            TextSize = textSize,
            Color = SKColors.White.WithAlpha(a)
        };
        using var detailPaint = new SKPaint
        {
            IsAntialias = true,
            Typeface = LabelTypeface,
            TextSize = textSize * 0.72f,
            Color = SKColors.White.WithAlpha((byte)(190 * alpha))
        };

        string title = $"{rating.Level.ToUpperInvariant()}  {rating.Score}/{DifficultyRating.MaximumScore}";
        string details = $"{rating.NoteCount} notes · {rating.OctaveSpan:0.#} octaves · {rating.PeakNotesPerSecond:0} notes/s peak";

        float segment = textSize * 0.7f, gap = textSize * 0.15f;
        float meterWidth = DifficultyRating.MaximumScore * segment + (DifficultyRating.MaximumScore - 1) * gap;
        float blockWidth = Math.Max(Math.Max(titlePaint.MeasureText(title), meterWidth), detailPaint.MeasureText(details));
        float left = centered ? x - blockWidth / 2 : x;
        float pad = textSize * 0.5f;

        float titleBaseline = y + pad - titlePaint.FontMetrics.Ascent;
        float meterTop = titleBaseline + textSize * 0.35f;
        float detailBaseline = meterTop + segment * 0.45f + textSize * 0.25f - detailPaint.FontMetrics.Ascent;
        var panel = new SKRect(left - pad, y, left + blockWidth + pad, detailBaseline + detailPaint.FontMetrics.Descent + pad);

        using (var panelPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, (byte)(150 * alpha)) })
            canvas.DrawRoundRect(panel, textSize * 0.4f, textSize * 0.4f, panelPaint);

        float textLeft = centered ? x - titlePaint.MeasureText(title) / 2 : left;
        canvas.DrawText(title, textLeft, titleBaseline, titlePaint);

        float meterLeft = centered ? x - meterWidth / 2 : left;
        using var segmentPaint = new SKPaint { IsAntialias = true };
        for (int i = 0; i < DifficultyRating.MaximumScore; i++)
        {
            // Green (easy) through yellow to red (hard); unfilled segments stay dim.
            var hue = 120f * (1 - i / (float)(DifficultyRating.MaximumScore - 1));
            var color = SKColor.FromHsv(hue, 80, 95);
            segmentPaint.Color = i < rating.Score ? color.WithAlpha(a) : SKColors.White.WithAlpha((byte)(45 * alpha));
            float sx = meterLeft + i * (segment + gap);
            canvas.DrawRoundRect(new SKRect(sx, meterTop, sx + segment, meterTop + segment * 0.45f), 3, 3, segmentPaint);
        }

        float detailLeft = centered ? x - detailPaint.MeasureText(details) / 2 : left;
        canvas.DrawText(details, detailLeft, detailBaseline, detailPaint);
    }

    private void DrawWatermark(SKCanvas canvas)
    {
        if (string.IsNullOrWhiteSpace(WatermarkText))
            return;

        using var typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Typeface = typeface,
            TextSize = Math.Max(14f, Math.Min(Width, Height) * 0.032f),
            Color = SKColors.White.WithAlpha(170),
            TextAlign = SKTextAlign.Right
        };
        using var shadow = new SKPaint
        {
            IsAntialias = true,
            Typeface = typeface,
            TextSize = paint.TextSize,
            Color = SKColors.Black.WithAlpha(150),
            TextAlign = SKTextAlign.Right,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, paint.TextSize * 0.12f)
        };

        float margin = Math.Min(Width, Height) * 0.03f;
        float baseline = margin - paint.FontMetrics.Ascent;
        canvas.DrawText(WatermarkText, Width - margin + 1, baseline + 1, shadow);
        canvas.DrawText(WatermarkText, Width - margin, baseline, paint);
    }

    private SKColor GetNoteColor(bool isRightHand) => isRightHand ? RightHandColor : LeftHandColor;

    private static float GetPressOffset(ActiveKeyState? state)
    {
        return state == null ? 0 : (float)(5.0 * state.PressAmount);
    }

    private void DrawKeyGlow(
        SKCanvas canvas,
        SKPaint paint,
        double x,
        double y,
        double width,
        double height,
        ActiveKeyState? state,
        float cornerRadius)
    {
        if (state == null || state.GlowAmount <= 0)
            return;

        var color = state.IsRightHand ? RightHandColor : LeftHandColor;
        paint.Color = color.WithAlpha((byte)(120 * state.GlowAmount));
        var spread = 4 + 4 * state.GlowAmount;
        var rect = new SKRect(
            (float)(x - spread),
            (float)(y - spread),
            (float)(x + width + spread),
            (float)(y + height + spread));
        canvas.DrawRoundRect(rect, cornerRadius, cornerRadius, paint);
    }

    private static byte[] ToBytes(SKSurface surface)
    {
        // Raw BGRA pixel bytes, ready to pipe into ffmpeg's rawvideo input.
        using var image = surface.Snapshot();
        using var pixmap = image.PeekPixels();
        var bytes = new byte[pixmap.BytesSize];
        System.Runtime.InteropServices.Marshal.Copy(pixmap.GetPixels(), bytes, 0, bytes.Length);
        return bytes;
    }

    private static SKColor Blend(SKColor from, SKColor to, double amount)
    {
        amount = Math.Clamp(amount, 0.0, 1.0);
        var inverse = 1.0 - amount;
        return new SKColor(
            (byte)(from.Red * inverse + to.Red * amount),
            (byte)(from.Green * inverse + to.Green * amount),
            (byte)(from.Blue * inverse + to.Blue * amount));
    }

    private static SKColor Lighten(SKColor c, double amount) => Blend(c, SKColors.White, amount);

    private static SKColor Darken(SKColor c, double amount) => Blend(c, SKColors.Black, amount);

    private static SKColor ToSkColor((byte R, byte G, byte B) color)
    {
        return new SKColor(color.R, color.G, color.B);
    }
}
