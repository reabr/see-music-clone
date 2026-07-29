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

    private static readonly Brush WhiteKeyBrush = new SolidColorBrush(Color.FromRgb(250, 250, 250));
    private static readonly Brush BlackKeyBrush = new SolidColorBrush(Color.FromRgb(20, 20, 20));
    private static readonly Brush DetectedNoteBrush = new SolidColorBrush(Color.FromRgb(255, 214, 102));
    private static readonly Pen KeyBorderPen = new(new SolidColorBrush(Color.FromRgb(180, 180, 180)), 1);

    static PianoKeyboardControl()
    {
        WhiteKeyBrush.Freeze(); BlackKeyBrush.Freeze();
        DetectedNoteBrush.Freeze();
        KeyBorderPen.Freeze();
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
            dc.DrawRectangle(brush, KeyBorderPen, rect);
            DrawDetectedOverlay(dc, rect, key.NoteNumber, cornerRadius: 0);
        }

        foreach (var key in keys.Where(k => k.IsBlack))
        {
            activeStates.TryGetValue(key.NoteNumber, out var state);
            var offset = GetPressOffset(state);
            var rect = new Rect(key.X, offset, key.Width, key.Height);
            DrawKeyGlow(dc, rect, state, cornerRadius: 5);
            var brush = GetKeyBrush(key.NoteNumber, key.IsBlack, state);
            dc.DrawRectangle(brush, null, rect);
            DrawDetectedOverlay(dc, rect, key.NoteNumber, cornerRadius: 3);
        }

        DrawHands(dc, keys, activeStates);
    }

    private const int MaxFingersPerHand = 5;

    private void DrawHands(DrawingContext dc, List<KeyRect> keys, IReadOnlyDictionary<int, ActiveKeyState> activeStates)
    {
        var keyByNote = new Dictionary<int, KeyRect>(keys.Count);
        foreach (var key in keys)
            keyByNote[key.NoteNumber] = key;

        DrawHand(dc, keyByNote, activeStates, isRightHand: false);
        DrawHand(dc, keyByNote, activeStates, isRightHand: true);
    }

    private void DrawHand(
        DrawingContext dc,
        Dictionary<int, KeyRect> keyByNote,
        IReadOnlyDictionary<int, ActiveKeyState> activeStates,
        bool isRightHand)
    {
        var handNotes = activeStates.Values.Where(s => s.IsRightHand == isRightHand).ToList();
        if (handNotes.Count == 0)
            return;

        var selected = handNotes.Count <= MaxFingersPerHand
            ? handNotes.OrderBy(s => s.NoteNumber).ToList()
            : handNotes.OrderByDescending(s => s.GlowAmount).Take(MaxFingersPerHand).OrderBy(s => s.NoteNumber).ToList();

        int count = selected.Count;
        var fingerXs = new double[count];
        var fingerTipYs = new double[count];
        for (int i = 0; i < count; i++)
        {
            var key = keyByNote[selected[i].NoteNumber];
            fingerXs[i] = key.X + key.Width / 2.0;
            fingerTipYs[i] = GetPressOffset(selected[i]) + 4.0;
        }

        var profiles = GetFingerProfiles(count, isRightHand);
        var color = isRightHand ? RightHandColor : LeftHandColor;

        double palmCenterX = fingerXs.Average();
        double spread = count > 1 ? fingerXs[^1] - fingerXs[0] : 30;
        double palmWidth = Math.Max(46, spread + 34);
        const double palmHeight = 34;
        const double palmBottomY = -34;
        double palmTopY = palmBottomY - palmHeight;

        var palmFill = new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B));
        var palmStroke = new Pen(new SolidColorBrush(Color.FromArgb(150, color.R, color.G, color.B)), 1.4);
        var palmRect = new Rect(palmCenterX - palmWidth / 2, palmTopY, palmWidth, palmHeight);
        dc.DrawRoundedRectangle(palmFill, palmStroke, palmRect, 16, 16);

        for (int i = 0; i < count; i++)
        {
            var (width, length) = profiles[i];
            double x = fingerXs[i];
            double tipY = fingerTipYs[i];
            double topY = Math.Min(palmBottomY - 6, tipY - length);

            var fingerFill = new SolidColorBrush(Color.FromArgb(150, color.R, color.G, color.B));
            var fingerRect = new Rect(x - width / 2, topY, width, tipY - topY);
            dc.DrawRoundedRectangle(fingerFill, null, fingerRect, width / 2, width / 2);

            byte tipAlpha = (byte)(200 + 55 * selected[i].PressAmount);
            var tipFill = new SolidColorBrush(Color.FromArgb(tipAlpha, color.R, color.G, color.B));
            dc.DrawEllipse(tipFill, null, new System.Windows.Point(x, tipY), width * 0.55, width * 0.5);
        }
    }

    private static (double Width, double Length)[] GetFingerProfiles(int count, bool isRightHand)
    {
        // Thumb -> pinky base shapes: thumb short+thick, middle longest, pinky thinnest.
        double[] widths = { 11, 8, 8, 7, 6 };
        double[] lengths = { 30, 42, 46, 42, 32 };

        var result = new (double, double)[count];
        for (int i = 0; i < count; i++)
        {
            int idx = count == 1 ? 2 : (int)Math.Round(i * 4.0 / (count - 1));
            result[i] = (widths[idx], lengths[idx]);
        }

        // Ascending X is thumb->pinky for the right hand, pinky->thumb for the left hand.
        if (!isRightHand)
            Array.Reverse(result);

        return result;
    }

    private Brush GetKeyBrush(int noteNumber, bool isBlackKey, ActiveKeyState? state)
    {
        var baseColor = isBlackKey
            ? Color.FromRgb(20, 20, 20)
            : Color.FromRgb(250, 250, 250);

        if (state == null)
            return isBlackKey ? BlackKeyBrush : WhiteKeyBrush;

        var handColor = state.IsRightHand ? RightHandColor : LeftHandColor;
        var fillColor = Blend(baseColor, handColor, isBlackKey ? 0.72 * state.GlowAmount : 0.52 * state.GlowAmount);
        return new SolidColorBrush(fillColor);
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
        var glow = new SolidColorBrush(Color.FromArgb(
            (byte)(120 * state.GlowAmount),
            color.R,
            color.G,
            color.B));
        var glowRect = Inflate(rect, 4 + 4 * state.GlowAmount);
        dc.DrawRoundedRectangle(glow, null, glowRect, cornerRadius, cornerRadius);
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
