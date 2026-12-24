using AwesomeAssertions;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class ViewerSettingsTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Load_ReadsWhatSaveWrote()
    {
        var path = Path.Combine(_folder.Path, "new", "settings.json");
        var settings = new ViewerSettings { Light = "Night", Speed = 0.25f, HasParts = true, HasHelp = false };

        settings.Save(path);

        ViewerSettings.Load(path).Should().Be(settings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ \"Speed\": \"fast\" }")]
    public void Load_TakesTheDefaultValues_WhenTheFileIsDamaged(string content)
    {
        ViewerSettings.Load(_folder.Write("settings.json", content)).Should().Be(new ViewerSettings());
    }

    [Fact]
    public void Load_TakesTheDefaultValues_WithoutAFile()
    {
        ViewerSettings.Load(Path.Combine(_folder.Path, "nothing.json")).Should().Be(new ViewerSettings());
    }
}
