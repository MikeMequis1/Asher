using Asher.Services.Implementations;

namespace Asher.Services.Tests;

public sealed class MusicAssetInspectorTests
{
    public static TheoryData<string, int, int, string> SupportedFixtures => new()
    {
        { "tone.mp3", 8000, 1, "MP3" },
        { "tone.m4a", 44100, 2, "AAC (M4A)" },
        { "tone.aac", 44100, 1, "AAC (ADTS)" },
        { "tone-float.wav", 48000, 2, "float32" },
        { "tone-24.wav", 44100, 1, "PCM24" },
        { "tone-adpcm.wav", 22050, 2, "MS ADPCM" },
        { "tone-ima.wav", 22050, 1, "IMA ADPCM" },
        { "tone-alaw.wav", 8000, 1, "A-law" },
        { "tone-mulaw.wav", 8000, 1, "mu-law" },
        { "tone-u8.wav", 44100, 2, "PCM8" }
    };

    [Theory]
    [MemberData(nameof(SupportedFixtures))]
    public void InspectsSupportedLowCostFormats(string fileName, int rate, int channels, string formatMarker)
    {
        var info = MusicAssetInspector.Inspect(FixturePath(fileName));

        Assert.True(info.Success, info.Error);
        Assert.Equal(rate, info.SampleRate);
        Assert.Equal(channels, info.Channels);
        Assert.Contains(formatMarker, info.Format);
        Assert.True(info.DurationSeconds > 0, "duration must be positive");
    }

    [Fact]
    public void RejectsUnsupportedFormatsAndCorruptFiles()
    {
        var flac = MusicAssetInspector.Inspect(FixturePath("unsupported.flac"));
        Assert.False(flac.Success);
        Assert.Contains("Unsupported audio format", flac.Error);

        using var temp = new TempDirectory();
        string badMp3 = temp.WriteFile("bad.mp3", "not an mp3");
        var bad = MusicAssetInspector.Inspect(badMp3);
        Assert.False(bad.Success);
    }

    private static string FixturePath(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        Assert.True(File.Exists(path), "missing fixture: " + path);
        return path;
    }
}
