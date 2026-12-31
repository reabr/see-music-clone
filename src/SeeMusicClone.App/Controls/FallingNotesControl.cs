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

    public static readonly DependencyProperty ParticlesProperty = DependencyProperty.Register(
        nameof(Particles), typeof(ParticleStyle), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(ParticleStyle.Sparks, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ParticleAmountProperty = DependencyProperty.Register(
        nameof(ParticleAmount), typeof(ParticleDensity), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(ParticleDensity.Normal, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowLedStripProperty = DependencyProperty.Register(
        nameof(ShowLedStrip), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NoteShapeProperty = DependencyProperty.Register(
        nameof(NoteShape), typeof(NoteBodyShape), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(NoteBodyShape.Bar, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PerspectiveProperty = DependencyProperty.Register(
        nameof(Perspective), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowHandsProperty = DependencyProperty.Register(
        nameof(ShowHands), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowFingerNumbersProperty = DependencyProperty.Register(
        nameof(ShowFingerNumbers), typeof(bool), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BackgroundImagePathsProperty = DependencyProperty.Register(
        nameof(BackgroundImagePaths), typeof(IReadOnlyList<string>), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(Array.Empty<string>(), FrameworkPropertyMetadataOptions.AffectsRender, OnBackgroundImagePathsChanged));

    public static readonly DependencyProperty BackgroundSlideSecondsProperty = DependencyProperty.Register(
        nameof(BackgroundSlideSeconds), typeof(double), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WatermarkTextProperty = DependencyProperty.Register(
        nameof(WatermarkText), typeof(string), typeof(FallingNotesControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Glowing notes, hit bursts and sparks, matching the exported video.</summary>
    public bool ShowEffects
    {
        get => (bool)GetValue(ShowEffectsProperty);
        set => SetValue(ShowEffectsProperty, value);
    }

    /// <summary>Shape of the particles thrown up from struck keys (while <see cref="ShowEffects"/> is on).</summary>
    public ParticleStyle Particles
    {
        get => (ParticleStyle)GetValue(ParticlesProperty);
        set => SetValue(ParticlesProperty, value);
    }

    /// <summary>How many particles each struck key gives off.</summary>
    public ParticleDensity ParticleAmount
    {
        get => (ParticleDensity)GetValue(ParticleAmountProperty);
        set => SetValue(ParticleAmountProperty, value);
    }

    /// <summary>Simulated LED strip along the keyboard edge: each LED lights in the hand colour of the key played.</summary>
    public bool ShowLedStrip
    {
        get => (bool)GetValue(ShowLedStripProperty);
        set => SetValue(ShowLedStripProperty, value);
    }

    /// <summary>Shape of the falling notes: the classic bar, a faceted crystal or a 3D block.</summary>
    public NoteBodyShape NoteShape
    {
        get => (NoteBodyShape)GetValue(NoteShapeProperty);
        set => SetValue(NoteShapeProperty, value);
    }

    /// <summary>3D depth: notes fall down lanes that narrow towards a vanishing point above the keyboard.</summary>
    public bool Perspective
    {
        get => (bool)GetValue(PerspectiveProperty);
        set => SetValue(PerspectiveProperty, value);
    }

    /// <summary>Animated 2D hands: fingertips that land on the keys of the notes being played.</summary>
    public bool ShowHands
    {
        get => (bool)GetValue(ShowHandsProperty);
        set => SetValue(ShowHandsProperty, value);
    }

    /// <summary>Draw the suggested finger (1 = thumb ... 5 = little finger) on each falling note.</summary>
    public bool ShowFingerNumbers
    {
        get => (bool)GetValue(ShowFingerNumbersProperty);
        set => SetValue(ShowFingerNumbersProperty, value);
    }

    /// <summary>Pictures behind the notes, in order; several of them cross-fade across the song like the export.</summary>
    public IReadOnlyList<string> BackgroundImagePaths
    {
        get => (IReadOnlyList<string>)GetValue(BackgroundImagePathsProperty);
        set => SetValue(BackgroundImagePathsProperty, value);
    }

    /// <summary>Seconds each background picture stays on screen before fading to the next.</summary>
    public double BackgroundSlideSeconds
    {
        get => (double)GetValue(BackgroundSlideSecondsProperty);
        set => SetValue(BackgroundSlideSecondsProperty, value);
    }

    public string? WatermarkText
    {
        get => (string?)GetValue(WatermarkTextProperty);
        set => SetValue(WatermarkTextProperty, value);
    }

    private List<ImageSource> _backgroundImages = new();

    private static void OnBackgroundImagePathsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (FallingNotesControl)d;
        var images = new List<ImageSource>();
        if (e.NewValue is IReadOnlyList<string> paths)
        {
            foreach (var path in paths)
            {
                // A missing or broken picture is skipped; the others still show.
                if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
                    continue;

                try
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad; // do not keep the file locked
                    image.UriSource = new Uri(path);
                    image.EndInit();
                    image.Freeze();
                    images.Add(image);
                }
                catch (Exception)
                {
                    // Skip the broken picture.
                }
            }
        }

        control._backgroundImages = images;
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
        double whiteKeyWidth = keys.Where(k => !k.IsBlack).Select(k => k.Width).DefaultIfEmpty(width / 52).Average();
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

            var (noteX, noteWidth) = NoteRenderStyle.GetNoteColumn(
                key.X, key.Width, key.IsBlack, whiteKeyWidth, tallFrame: height > width);
            var rect = new Rect(noteX + 1, visibleTop, Math.Max(1, noteWidth - 2), visibleBottom - visibleTop);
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
        double whiteKeyWidth = keys.Where(k => !k.IsBlack).Select(k => k.Width).DefaultIfEmpty(width / 52).Average();
        bool tallFrame = height > width;
        var fingerNumbers = ShowFingerNumbers || ShowHands ? _fingerNumbers ??= FingerAssigner.Assign(Notes) : null;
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

            var (noteX, noteWidth) = NoteRenderStyle.GetNoteColumn(
                key.X, key.Width, key.IsBlack, whiteKeyWidth, tallFrame);
            var noteRect = new Rect(noteX + 1, noteY, Math.Max(1, noteWidth - 2), noteHeight);

            if (NoteShape == NoteBodyShape.Bar && !Perspective)
            {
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
            }
            else
            {
                DrawStyledNote(dc, noteRect, baseColor, width, height);
            }

            if (IsEditable && ReferenceEquals(note, _selectedNote))
                dc.DrawRoundedRectangle(null, SelectionPen, Inflate(noteRect, 2), 4, 4);

            if (fingerNumbers != null && fingerNumbers.TryGetValue(note, out int finger))
                DrawFingerNumber(dc, noteRect, finger, pixelsPerDip);
        }

        if (ShowEffects)
            DrawHitEffects(dc, keys, keyByNote, width, height);

        if (ShowLedStrip)
            DrawLedStrip(dc, keys, keyByNote, width, height);

        if (ShowHands && fingerNumbers != null)
            DrawVirtualHands(dc, keys, keyByNote, width, height, fingerNumbers);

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
        if (_backgroundImages.Count > 0)
        {
            // Same slideshow as the exported video: several pictures share the song evenly and
            // cross-fade into each other. Fill the area (crop, never stretch), then darken so notes stay readable.
            var (current, next, blend) = BackgroundSlideshow.GetSlide(
                CurrentTime, _backgroundImages.Count, BackgroundSlideSeconds);
            dc.PushClip(new RectangleGeometry(area));
            DrawCoverImage(dc, _backgroundImages[current], width, height);
            if (blend > 0 && next != current)
            {
                dc.PushOpacity(blend);
                DrawCoverImage(dc, _backgroundImages[next], width, height);
                dc.Pop();
            }
            dc.Pop();
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null, area);
            return;
        }

        var gradient = new LinearGradientBrush(Color.FromRgb(24, 22, 34), Color.FromRgb(10, 10, 14), 90);
        dc.DrawRectangle(gradient, null, area);
    }

    private static void DrawCoverImage(DrawingContext dc, ImageSource image, double width, double height)
    {
        double scale = Math.Max(width / image.Width, height / image.Height);
        double w = image.Width * scale, h = image.Height * scale;
        dc.DrawImage(image, new Rect((width - w) / 2, (height - h) / 2, w, h));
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

        foreach (var particle in HitEffects.GetParticles(Notes, CurrentTime, Particles, ParticleAmount))
        {
            if (!keyByNote.TryGetValue(particle.NoteNumber, out var key))
                continue;

            var color = particle.IsRightHand ? RightHandColor : LeftHandColor;
            var core = LightenColor(color, Particles == ParticleStyle.Embers ? 0.45 : 0.6);
            byte alpha = (byte)(255 * Math.Clamp(particle.Alpha, 0, 1));
            double x = key.X + key.Width / 2 + particle.OffsetX * whiteKeyWidth;
            double headY = height - particle.Rise * height;
            double r = Math.Max(1.2, particle.Size * whiteKeyWidth);

            if (particle.Length > 0 && Particles == ParticleStyle.Rays)
            {
                // A soft beam: bright at its foot (nearest the keyboard), fading to nothing at the head.
                double tailY = headY + particle.Length * height;
                if (tailY - headY < 1)
                    continue;
                var beam = new LinearGradientBrush(
                    Color.FromArgb(0, color.R, color.G, color.B),
                    Color.FromArgb(alpha, color.R, color.G, color.B),
                    new Point(0, 0),
                    new Point(0, 1));
                dc.DrawRectangle(beam, null, new Rect(x - r, headY, r * 2, tailY - headY));
            }
            else if (particle.Length > 0)
            {
                // A thin trail (streak) with a rounded head at the top and a dimmer halo around it.
                double tailY = headY + particle.Length * height;
                var haloPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.8), color.R, color.G, color.B)), r * 2.4)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(haloPen, new Point(x, headY), new Point(x, tailY));
                var corePen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, core.R, core.G, core.B)), Math.Max(1.2, r * 0.9))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(corePen, new Point(x, headY), new Point(x, tailY));
            }
            else
            {
                // Sparks and embers are glowing dots; embers are a little softer and warmer.
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(alpha / 3), color.R, color.G, color.B)), null, new Point(x, headY), r * 2, r * 2);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, core.R, core.G, core.B)), null, new Point(x, headY), r * 0.7, r * 0.7);
            }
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

    /// <summary>
    /// Simulated LED strip along the keyboard edge (the bottom of this control): a dark rail with
    /// one LED over each key. A key that is down lights its LED in the hand colour, with a glow
    /// around it and a soft wash of light rising into the falling notes.
    /// </summary>
    private void DrawLedStrip(DrawingContext dc, List<KeyRect> keys, Dictionary<int, KeyRect> keyByNote, double width, double height)
    {
        double whiteKeyWidth = keys.Where(k => !k.IsBlack).Select(k => k.Width).DefaultIfEmpty(width / 52).Average();
        double ledHeight = Math.Max(2, whiteKeyWidth * 0.2);
        double railTop = height - ledHeight * 2.2;

        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(210, 28, 27, 34)), null, new Rect(0, railTop, width, ledHeight));

        var idleBrush = new SolidColorBrush(Color.FromArgb(170, 72, 70, 82));
        var ledRects = new Dictionary<int, Rect>();
        foreach (var key in keys)
        {
            double cx = key.X + key.Width / 2;
            double ledWidth = Math.Max(ledHeight, key.Width * (key.IsBlack ? 0.85 : 0.6));
            var ledRect = new Rect(cx - ledWidth / 2, railTop + ledHeight * 0.15, ledWidth, ledHeight * 0.7);
            ledRects[key.NoteNumber] = ledRect;
            dc.DrawRoundedRectangle(idleBrush, null, ledRect, ledHeight * 0.35, ledHeight * 0.35);
        }

        double washHeight = height * 0.22;
        foreach (var (noteNumber, state) in ActiveNoteCalculator.GetActiveKeyStates(Notes, CurrentTime))
        {
            if (state.GlowAmount <= 0 || !keyByNote.TryGetValue(noteNumber, out var key) || !ledRects.TryGetValue(noteNumber, out var ledRect))
                continue;

            var color = state.IsRightHand ? RightHandColor : LeftHandColor;
            double glow = Math.Clamp(state.GlowAmount, 0, 1);
            double cx = key.X + key.Width / 2;

            // Glow around the lit LED, then the LED itself in a lighter shade of the hand colour.
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb((byte)(150 * glow), color.R, color.G, color.B)),
                null, Inflate(ledRect, ledHeight * 1.1), ledHeight, ledHeight);
            var lit = LightenColor(color, 0.35);
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb((byte)(255 * glow), lit.R, lit.G, lit.B)),
                null, ledRect, ledHeight * 0.35, ledHeight * 0.35);

            // Soft wash of light rising above the lit LED.
            double halfWash = key.Width * 1.6;
            var wash = new LinearGradientBrush(
                Color.FromArgb((byte)(95 * glow), color.R, color.G, color.B),
                Color.FromArgb(0, color.R, color.G, color.B),
                new Point(0, 1),
                new Point(0, 0));
            dc.DrawRectangle(wash, null, new Rect(cx - halfWash, railTop - washHeight, halfWash * 2, washHeight));
        }
    }

    /// <summary>
    /// A note in a crystal, block or perspective look (matching the exported video): the flat
    /// rectangle becomes a perspective quad when <see cref="Perspective"/> is on, and every shape is
    /// built from fractions of that quad.
    /// </summary>
    private void DrawStyledNote(DrawingContext dc, Rect noteRect, Color baseColor, double viewWidth, double viewHeight)
    {
        double centerX = viewWidth / 2;
        var quad = Perspective
            ? PerspectiveView.MapRect(noteRect.Left, noteRect.Top, noteRect.Right, noteRect.Bottom, centerX, viewHeight)
            : PerspectiveQuad.FromRect(noteRect.Left, noteRect.Top, noteRect.Right, noteRect.Bottom);

        var body = NoteShape == NoteBodyShape.Crystal
            ? PolygonFromFractions(quad, NoteShapeGeometry.CrystalOutline)
            : PolygonFromQuad(quad);

        if (ShowEffects)
        {
            // Soft halo around the note's own outline.
            var haloBrush = new SolidColorBrush(Color.FromArgb(40, baseColor.R, baseColor.G, baseColor.B));
            var haloPen = new Pen(haloBrush, 8) { LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(haloBrush, haloPen, body);
        }

        if (NoteShape == NoteBodyShape.Block)
        {
            // Lit top face first, then the body covers its lower edge.
            double depth = noteRect.Width * NoteShapeGeometry.BlockTopDepth;
            double backY = noteRect.Top - depth;
            double backLeftX = noteRect.Left + noteRect.Width * NoteShapeGeometry.BlockTopInset;
            double backRightX = noteRect.Right - noteRect.Width * NoteShapeGeometry.BlockTopInset;
            var backLeft = Perspective ? PerspectiveView.MapPoint(backLeftX, backY, centerX, viewHeight) : new PerspectivePoint(backLeftX, backY);
            var backRight = Perspective ? PerspectiveView.MapPoint(backRightX, backY, centerX, viewHeight) : new PerspectivePoint(backRightX, backY);

            var topFace = new StreamGeometry();
            using (var ctx = topFace.Open())
            {
                ctx.BeginFigure(new Point(quad.TopLeft.X, quad.TopLeft.Y), isFilled: true, isClosed: true);
                ctx.PolyLineTo(new[]
                {
                    new Point(quad.TopRight.X, quad.TopRight.Y),
                    new Point(backRight.X, backRight.Y),
                    new Point(backLeft.X, backLeft.Y)
                }, isStroked: false, isSmoothJoin: false);
            }
            topFace.Freeze();
            dc.DrawGeometry(new SolidColorBrush(LightenColor(baseColor, 0.5)), null, topFace);
        }

        if (NoteShape == NoteBodyShape.Crystal)
        {
            DrawCrystalNote(dc, quad, baseColor);
            return;
        }

        if (!ShowEffects)
        {
            dc.DrawGeometry(new SolidColorBrush(baseColor), null, body);
            return;
        }

        var gradientBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(LightenColor(baseColor, 0.35), 0.0),
                new GradientStop(baseColor, 0.45),
                new GradientStop(DarkenColor(baseColor, 0.22), 1.0)
            }
        };
        dc.DrawGeometry(gradientBrush, null, body);
    }

    /// <summary>A faceted gem: darker left facet, lighter right facet, centre panel and a bright ridge.</summary>
    private static void DrawCrystalNote(DrawingContext dc, PerspectiveQuad quad, Color color)
    {
        dc.DrawGeometry(new SolidColorBrush(DarkenColor(color, 0.2)), null, PolygonFromFractions(quad, NoteShapeGeometry.CrystalLeftFacet));
        dc.DrawGeometry(new SolidColorBrush(LightenColor(color, 0.14)), null, PolygonFromFractions(quad, NoteShapeGeometry.CrystalRightFacet));
        dc.DrawGeometry(new SolidColorBrush(color), null, PolygonFromFractions(quad, NoteShapeGeometry.CrystalCenterFacet));

        var ridgeTop = quad.PointAt(0.5, 0.04);
        var ridgeBottom = quad.PointAt(0.5, 0.96);
        var ridge = LightenColor(color, 0.7);
        var ridgePen = new Pen(new SolidColorBrush(Color.FromArgb(200, ridge.R, ridge.G, ridge.B)), Math.Max(1, quad.TopWidth * 0.06))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        dc.DrawLine(ridgePen, new Point(ridgeTop.X, ridgeTop.Y), new Point(ridgeBottom.X, ridgeBottom.Y));
    }

    private static StreamGeometry PolygonFromQuad(PerspectiveQuad quad) =>
        Polygon(
            new Point(quad.TopLeft.X, quad.TopLeft.Y),
            new Point(quad.TopRight.X, quad.TopRight.Y),
            new Point(quad.BottomRight.X, quad.BottomRight.Y),
            new Point(quad.BottomLeft.X, quad.BottomLeft.Y));

    private static StreamGeometry PolygonFromFractions(PerspectiveQuad quad, IReadOnlyList<(double X, double Y)> fractions)
    {
        var points = new Point[fractions.Count];
        for (int i = 0; i < fractions.Count; i++)
        {
            var p = quad.PointAt(fractions[i].X, fractions[i].Y);
            points[i] = new Point(p.X, p.Y);
        }
        return Polygon(points);
    }

    private static StreamGeometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], isFilled: true, isClosed: true);
            ctx.PolyLineTo(points.Skip(1).ToArray(), isStroked: false, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// The animated 2D hands (same geometry as the exported video): each finger is a rounded capsule
    /// rising from the key it is on, with a lighter fingertip; a paler palm sits behind the fingers;
    /// the fingertip glows while its note sounds.
    /// </summary>
    private void DrawVirtualHands(
        DrawingContext dc,
        List<KeyRect> keys,
        Dictionary<int, KeyRect> keyByNote,
        double width,
        double height,
        IReadOnlyDictionary<PianoNote, int> fingerNumbers)
    {
        double whiteKeyWidth = keys.Where(k => !k.IsBlack).Select(k => k.Width).DefaultIfEmpty(width / 52).Average();
        var fingers = VirtualHands.FingersAt(Notes, CurrentTime, fingerNumbers);

        foreach (bool right in new[] { false, true })
        {
            var color = right ? RightHandColor : LeftHandColor;
            var tips = new List<(VirtualFinger Finger, double X, double BottomY, double Width, double TopY)>();
            foreach (var finger in fingers.Where(f => f.IsRightHand == right).OrderBy(f => f.Finger))
            {
                if (!keyByNote.TryGetValue(finger.FromNote, out var fromKey))
                    continue;

                double fromX = fromKey.X + fromKey.Width / 2;
                double toX = fromX;
                if (finger.ToNote != finger.FromNote && keyByNote.TryGetValue(finger.ToNote, out var toKey))
                    toX = toKey.X + toKey.Width / 2;

                double x = fromX + (toX - fromX) * finger.Progress;
                double fingerWidth = Math.Max(2, whiteKeyWidth * VirtualHands.FingerWidthInKeys);
                double hover = whiteKeyWidth * VirtualHands.HoverInKeys;
                double bottomY = height - (1 - finger.Press) * hover;
                double length = whiteKeyWidth * VirtualHands.FingerLength(finger.Finger);
                tips.Add((finger, x, bottomY, fingerWidth, bottomY - length));
            }

            if (tips.Count == 0)
                continue;

            // Palm behind the fingers: a wide rounded bar across the visible fingers.
            if (tips.Count >= 2)
            {
                double left = tips.Min(t => t.X - t.Width / 2) - whiteKeyWidth * 0.15;
                double rightEdge = tips.Max(t => t.X + t.Width / 2) + whiteKeyWidth * 0.15;
                double palmHeight = whiteKeyWidth * VirtualHands.PalmHeightInKeys;
                double palmTop = tips.Min(t => t.TopY) - palmHeight * 0.55;
                byte palmAlpha = (byte)Math.Clamp(tips.Max(t => t.Finger.Alpha) * 80, 0, 255);
                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(palmAlpha, color.R, color.G, color.B)),
                    null,
                    new Rect(left, palmTop, rightEdge - left, palmHeight),
                    palmHeight * 0.45, palmHeight * 0.45);
            }

            foreach (var (finger, x, bottomY, fingerWidth, topY) in tips)
            {
                byte alpha = (byte)Math.Clamp((110 + 90 * finger.Press) * finger.Alpha, 0, 255);

                if (finger.Press > 0)
                {
                    // Soft glow where the fingertip meets the pressed key.
                    double radius = fingerWidth * 1.4;
                    var glowBrush = new RadialGradientBrush(
                        Color.FromArgb((byte)(150 * finger.Alpha * finger.Press), color.R, color.G, color.B),
                        Color.FromArgb(0, color.R, color.G, color.B));
                    dc.DrawEllipse(glowBrush, null, new Point(x, bottomY), radius, radius * 0.7);
                }

                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                    null,
                    new Rect(x - fingerWidth / 2, topY, fingerWidth, bottomY - topY),
                    fingerWidth / 2, fingerWidth / 2);

                // Lighter rounded fingertip.
                var tipColor = LightenColor(color, 0.35);
                dc.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.85), tipColor.R, tipColor.G, tipColor.B)),
                    null,
                    new Point(x, bottomY - fingerWidth / 2),
                    fingerWidth / 2, fingerWidth / 2);
            }
        }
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
