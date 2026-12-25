using AwesomeAssertions;
using ModelViewer.Loading;
using Xunit;

namespace ModelViewer.UnitTests;

public sealed class TextureFinderTest : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Theory]
    [InlineData(@".\skin.tga", "skin.tga")]
    [InlineData(@"textures\skin.tga", "textures/skin.tga")]
    [InlineData(@"C:\Users\artist\work\skin.tga", "textures/skin.tga")]
    [InlineData(@"\\server\share\skin.tga", "textures/skin.tga")]
    [InlineData("SKIN.TGA", "skin.tga")]
    [InlineData("skin.psd", "skin.png")]
    [InlineData("skin.dds", "skin.png")]
    [InlineData("skin.webp", "skin.webp")]
    public void Find_ReadsThePathsOfOldFiles(string texturePath, string file)
    {
        var expected = Path.GetFullPath(_folder.Write(file));

        TextureFinder.Find(_folder.Path, texturePath).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void Find_NeverFollowsAnAbsolutePath()
    {
        using var other = new TemporaryFolder();
        var outside = other.Write("skin.png");

        TextureFinder.Find(_folder.Path, outside).Should().BeNull();
    }

    [Theory]
    [InlineData("textures/hero.tga")]
    [InlineData("textures/people/hero.tga")]
    [InlineData("models/textures/hero.tga")]
    [InlineData("models/materials/textures/hero.tga")]
    public void Find_LooksInTheTexturesOfTheGame(string file)
    {
        var expected = Path.GetFullPath(_folder.Write(file));
        var model = _folder.Write("models/player/hero.iqm");

        TextureFinder.Find(Path.GetDirectoryName(model)!, "hero").Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void Find_PrefersTheImageNextToTheModel()
    {
        _folder.Write("textures/hero.tga");
        var model = _folder.Write("models/player/hero.iqm");
        var expected = Path.GetFullPath(_folder.Write("models/player/hero.png"));

        TextureFinder.Find(Path.GetDirectoryName(model)!, "hero.tga").Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void Find_LeavesTheOtherFoldersOfTheParentsAlone()
    {
        _folder.Write("pictures/hero.tga");
        _folder.Write("hero.tga");
        var model = _folder.Write("models/player/hero.iqm");

        TextureFinder.Find(Path.GetDirectoryName(model)!, "hero").Should().BeNull();
    }

    [Theory]
    [InlineData("lost.png")]
    [InlineData("skin.xcf")]
    public void Find_ReturnsNothing_WithoutAReadableImage(string texturePath)
    {
        _folder.Write("skin.xcf");

        TextureFinder.Find(_folder.Path, texturePath).Should().BeNull();
    }
}
