using System.Text.Json;

namespace SeeMusicClone.Core.Presets;

/// <summary>
/// Reads and writes the saved look presets: one JSON list file (<see cref="FileName"/>) in the
/// app's settings folder. Names are compared without regard to case, so saving under an existing
/// name replaces that preset in place.
/// </summary>
public static class LookPresetStore
{
    public const string FileName = "look-presets.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>The display name without surrounding spaces, or null when nothing is left.</summary>
    public static string? NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// The saved presets, in file order. A missing or unreadable file is an empty list; entries
    /// without a name are left out.
    /// </summary>
    public static IReadOnlyList<LookPreset> LoadFromFile(string path)
    {
        try
        {
            if (!File.Exists(path))
                return Array.Empty<LookPreset>();

            var presets = JsonSerializer.Deserialize<List<LookPreset?>>(File.ReadAllText(path), JsonOptions);
            return (presets ?? new List<LookPreset?>())
                .Where(p => p != null && NormalizeName(p.Name) != null)
                .Select(p => p!)
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Array.Empty<LookPreset>();
        }
    }

    /// <summary>Writes the presets; returns false when the file could not be written.</summary>
    public static bool SaveToFile(string path, IReadOnlyList<LookPreset> presets)
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(presets, JsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Adds the preset, or replaces the preset with the same name (any case) where it stands
    /// so the list keeps its order. Returns a new list.
    /// </summary>
    public static IReadOnlyList<LookPreset> Upsert(IReadOnlyList<LookPreset> presets, LookPreset preset)
    {
        ArgumentNullException.ThrowIfNull(presets);
        ArgumentNullException.ThrowIfNull(preset);

        var name = NormalizeName(preset.Name) ?? throw new ArgumentException("A preset needs a name.", nameof(preset));
        var stored = preset.Clone();
        stored.Name = name;

        var result = presets.ToList();
        int index = result.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
            result[index] = stored;
        else
            result.Add(stored);
        return result;
    }

    /// <summary>Removes the preset with this name (any case). Returns a new list; an unknown name leaves it unchanged.</summary>
    public static IReadOnlyList<LookPreset> Remove(IReadOnlyList<LookPreset> presets, string? name)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var wanted = NormalizeName(name);
        if (wanted == null)
            return presets.ToList();

        return presets.Where(p => !string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>Finds a preset by name (any case), or null.</summary>
    public static LookPreset? Find(IReadOnlyList<LookPreset> presets, string? name)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var wanted = NormalizeName(name);
        return wanted == null
            ? null
            : presets.FirstOrDefault(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase));
    }
}
