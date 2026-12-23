using AwesomeAssertions;
using ModelViewer.Drawing;
using Xunit;

namespace ModelViewer.UnitTests;

public class TextureLoaderTest
{
    [Fact]
    public void IsCutout_IsTrue_ForAShapeWithASoftEdge()
    {
        TextureLoader.IsCutout(CreateAlpha(i => i < 40 ? 0 : i < 45 ? 128 : 255)).Should().BeTrue();
    }

    [Fact]
    public void IsCutout_IsFalse_ForAnotherUseOfTheAlpha()
    {
        TextureLoader.IsCutout(CreateAlpha(_ => 255)).Should().BeFalse("nothing is cut");
        TextureLoader.IsCutout(CreateAlpha(_ => 0)).Should().BeFalse("the whole image would vanish");
        TextureLoader.IsCutout(CreateAlpha(i => i * 255 / 99)).Should().BeFalse("a gloss takes every value");
        TextureLoader.IsCutout([]).Should().BeFalse();
    }

    private static byte[] CreateAlpha(Func<int, int> getAlpha)
    {
        return [.. Enumerable.Range(0, 100).SelectMany(i => new byte[] { 10, 20, 30, (byte)getAlpha(i) })];
    }
}
