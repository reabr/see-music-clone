using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SeeMusicClone.Core.Editing;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;
using SeeMusicClone.Core.Scoring;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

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
        new FrameworkPropertyMetadata(Array.Empty<PianoNote>(), FrameworkPropertyMetadataOptions.AffectsRender, OnNotesChanged));

    public static readonly DependencyProperty IsEditableProperty = DependencyProperty.Register(
        nameof(IsEditable), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(true));

    public static readonly DependencyProperty GridSecondsProperty = DependencyProperty.Register(
        nameof(GridSeconds), typeof(double), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(0.125));

    /// <summary>Allow click-to-select, drag-to-move, double-click-to-add and Delete to remove notes.</summary>
    public bool IsEditable
    {
        get => (bool)GetValue(IsEditableProperty);
        set => SetValue(IsEditableProperty, value);
    }

    /// <summary>Grid for new notes and for quantizing, in seconds.</summary>
    public double GridSeconds
    {
        get => (double)GetValue(GridSecondsProperty);
        set => SetValue(GridSecondsProperty, value);
    }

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

    public static readonly DependencyProperty ShowEffectsProperty = DependencyProperty.Register(
        nameof(ShowEffects), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowFingerNumbersProperty = DependencyProperty.Register(
        nameof(ShowFingerNumbers), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BackgroundImagePathProperty = DependencyProperty.Register(
        nameof(BackgroundImagePath), typeof(string), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnBackgroundImagePathChanged));

    public static readonly DependencyProperty WatermarkTextProperty = DependencyProperty.Register(
        nameof(WatermarkText), typeof(string), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Glowing notes, hit bursts and sparks, matching the exported video.</summary>
    public bool ShowEffects
    {
        get => (bool)GetValue(ShowEffectsProperty);
        set => SetValue(ShowEffectsProperty, value);
    }

    /// <summary>Draw the suggested finger (1 = thumb ... 5 = little finger) on each falling note.</summary>
    public bool ShowFingerNumbers
    {
        get => (bool)GetValue(ShowFingerNumbersProperty);
        set => SetValue(ShowFingerNumbersProperty, value);
    }

    public string? BackgroundImagePath
    {
        get => (string?)GetValue(BackgroundImagePathProperty);
        set => SetValue(BackgroundImagePathProperty, value);
    }

    public string? WatermarkText
    {
        get => (string?)GetValue(WatermarkTextProperty);
        set => SetValue(WatermarkTextProperty, value);
    }

    private ImageSource? _backgroundImage;

    private static void OnBackgroundImagePathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (FallingNotesControl)d;
        control._backgroundImage = null;
        if (e.NewValue is not string path || !System.IO.File.Exists(path))
            return;

        // A broken picture just falls back to the gradient.
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // do not keep the file locked
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            control._backgroundImage = image;
        }
        catch (Exception)
        {
            control._backgroundImage = null;
        }
    }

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

    /// <summary>Raised when an undoable edit starts (the drag begins, or a click adds/removes a note).</summary>
    public event EventHandler? EditStarted;

    /// <summary>Raised with the full edited note list, during a drag and once for add/remove.</summary>
    public event EventHandler<NotesEditedEventArgs>? NotesEdited;

    /// <summary>Raised when an edit is finished and playback can pick up the new notes.</summary>
    public event EventHandler? EditCompleted;

    private PianoNote? _selectedNote;
    private PianoNote? _dragOriginNote;
    private PianoNote? _dragNote;
    private Point _dragStartPoint;
    private bool _isDragging;

    // Suggested fingers for the current notes; computed when finger numbers are shown, cleared when the notes change.
    private IReadOnlyDictionary<PianoNote, int>? _fingerNumbers;

    private static readonly Pen SelectionPen = CreateSelectionPen();
    private static readonly Typeface FingerTypeface =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly System.Windows.Media.Brush FingerShadowBrush = CreateFrozenBrush(Color.FromArgb(140, 0, 0, 0));

    public FallingNotesControl()
    {
        Focusable = true;
    }

    private static Pen CreateSelectionPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 2);
        pen.Freeze();
        return pen;
    }

    private static System.Windows.Media.Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static void OnNotesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (FallingNotesControl)d;
        if (control._selectedNote != null &&
            (e.NewValue is not IReadOnlyList<PianoNote> notes ||
             !notes.Any(n => ReferenceEquals(n, control._selectedNote))))
        {
            control._selectedNote = null;
        }

        control._fingerNumbers = null;
        control.InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEditable || Notes.Count == 0)
            return;

        Focus();
        var point = e.GetPosition(this);
        var hit = HitTestNote(point);
        if (hit != null)
        {
            _selectedNote = hit;
            _dragOriginNote = hit;
            _dragNote = hit;
            _dragStartPoint = point;
            _isDragging = false;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2)
        {
            AddNoteAt(point);
            e.Handled = true;
            return;
        }

        if (_selectedNote != null)
        {
            _selectedNote = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragNote == null || _dragOriginNote == null || e.LeftButton != MouseButtonState.Pressed)
            return;

        var point = e.GetPosition(this);
        if (!_isDragging)
        {
            if (Math.Abs(point.X - _dragStartPoint.X) < 4 && Math.Abs(point.Y - _dragStartPoint.Y) < 4)
                return;

            _isDragging = true;
            EditStarted?.Invoke(this, EventArgs.Empty);
        }

        var deltaSeconds = -(point.Y - _dragStartPoint.Y) / Math.Max(1, NoteSpeed);
        var start = _dragOriginNote.StartTimeSeconds + deltaSeconds;
        var noteNumber = NoteNumberAt(point.X, _dragNote.NoteNumber);
        var moved = NoteEditor.MoveNote(_dragNote, noteNumber, start);
        var updated = NoteEditor.Replace(Notes, _dragNote, moved);

        _dragNote = moved;
        _selectedNote = moved;
        NotesEdited?.Invoke(this, new NotesEditedEventArgs(updated, "Move note"));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        EndDrag();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _selectedNote != null && IsEditable)
        {
            var removed = _selectedNote;
            _selectedNote = null;
            _dragNote = null;
            _dragOriginNote = null;
            InvalidateVisual();

            EditStarted?.Invoke(this, EventArgs.Empty);
            NotesEdited?.Invoke(this, new NotesEditedEventArgs(NoteEditor.Remove(Notes, removed), "Delete note"));
            EditCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void EndDrag()
    {
        if (IsMouseCaptured && Mouse.LeftButton != MouseButtonState.Pressed)
            ReleaseMouseCapture();

        var wasDragging = _isDragging;
        _isDragging = false;
        _dragNote = null;
        _dragOriginNote = null;

        if (wasDragging)
            EditCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void AddNoteAt(Point point)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        var keys = PianoLayout.Compute(ActualWidth, ActualHeight);
        if (keys.Count == 0)
            return;

        var noteNumber = keys.OrderBy(k => Math.Abs(point.X - (k.X + k.Width / 2))).First().NoteNumber;
        var time = CurrentTime + (ActualHeight - point.Y) / Math.Max(1, NoteSpeed);
        var grid = Math.Max(0.01, GridSeconds);
        var added = NoteEditor.CreateNote(noteNumber, NoteEditor.SnapToGrid(time, grid), grid);

        _selectedNote = added;
        EditStarted?.Invoke(this, EventArgs.Empty);
        NotesEdited?.Invoke(this, new NotesEditedEventArgs(NoteEditor.Add(Notes, added), "Add note"));
        EditCompleted?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private int NoteNumberAt(double x, int fallback)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return fallback;

        var keys = PianoLayout.Compute(ActualWidth, ActualHeight);
        return keys.Count == 0
            ? fallback
            : keys.OrderBy(k => Math.Abs(x - (k.X + k.Width / 2))).First().NoteNumber;
    }

    /// <summary>
    /// The note under a point: the one drawn on top (closest to the keyboard) when notes overlap.
    /// </summary>
    private PianoNote? HitTestNote(Point point)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
            return null;

        var keys = PianoLayout.Compute(width, height);
        var keyByNote = keys.ToDictionary(k => k.NoteNumber);
        PianoNote? best = null;
        double bestBottom = double.MaxValue;

        foreach (var note in Notes)
        {
            if (!keyByNote.TryGetValue(note.NoteNumber, out var key))
                continue;

            double bottomY = height - (note.StartTimeSeconds - CurrentTime) * NoteSpeed;
            double topY = bottomY - note.DurationSeconds * NoteSpeed;
            double visibleTop = Math.Max(0, topY);
            double visibleBottom = Math.Min(height, bottomY);
            if (visibleBottom <= visibleTop)
                continue;

            var rect = new Rect(key.X + 1, visibleTop, Math.Max(1, key.Width - 2), visibleBottom - visibleTop);
            if (point.X < rect.X - 2 || point.X > rect.Right + 2 || point.Y < rect.Y - 2 || point.Y > rect.Bottom + 2)
                continue;

            if (bottomY < bestBottom)
            {
                best = note;
                bestBottom = bottomY;
            }
        }

        return best;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        DrawBackground(dc, width, height);

        var keys = PianoLayout.Compute(width, height);
        var keyByNote = keys.ToDictionary(k => k.NoteNumber);
        var nextSameKeyStartTimes = NoteRenderStyle.BuildNextSameKeyStartTimes(Notes);
        var fingerNumbers = ShowFingerNumbers ? _fingerNumbers ??= FingerAssigner.Assign(Notes) : null;
        double pixelsPerDip = fingerNumbers != null ? VisualTreeHelper.GetDpi(this).PixelsPerDip : 1.0;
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
                baseColor = note.IsRightHand ? RightHandColor : LeftHandColor;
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

            if (ShowEffects)
            {
                // Soft halo like the exported video.
                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(40, baseColor.R, baseColor.G, baseColor.B)),
                    null,
                    Inflate(noteRect, 4),
                    7, 7);
            }

            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(60, baseColor.R, baseColor.G, baseColor.B)),
                null,
                Inflate(noteRect, 1),
                5, 5);

            dc.DrawRoundedRectangle(gradientBrush, null, noteRect, 3, 3);

            if (IsEditable && ReferenceEquals(note, _selectedNote))
                dc.DrawRoundedRectangle(null, SelectionPen, Inflate(noteRect, 2), 4, 4);

            if (fingerNumbers != null && fingerNumbers.TryGetValue(note, out int finger))
                DrawFingerNumber(dc, noteRect, finger, pixelsPerDip);
        }

        if (ShowEffects)
            DrawHitEffects(dc, keys, keyByNote, width, height);

        DrawWatermark(dc, width);
    }

    /// <summary>
    /// The suggested finger digit just above the note's bottom edge, matching the exported video:
    /// white with a dark offset copy so it stays readable on any note colour.
    /// </summary>
    private static void DrawFingerNumber(DrawingContext dc, Rect noteRect, int finger, double pixelsPerDip)
    {
        double fontSize = Math.Clamp(noteRect.Width * 0.62, 9, 20);
        double pad = fontSize * 0.2;

        string digit = finger.ToString(CultureInfo.InvariantCulture);
        var text = new FormattedText(
            digit, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            FingerTypeface, fontSize, Brushes.White, pixelsPerDip);
        if (noteRect.Height < text.Height + pad * 2)
            return;

        var shadow = new FormattedText(
            digit, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            FingerTypeface, fontSize, FingerShadowBrush, pixelsPerDip);

        double x = noteRect.X + (noteRect.Width - text.Width) / 2;
        double y = noteRect.Bottom - pad - text.Height;
        double shadowOffset = Math.Max(1, fontSize * 0.07);
        dc.DrawText(shadow, new Point(x + shadowOffset, y + shadowOffset));
        dc.DrawText(text, new Point(x, y));
    }

    private void DrawBackground(DrawingContext dc, double width, double height)
    {
        var area = new Rect(0, 0, width, height);
        if (_backgroundImage != null)
        {
            // Fill the area (crop, never stretch), then darken so notes stay readable.
            dc.PushClip(new RectangleGeometry(area));
            double scale = Math.Max(width / _backgroundImage.Width, height / _backgroundImage.Height);
            double w = _backgroundImage.Width * scale, h = _backgroundImage.Height * scale;
            dc.DrawImage(_backgroundImage, new Rect((width - w) / 2, (height - h) / 2, w, h));
            dc.Pop();
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null, area);
            return;
        }

        var gradient = new LinearGradientBrush(Color.FromRgb(24, 22, 34), Color.FromRgb(10, 10, 14), 90);
        dc.DrawRectangle(gradient, null, area);
    }

    /// <summary>Light bursts at the keyboard edge (the bottom of this control) and sparks above them.</summary>
    private void DrawHitEffects(DrawingContext dc, List<KeyRect> keys, Dictionary<int, KeyRect> keyByNote, double width, double height)
    {
        double whiteKeyWidth = keys.Where(k => !k.IsBlack).Select(k => k.Width).DefaultIfEmpty(width / 52).Average();

        foreach (var (noteNumber, state) in ActiveNoteCalculator.GetActiveKeyStates(Notes, CurrentTime))
        {
            if (state.GlowAmount <= 0 || !keyByNote.TryGetValue(noteNumber, out var key))
                continue;

            var color = state.IsRightHand ? RightHandColor : LeftHandColor;
            double radius = whiteKeyWidth * (1.6 + 0.8 * state.PressAmount);
            var burst = new RadialGradientBrush(
                Color.FromArgb((byte)(170 * state.GlowAmount), color.R, color.G, color.B),
                Color.FromArgb(0, color.R, color.G, color.B));
            dc.DrawEllipse(burst, null, new Point(key.X + key.Width / 2, height), radius, radius);
        }

        foreach (var spark in HitEffects.GetSparks(Notes, CurrentTime))
        {
            if (!keyByNote.TryGetValue(spark.NoteNumber, out var key))
                continue;

            var color = spark.IsRightHand ? RightHandColor : LeftHandColor;
            var core = LightenColor(color, 0.6);
            byte alpha = (byte)(255 * Math.Clamp(spark.Alpha, 0, 1));
            double x = key.X + key.Width / 2 + spark.OffsetX * whiteKeyWidth;
            double y = height - spark.Rise * height;
            double r = Math.Max(1.2, spark.Size * whiteKeyWidth);

            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(alpha / 3), color.R, color.G, color.B)), null, new Point(x, y), r * 2, r * 2);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, core.R, core.G, core.B)), null, new Point(x, y), r * 0.7, r * 0.7);
        }

        // Glowing line where the notes meet the keys.
        var line = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, LeftHandColor.R, LeftHandColor.G, LeftHandColor.B), 0),
                new GradientStop(LeftHandColor, 0.2),
                new GradientStop(RightHandColor, 0.8),
                new GradientStop(Color.FromArgb(0, RightHandColor.R, RightHandColor.G, RightHandColor.B), 1)
            }
        };
        dc.DrawRectangle(line, null, new Rect(0, height - 2, width, 2));
    }

    private void DrawWatermark(DrawingContext dc, double width)
    {
        if (string.IsNullOrWhiteSpace(WatermarkText))
            return;

        var text = new FormattedText(
            WatermarkText,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            Math.Max(13, Math.Min(width, ActualHeight) * 0.032),
            new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double margin = Math.Min(width, ActualHeight) * 0.03;
        dc.DrawText(text, new Point(width - margin - text.Width, margin));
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
