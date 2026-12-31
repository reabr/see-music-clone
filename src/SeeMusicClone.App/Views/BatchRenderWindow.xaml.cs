using System.IO;
using System.Windows;
using Microsoft.Win32;
using SeeMusicClone.Core.Batch;
using MessageBox = System.Windows.MessageBox;

namespace SeeMusicClone.App.Views;

public partial class BatchRenderWindow : Window
{
    private CancellationTokenSource? _cts;

    private readonly BatchLook? _look;

    public BatchRenderWindow()
        : this(soundFontPath: null, fps: 60, crf: 18, preset: "medium")
    {
    }

    /// <summary>Opens the dialog pre-filled with the main window's export settings.</summary>
    public BatchRenderWindow(string? soundFontPath, int fps, int crf, string preset, BatchLook? look = null)
    {
        InitializeComponent();
        _look = look;

        SoundFontBox.Text = soundFontPath ?? string.Empty;
        SelectComboItem(FpsCombo, item => (string?)item.Content == fps.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectComboItem(QualityCombo, item => (string?)item.Tag == $"{crf}|{preset}");
    }

    private static void SelectComboItem(System.Windows.Controls.ComboBox combo, Func<System.Windows.Controls.ComboBoxItem, bool> match)
    {
        var item = combo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(match);
        if (item != null)
            combo.SelectedItem = item;
    }

    private void BrowseSoundFont_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "SoundFont (*.sf2)|*.sf2|All files (*.*)|*.*",
            Title = "Choose a piano SoundFont"
        };
        if (dialog.ShowDialog() == true)
            SoundFontBox.Text = dialog.FileName;
    }

    private void BrowseInput_Click(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();
        if (path != null) InputFolderBox.Text = path;
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var path = PickFolder();
        if (path != null) OutputFolderBox.Text = path;
    }

    // OpenFolderDialog requires .NET 8 / WinForms interop is avoided here by using
    // the folder-picking mode of the standard file dialog (Windows 11 / recent .NET SDKs).
    private static string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Select folder" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private async void RenderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_cts != null)
        {
            _cts.Cancel();
            RenderButton.IsEnabled = false;
            ProgressText.Text = "Cancelling...";
            return;
        }

        if (string.IsNullOrWhiteSpace(InputFolderBox.Text) || string.IsNullOrWhiteSpace(OutputFolderBox.Text))
        {
            MessageBox.Show("Please choose both an input and output folder.");
            return;
        }

        var resolutionText = ((System.Windows.Controls.ComboBoxItem)ResolutionCombo.SelectedItem).Content!.ToString()!;
        var parts = resolutionText.Split('x');
        int width = int.Parse(parts[0]);
        int height = int.Parse(parts[1]);
        int fps = int.Parse(((System.Windows.Controls.ComboBoxItem)FpsCombo.SelectedItem).Content!.ToString()!);
        var qualityParts = ((string)((System.Windows.Controls.ComboBoxItem)QualityCombo.SelectedItem).Tag).Split('|');

        var soundFontPath = SoundFontBox.Text.Trim();
        if (soundFontPath.Length > 0 && !File.Exists(soundFontPath))
        {
            MessageBox.Show($"SoundFont not found:\n{soundFontPath}", "Batch render",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var options = new BatchRenderOptions
        {
            Width = width,
            Height = height,
            Fps = fps,
            Crf = int.Parse(qualityParts[0], System.Globalization.CultureInfo.InvariantCulture),
            VideoPreset = qualityParts[1],
            SoundFontPath = soundFontPath.Length > 0 ? soundFontPath : null,
            NoteSpeedPixelsPerSecond = SpeedSlider.Value,
            OutputFolder = OutputFolderBox.Text,
            ShowTitleCard = TitleCardCheckBox.IsChecked == true,
            // The checkbox turns labels on or off; when on, they use the main window's style.
            NoteLabelStyle = NoteLabelsCheckBox.IsChecked == true
                ? (_look?.NoteLabelStyle is { } lookStyle && lookStyle != SeeMusicClone.Core.Models.NoteLabelStyle.None
                    ? lookStyle
                    : SeeMusicClone.Core.Models.NoteLabelStyle.Letter)
                : SeeMusicClone.Core.Models.NoteLabelStyle.None,
            // Same look as the main window's exports: hand colours, effects, background, watermark.
            ShowEffects = _look?.ShowEffects ?? true,
            ShowSheetMusicInVideo = _look?.ShowSheetMusicInVideo ?? false,
            Particles = _look?.Particles ?? SeeMusicClone.Core.Rendering.ParticleStyle.Sparks,
            ParticleAmount = _look?.ParticleAmount ?? SeeMusicClone.Core.Rendering.ParticleDensity.Normal,
            ShowLedStrip = _look?.ShowLedStrip ?? false,
            NoteShape = _look?.NoteShape ?? SeeMusicClone.Core.Rendering.NoteBodyShape.Bar,
            Perspective = _look?.Perspective ?? false,
            ShowHands = _look?.ShowHands ?? false,
            ShowFingerNumbers = _look?.ShowFingerNumbers ?? false,
            FitKeyboardToNotes = _look?.FitKeyboardToNotes ?? true,
            ShowChordNames = _look?.ShowChordNames ?? false,
            ShowDifficulty = _look?.ShowDifficulty ?? true,
            BackgroundImagePaths = _look?.BackgroundImagePaths ?? Array.Empty<string>(),
            WatermarkText = _look?.WatermarkText,
            LeftHandColor = _look?.LeftHandColor ?? SeeMusicClone.Core.Rendering.NoteColorPalette.DefaultLeftHandColor,
            RightHandColor = _look?.RightHandColor ?? SeeMusicClone.Core.Rendering.NoteColorPalette.DefaultRightHandColor
        };

        RenderButton.Content = "Cancel";
        LogList.Items.Clear();
        _cts = new CancellationTokenSource();

        var progress = new Progress<BatchRenderProgress>(p =>
        {
            Progress.Value = p.FractionComplete * 100;
            ProgressText.Text = p.Stage != null
                ? $"[{p.FileIndex + 1}/{p.TotalFiles}] {p.FileName}: {p.Stage}..."
                : $"[{p.FileIndex + 1}/{p.TotalFiles}] {p.FileName}{FormatTimeLeft(p.EstimatedSecondsRemaining)}";

            if (p.IsFileComplete)
            {
                var msg = p.ErrorMessage == null
                    ? $"[{p.FileIndex + 1}/{p.TotalFiles}] {p.FileName} — done"
                    : $"[{p.FileIndex + 1}/{p.TotalFiles}] {p.FileName} — ERROR: {p.ErrorMessage}";
                LogList.Items.Add(msg);
            }
        });

        try
        {
            var renderer = new BatchRenderer();
            var inputFolder = InputFolderBox.Text;
            var token = _cts.Token;
            // Frame drawing and audio synthesis are CPU-bound; keep them off the UI thread.
            await Task.Run(() => renderer.RenderFolderAsync(inputFolder, options, progress, token));
            LogList.Items.Add("All files complete.");
        }
        catch (OperationCanceledException)
        {
            LogList.Items.Add("Cancelled.");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Batch render failed:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            RenderButton.Content = "Render All";
            RenderButton.IsEnabled = true;
            ProgressText.Text = string.Empty;
        }
    }

    private static string FormatTimeLeft(double? seconds)
    {
        if (seconds is not { } s)
            return string.Empty;

        var time = TimeSpan.FromSeconds(Math.Ceiling(s));
        return $" — about {(int)time.TotalMinutes}:{time.Seconds:00} left";
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts?.Cancel();
        base.OnClosed(e);
    }
}

/// <summary>The main window's video look, carried into batch renders.</summary>
public sealed record BatchLook(
    bool ShowEffects,
    bool FitKeyboardToNotes,
    bool ShowChordNames,
    bool ShowDifficulty,
    IReadOnlyList<string> BackgroundImagePaths,
    string? WatermarkText,
    (byte R, byte G, byte B) LeftHandColor,
    (byte R, byte G, byte B) RightHandColor,
    SeeMusicClone.Core.Models.NoteLabelStyle NoteLabelStyle = SeeMusicClone.Core.Models.NoteLabelStyle.Letter,
    bool ShowFingerNumbers = false,
    bool ShowSheetMusicInVideo = false,
    SeeMusicClone.Core.Rendering.ParticleStyle Particles = SeeMusicClone.Core.Rendering.ParticleStyle.Sparks,
    SeeMusicClone.Core.Rendering.ParticleDensity ParticleAmount = SeeMusicClone.Core.Rendering.ParticleDensity.Normal,
    bool ShowLedStrip = false,
    SeeMusicClone.Core.Rendering.NoteBodyShape NoteShape = SeeMusicClone.Core.Rendering.NoteBodyShape.Bar,
    bool Perspective = false,
    bool ShowHands = false);
