using System.Diagnostics;
using System.Text;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Runs Audiveris (open-source optical music recognition, installed separately) on a picture or
/// PDF of sheet music and returns the MusicXML it writes. Audiveris is AGPL, so it is only ever
/// started as a separate program, never bundled or linked.
/// </summary>
public static class AudiverisRunner
{
    public static readonly IReadOnlyList<string> InputExtensions = new[]
    {
        ".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp", ".pdf"
    };

    public static bool IsSheetMusicImage(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return InputExtensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The configured path if it exists, otherwise the usual install locations and PATH.
    /// Null when Audiveris cannot be found.
    /// </summary>
    public static string? FindExecutable(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            return configuredPath;

        var candidates = new List<string>();
        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
                 })
        {
            if (string.IsNullOrWhiteSpace(folder))
                continue;
            candidates.Add(Path.Combine(folder, "Audiveris", "Audiveris.exe"));
            candidates.Add(Path.Combine(folder, "Audiveris", "bin", "Audiveris.bat"));
        }

        var pathFolders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var folder in pathFolders)
        {
            candidates.Add(Path.Combine(folder.Trim(), "Audiveris.exe"));
            candidates.Add(Path.Combine(folder.Trim(), "Audiveris.bat"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputFolder) =>
        new[] { "-batch", "-export", "-output", outputFolder, "--", inputPath };

    /// <summary>
    /// Recognizes <paramref name="inputPath"/> into <paramref name="outputFolder"/> and returns the
    /// MusicXML files produced, in movement order. Takes roughly tens of seconds per page.
    /// </summary>
    public static async Task<IReadOnlyList<string>> RecognizeAsync(
        string inputPath,
        string audiverisPath,
        string outputFolder,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(audiverisPath);
        Directory.CreateDirectory(outputFolder);

        var psi = new ProcessStartInfo
        {
            FileName = audiverisPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = outputFolder
        };
        foreach (var arg in BuildArguments(inputPath, outputFolder))
            psi.ArgumentList.Add(arg);

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start Audiveris.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException($"Could not start Audiveris at {audiverisPath}.", ex);
        }

        var log = new StringBuilder();
        using (process)
        {
            process.OutputDataReceived += (_, e) => Append(log, e.Data);
            process.ErrorDataReceived += (_, e) => Append(log, e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw;
            }
        }

        var scores = FindScores(outputFolder);
        if (scores.Count == 0)
        {
            string detail;
            lock (log)
                detail = LastLines(log.ToString(), 3);
            throw new InvalidOperationException(
                "Audiveris did not recognize any music in this file. Use a clear, straight, high-resolution " +
                "scan (300 DPI or more) of printed sheet music." +
                (detail.Length > 0 ? $"\n\nAudiveris said:\n{detail}" : string.Empty));
        }

        return scores;
    }

    /// <summary>MusicXML files under <paramref name="folder"/>, movements in order (book.mvt1, book.mvt2...).</summary>
    public static IReadOnlyList<string> FindScores(string folder)
    {
        if (!Directory.Exists(folder))
            return Array.Empty<string>();

        return Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".mxl", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase))
            // Length first so book.mvt2 sorts before book.mvt10.
            .OrderBy(f => f.Length)
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void Append(StringBuilder log, string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;
        lock (log)
            log.AppendLine(line);
    }

    private static string LastLines(string text, int count) =>
        string.Join("\n", text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .TakeLast(count));
}
