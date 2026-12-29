using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SeeMusicClone.App.Controls;

/// <summary>
/// Draws all 88 piano keys and highlights the ones that are currently sounding.
/// Uses the shared PianoLayout so key positions line up exactly with FallingNotesControl.
/// </summary>
public sealed class PianoKeyboardControl : FrameworkElement
{
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<PianoNote>), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(Array.Empty<PianoNote>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CurrentTimeProperty = DependencyProperty.Register(
        nameof(CurrentTime), typeof(double), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NoteSpeedProperty = DependencyProperty.Register(
        nameof(NoteSpeed), typeof(double), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(140.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FallAreaHeightProperty = DependencyProperty.Register(
        nameof(FallAreaHeight), typeof(double), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DetectedNoteNumberProperty = DependencyProperty.Register(
        nameof(DetectedNoteNumber), typeof(int?), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LeftHandColorProperty = DependencyProperty.Register(
        nameof(LeftHandColor), typeof(Color), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(Color.FromRgb(79, 195, 247), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RightHandColorProperty = DependencyProperty.Register(
        nameof(RightHandColor), typeof(Color), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(Color.FromRgb(255, 138, 101), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NoteLabelStyleProperty = DependencyProperty.Register(
        nameof(NoteLabelStyle), typeof(NoteLabelStyle), typeof(PianoKeyboardControl),
        new FrameworkPropertyMetadata(NoteLabelStyle.Letter, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Letter names (C D E), solfège (Do Re Mi) or no labels on the white keys.</summary>
    public NoteLabelStyle NoteLabelStyle
    {
        get => (NoteLabelStyle)GetValue(NoteLabelStyleProperty);
        set => SetValue(NoteLabelStyleProperty, value);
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

    public double NoteSpeed
    {
        get => (double)GetValue(NoteSpeedProperty);
        set => SetValue(NoteSpeedProperty, value);
    }

    public double FallAreaHeight
    {
        get => (double)GetValue(FallAreaHeightProperty);
        set => SetValue(FallAreaHeightProperty, value);
    }

    public int? DetectedNoteNumber
    {
        get => (int?)GetValue(DetectedNoteNumberProperty);
        set => SetValue(DetectedNoteNumberProperty, value);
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

    private static readonly Color WhiteKeyTop = Color.FromRgb(255, 255, 255);
    private static readonly Color WhiteKeyBottom = Color.FromRgb(226, 227, 231);
    private static readonly Color BlackKeyTop = Color.FromRgb(52, 52, 56);
    private static readonly Color BlackKeyBottom = Color.FromRgb(8, 8, 9);

    private static readonly Brush WhiteKeyBrush = MakeVerticalGradient(WhiteKeyTop, WhiteKeyBottom);
    private static readonly Brush BlackKeyBrush = MakeVerticalGradient(BlackKeyTop, BlackKeyBottom);
    private static readonly Brush DetectedNoteBrush = new SolidColorBrush(Color.FromRgb(255, 214, 102));
    private static readonly Brush KeyShadowBrush = MakeVerticalGradient(Color.FromArgb(110, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
    private static readonly Pen KeyBorderPen = new(new SolidColorBrush(Color.FromRgb(196, 197, 201)), 1);
    private static readonly Brush LabelBrush = new SolidColorBrush(Color.FromArgb(150, 70, 70, 76));
    private static readonly Typeface LabelTypeface = new("Segoe UI Semibold");

    static PianoKeyboardControl()
    {
        WhiteKeyBrush.Freeze(); BlackKeyBrush.Freeze();
        DetectedNoteBrush.Freeze();
        KeyShadowBrush.Freeze();
        KeyBorderPen.Freeze();
        LabelBrush.Freeze();
    }

    private static LinearGradientBrush MakeVerticalGradient(Color top, Color bottom)
    {
        var brush = new LinearGradientBrush(top, bottom, new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        var keys = PianoLayout.Compute(width, height);
        var activeStates = ActiveNoteCalculator.GetActiveKeyStates(Notes, CurrentTime);

        foreach (var key in keys.Where(k => !k.IsBlack))
        {
            activeStates.TryGetValue(key.NoteNumber, out var state);
            var offset = GetPressOffset(state);
            var rect = new Rect(key.X, offset, key.Width - 1, Math.Max(1, height - offset));
            DrawKeyGlow(dc, rect, state, cornerRadius: 6);
            var brush = GetKeyBrush(key.NoteNumber, key.IsBlack, state);
            dc.DrawRoundedRectangle(brush, KeyBorderPen, rect, 3, 3);
            DrawDetectedOverlay(dc, rect, key.NoteNumber, cornerRadius: 2);
            if (NoteLabelStyle != NoteLabelStyle.None)
                DrawKeyLabel(dc, rect, key.NoteNumber);
        }

        foreach (var key in keys.Where(k => k.IsBlack))
        {
            activeStates.TryGetValue(key.NoteNumber, out var state);
            var offset = GetPressOffset(state);
            var rect = new Rect(key.X, offset, key.Width, key.Height);
            DrawKeyGlow(dc, rect, state, cornerRadius: 5);
            var brush = GetKeyBrush(key.NoteNumber, key.IsBlack, state);
            dc.DrawRoundedRectangle(brush, null, rect, 3, 3);
            DrawDetectedOverlay(dc, rect, key.NoteNumber, cornerRadius: 3);

            var shadowRect = new Rect(rect.X - 1, rect.Bottom, rect.Width + 2, 16);
            dc.DrawRectangle(KeyShadowBrush, null, shadowRect);
        }
    }

    private Brush GetKeyBrush(int noteNumber, bool isBlackKey, ActiveKeyState? state)
    {
        if (state == null)
            return isBlackKey ? BlackKeyBrush : WhiteKeyBrush;

        var (baseTop, baseBottom) = isBlackKey ? (BlackKeyTop, BlackKeyBottom) : (WhiteKeyTop, WhiteKeyBottom);
        var handColor = state.IsRightHand ? RightHandColor : LeftHandColor;
        var amount = isBlackKey ? 0.72 * state.GlowAmount : 0.52 * state.GlowAmount;

        return MakeVerticalGradient(
            Blend(baseTop, handColor, amount),
            Blend(baseBottom, handColor, amount));
    }

    private static double GetPressOffset(ActiveKeyState? state)
    {
        return state == null ? 0 : 5.0 * state.PressAmount;
    }

    private void DrawKeyGlow(DrawingContext dc, Rect rect, ActiveKeyState? state, double cornerRadius)
    {
        if (state == null || state.GlowAmount <= 0)
            return;

        var color = state.IsRightHand ? RightHandColor : LeftHandColor;
        var glowRect = Inflate(rect, 5 + 6 * state.GlowAmount);
        var glow = new RadialGradientBrush
        {
            GradientOrigin = new System.Windows.Point(0.5, 0.5),
            Center = new System.Windows.Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(140 * state.GlowAmount), color.R, color.G, color.B), 0.0),
                new GradientStop(Color.FromArgb((byte)(60 * state.GlowAmount), color.R, color.G, color.B), 0.7),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0)
            }
        };
        dc.DrawRoundedRectangle(glow, null, glowRect, cornerRadius, cornerRadius);
    }

    private void DrawKeyLabel(DrawingContext dc, Rect rect, int noteNumber)
    {
        var label = PianoLayoutHelper.GetNoteLabel(noteNumber, NoteLabelStyle);
        var fontSize = Math.Clamp(rect.Width * 0.42, 8, 15);
        var formattedText = new FormattedText(
            label,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            LabelTypeface,
            fontSize,
            LabelBrush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        var x = rect.X + (rect.Width - formattedText.Width) / 2;
        var y = rect.Bottom - formattedText.Height - 6;
        if (y < rect.Y)
            return;

        dc.DrawText(formattedText, new System.Windows.Point(x, y));
    }

    private void DrawDetectedOverlay(DrawingContext dc, Rect rect, int noteNumber, double cornerRadius)
    {
        if (DetectedNoteNumber != noteNumber)
            return;

        dc.DrawRoundedRectangle(
            DetectedNoteBrush,
            null,
            Inflate(rect, -2),
            cornerRadius,
            cornerRadius);
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0.0, 1.0);
        var inverse = 1.0 - amount;

        return Color.FromRgb(
            (byte)(from.R * inverse + to.R * amount),
            (byte)(from.G * inverse + to.G * amount),
            (byte)(from.B * inverse + to.B * amount));
    }

    private static Rect Inflate(Rect r, double amount)
    {
        return new Rect(r.X - amount, r.Y - amount, r.Width + amount * 2, r.Height + amount * 2);
    }
}
