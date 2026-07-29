using SkiaSharp;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

public sealed class FrameRenderer
{
    public int Width { get; }
    public int Height { get; }
    public double NoteSpeedPixelsPerSecond { get; set; } = 140; // how fast notes fall
    public double KeyboardHeight { get; set; }
    public SKColor LeftHandColor { get; set; } = ToSkColor(NoteColorPalette.DefaultLeftHandColor);
    public SKColor RightHandColor { get; set; } = ToSkColor(NoteColorPalette.DefaultRightHandColor);
    public bool ShowNoteLabels { get; set; } = true;

    private static readonly SKColor BackgroundColor = new(18, 18, 24);
    private static readonly SKColor WhiteKeyColor = new(250, 250, 250);
    private static readonly SKColor BlackKeyColor = new(20, 20, 20);
    private static readonly SKColor LabelColor = new(70, 70, 76, 150);
    private static readonly SKTypeface LabelTypeface =
        SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

    public FrameRenderer(int width, int height)
    {
        Width = width;
        Height = height;
        KeyboardHeight = height * 0.18;
    }

    /// <summary>Renders a static title card (e.g. song name) as raw BGRA8888 bytes, same format as RenderFrame.</summary>
    public byte[] RenderTitleFrame(string title)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(BackgroundColor);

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

        using var image = surface.Snapshot();
        using var pixmap = image.PeekPixels();
        var bytes = new byte[pixmap.BytesSize];
        System.Runtime.InteropServices.Marshal.Copy(pixmap.GetPixels(), bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>Renders a single frame at the given playback time and returns raw BGRA8888 bytes.</summary>
    public byte[] RenderFrame(IReadOnlyList<PianoNote> notes, double timeSeconds)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(BackgroundColor);

        double fallAreaHeight = Height - KeyboardHeight;
        var keys = PianoLayout.Compute(Width, KeyboardHeight);
        var keyByNote = keys.ToDictionary(k => k.NoteNumber);
        var nextSameKeyStartTimes = NoteRenderStyle.BuildNextSameKeyStartTimes(notes);
        var activeKeyStates = ActiveNoteCalculator.GetActiveKeyStates(notes, timeSeconds);

        using (var paint = new SKPaint { IsAntialias = true })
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

                var color = GetNoteColor(note.NoteNumber);
                double headHeightPx = Math.Min(fullHeightPx, NoteRenderStyle.MaxHeadSeconds * NoteSpeedPixelsPerSecond);
                double headTopY = noteBottomY - headHeightPx;
                double visualHeadTopY = Math.Max(headTopY, visualNoteTopY);

                // Long note: thin, dimmer sustain tail above the head, so it doesn't dwarf everything else.
                if (fullHeightPx > headHeightPx && visualNoteTopY < visualHeadTopY)
                {
                    paint.Color = color.WithAlpha((byte)(255 * NoteRenderStyle.TailOpacity));
                    double tailWidth = Math.Max(1, key.Width * NoteRenderStyle.TailWidthFraction);
                    double tailX = key.X + (key.Width - tailWidth) / 2;
                    var tailRect = new SKRect(
                        (float)tailX,
                        (float)Math.Max(0, visualNoteTopY),
                        (float)(tailX + tailWidth),
                        (float)Math.Min(fallAreaHeight, visualHeadTopY));
                    if (tailRect.Height > 0)
                        canvas.DrawRoundRect(tailRect, 2, 2, paint);
                }

                paint.Color = color;
                var headRect = new SKRect(
                    (float)(key.X + 1),
                    (float)Math.Max(0, visualHeadTopY),
                    (float)(key.X + key.Width - 1),
                    (float)Math.Min(fallAreaHeight, noteBottomY));
                if (headRect.Height > 0)
                    canvas.DrawRoundRect(headRect, 4, 4, paint);
            }

            // Keyboard: white keys first, then black keys on top.
            double keyboardTop = fallAreaHeight;
            using var labelPaint = ShowNoteLabels
                ? new SKPaint { IsAntialias = true, Color = LabelColor, TextAlign = SKTextAlign.Center, Typeface = LabelTypeface }
                : null;

            foreach (var key in keys.Where(k => !k.IsBlack))
            {
                activeKeyStates.TryGetValue(key.NoteNumber, out var state);
                var offset = GetPressOffset(state);
                var keyTop = keyboardTop + offset;
                DrawKeyGlow(canvas, paint, key.X, keyTop, key.Width - 1, Height - keyTop, state, 6);

                paint.Color = state == null ? WhiteKeyColor : Blend(WhiteKeyColor, GetNoteColor(key.NoteNumber), 0.52 * state.GlowAmount);
                canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width - 1), (float)Height), paint);

                paint.Color = new SKColor(180, 180, 180);
                paint.Style = SKPaintStyle.Stroke;
                canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width - 1), (float)Height), paint);
                paint.Style = SKPaintStyle.Fill;

                if (labelPaint != null)
                {
                    labelPaint.TextSize = (float)Math.Clamp(key.Width * 0.42, 8, 15);
                    canvas.DrawText(
                        PianoLayoutHelper.GetNoteLetterName(key.NoteNumber),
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

                paint.Color = state == null ? BlackKeyColor : Blend(BlackKeyColor, GetNoteColor(key.NoteNumber), 0.72 * state.GlowAmount);
                canvas.DrawRect(new SKRect((float)key.X, (float)keyTop, (float)(key.X + key.Width), (float)(keyTop + key.Height)), paint);
            }
        }

        // Raw BGRA pixel bytes, ready to pipe into ffmpeg's rawvideo input.
        using var image = surface.Snapshot();
        using var pixmap = image.PeekPixels();
        var bytes = new byte[pixmap.BytesSize];
        System.Runtime.InteropServices.Marshal.Copy(pixmap.GetPixels(), bytes, 0, bytes.Length);
        return bytes;
    }

    private SKColor GetNoteColor(int noteNumber)
    {
        var color = NoteColorPalette.GetRgb(
            noteNumber,
            (LeftHandColor.Red, LeftHandColor.Green, LeftHandColor.Blue),
            (RightHandColor.Red, RightHandColor.Green, RightHandColor.Blue));
        return new SKColor(color.R, color.G, color.B);
    }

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

    private static SKColor Blend(SKColor from, SKColor to, double amount)
    {
        amount = Math.Clamp(amount, 0.0, 1.0);
        var inverse = 1.0 - amount;
        return new SKColor(
            (byte)(from.Red * inverse + to.Red * amount),
            (byte)(from.Green * inverse + to.Green * amount),
            (byte)(from.Blue * inverse + to.Blue * amount));
    }

    private static SKColor ToSkColor((byte R, byte G, byte B) color)
    {
        return new SKColor(color.R, color.G, color.B);
    }
}
