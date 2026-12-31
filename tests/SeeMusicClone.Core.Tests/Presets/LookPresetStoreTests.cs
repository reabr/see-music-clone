using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Presets;

namespace SeeMusicClone.Core.Tests.Presets;

public sealed class LookPresetStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "see-music-preset-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, LookPresetStore.FileName);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup of a temp folder.
        }
    }

    [Fact]
    public void NewPreset_HasTheDefaultLook()
    {
        var preset = new LookPreset();

        Assert.Equal(NoteLabelStyle.Letter.ToString(), preset.NoteLabelStyle);
        Assert.Equal("#4FC3F7", LookPreset.DefaultLeftHandColorHex);
        Assert.Equal("#FF8A65", LookPreset.DefaultRightHandColorHex);
        Assert.Equal(LookPreset.DefaultLeftHandColorHex, preset.LeftHandColor);
        Assert.Equal(LookPreset.DefaultRightHandColorHex, preset.RightHandColor);
        Assert.True(preset.ShowEffects);
        Assert.Equal("Sparks", preset.Particles);
        Assert.Equal("Normal", preset.ParticleAmount);
        Assert.False(preset.ShowLedStrip);
        Assert.Equal("Bar", preset.NoteShape);
        Assert.False(preset.Perspective);
        Assert.False(preset.ShowHands);
        Assert.True(preset.FitKeyboardToSong);
        Assert.True(preset.ShowDifficulty);
        Assert.False(preset.ShowFingerNumbers);
        Assert.False(preset.ShowSheetMusic);
        Assert.False(preset.ShowSheetMusicInVideo);
        Assert.False(preset.ShowChordNames);
        Assert.Empty(preset.BackgroundImagePaths);
        Assert.Null(preset.WatermarkText);
    }

    [Fact]
    public void Upsert_NewName_AppendsThePreset()
    {
        var presets = new[] { new LookPreset { Name = "Neon" } };

        var result = LookPresetStore.Upsert(presets, new LookPreset { Name = "Jazz" });

        Assert.Equal(new[] { "Neon", "Jazz" }, result.Select(p => p.Name));
    }

    [Fact]
    public void Upsert_SameName_ReplacesInPlaceIgnoringCase()
    {
        var presets = new[]
        {
            new LookPreset { Name = "Neon", ShowEffects = true },
            new LookPreset { Name = "Classic", ShowEffects = true }
        };

        var result = LookPresetStore.Upsert(presets, new LookPreset { Name = "  neon ", ShowEffects = false, ShowChordNames = true });

        Assert.Equal(new[] { "neon", "Classic" }, result.Select(p => p.Name));
        Assert.False(result[0].ShowEffects);
        Assert.True(result[0].ShowChordNames);
        Assert.True(result[1].ShowEffects); // untouched
    }

    [Fact]
    public void Upsert_StoresACopy_SoLaterEditsDoNotLeakIn()
    {
        var preset = new LookPreset { Name = "Live", BackgroundImagePaths = new List<string> { "a.png" } };
        var result = LookPresetStore.Upsert(Array.Empty<LookPreset>(), preset);

        preset.BackgroundImagePaths.Add("b.png");
        preset.ShowEffects = false;

        Assert.Equal(new[] { "a.png" }, result[0].BackgroundImagePaths);
        Assert.True(result[0].ShowEffects);
    }

    [Fact]
    public void Upsert_WithoutAName_Throws()
    {
        Assert.Throws<ArgumentException>(() => LookPresetStore.Upsert(Array.Empty<LookPreset>(), new LookPreset { Name = "   " }));
    }

    [Fact]
    public void Remove_DeletesByNameIgnoringCase()
    {
        var presets = new[] { new LookPreset { Name = "Neon" }, new LookPreset { Name = "Classic" } };

        Assert.Equal(new[] { "Classic" }, LookPresetStore.Remove(presets, "NEON").Select(p => p.Name));
        Assert.Equal(2, LookPresetStore.Remove(presets, "Unknown").Count);
        Assert.Equal(2, LookPresetStore.Remove(presets, null).Count);
        Assert.Equal(2, presets.Length); // the input list is not modified
    }

    [Fact]
    public void Find_MatchesIgnoringCaseAndWhitespace()
    {
        var presets = new[] { new LookPreset { Name = "Neon" }, new LookPreset { Name = "Classic" } };

        Assert.Equal("Classic", LookPresetStore.Find(presets, " classic ")?.Name);
        Assert.Null(LookPresetStore.Find(presets, "missing"));
        Assert.Null(LookPresetStore.Find(presets, "  "));
    }

    [Fact]
    public void SaveToFile_ThenLoadFromFile_RoundTripsEveryField()
    {
        var preset = new LookPreset
        {
            Name = "Night drive",
            LeftHandColor = "#112233",
            RightHandColor = "#AABBCC",
            NoteLabelStyle = "Solfege",
            ShowFingerNumbers = true,
            ShowSheetMusic = true,
            ShowSheetMusicInVideo = true,
            ShowEffects = false,
            Particles = "Rays",
            ParticleAmount = "Dense",
            ShowLedStrip = true,
            NoteShape = "Crystal",
            Perspective = true,
            ShowHands = true,
            FitKeyboardToSong = false,
            ShowChordNames = true,
            ShowDifficulty = false,
            BackgroundImagePaths = new List<string> { @"C:\pics\one.png", @"C:\pics\two.png" },
            WatermarkText = "@pianist"
        };

        Assert.True(LookPresetStore.SaveToFile(FilePath, new[] { preset }));
        var loaded = LookPresetStore.LoadFromFile(FilePath);

        var back = Assert.Single(loaded);
        Assert.Equal(preset.Name, back.Name);
        Assert.Equal(preset.LeftHandColor, back.LeftHandColor);
        Assert.Equal(preset.RightHandColor, back.RightHandColor);
        Assert.Equal(preset.NoteLabelStyle, back.NoteLabelStyle);
        Assert.Equal(preset.ShowFingerNumbers, back.ShowFingerNumbers);
        Assert.Equal(preset.ShowSheetMusic, back.ShowSheetMusic);
        Assert.Equal(preset.ShowSheetMusicInVideo, back.ShowSheetMusicInVideo);
        Assert.Equal(preset.ShowEffects, back.ShowEffects);
        Assert.Equal(preset.Particles, back.Particles);
        Assert.Equal(preset.ParticleAmount, back.ParticleAmount);
        Assert.Equal(preset.ShowLedStrip, back.ShowLedStrip);
        Assert.Equal(preset.NoteShape, back.NoteShape);
        Assert.Equal(preset.Perspective, back.Perspective);
        Assert.Equal(preset.ShowHands, back.ShowHands);
        Assert.Equal(preset.FitKeyboardToSong, back.FitKeyboardToSong);
        Assert.Equal(preset.ShowChordNames, back.ShowChordNames);
        Assert.Equal(preset.ShowDifficulty, back.ShowDifficulty);
        Assert.Equal(preset.BackgroundImagePaths, back.BackgroundImagePaths);
        Assert.Equal(preset.WatermarkText, back.WatermarkText);
    }

    [Fact]
    public void SaveToFile_CreatesTheFolder()
    {
        Assert.False(Directory.Exists(_folder));

        Assert.True(LookPresetStore.SaveToFile(FilePath, new[] { new LookPreset { Name = "First" } }));

        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void LoadFromFile_MissingFile_IsEmpty()
    {
        Assert.Empty(LookPresetStore.LoadFromFile(FilePath));
    }

    [Fact]
    public void LoadFromFile_UnreadableJson_IsEmptyAndDoesNotThrow()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ this is not json");

        Assert.Empty(LookPresetStore.LoadFromFile(FilePath));
    }

    [Fact]
    public void LoadFromFile_SkipsEntriesWithoutAName()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "[{\"Name\":\"Kept\"},{\"Name\":\"   \"},{\"ShowEffects\":false},null]");

        var loaded = LookPresetStore.LoadFromFile(FilePath);

        Assert.Equal("Kept", Assert.Single(loaded).Name);
    }

    [Fact]
    public void LoadFromFile_IgnoresUnknownPropertiesAndCase()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "[{\"name\":\"lower\",\"showeffects\":false,\"futureSetting\":42}]");

        var loaded = Assert.Single(LookPresetStore.LoadFromFile(FilePath));

        Assert.Equal("lower", loaded.Name);
        Assert.False(loaded.ShowEffects);
    }

    [Fact]
    public void Clone_DeepCopiesTheBackgroundList()
    {
        var preset = new LookPreset { Name = "A", BackgroundImagePaths = new List<string> { "one.png" } };

        var copy = preset.Clone();
        copy.BackgroundImagePaths.Add("two.png");
        copy.Name = "B";

        Assert.Equal(new[] { "one.png" }, preset.BackgroundImagePaths);
        Assert.Equal("A", preset.Name);
    }
}
