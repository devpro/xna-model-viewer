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
    [InlineData("lost.png")]
    [InlineData("skin.xcf")]
    public void Find_ReturnsNothing_WithoutAReadableImage(string texturePath)
    {
        _folder.Write("skin.xcf");

        TextureFinder.Find(_folder.Path, texturePath).Should().BeNull();
    }
}
