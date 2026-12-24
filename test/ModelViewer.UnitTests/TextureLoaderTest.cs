using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class TextureLoaderTest
{
    [Fact]
    public void IsCutout_IsTrue_ForAShapeWithASoftEdge()
    {
        TextureLoader.IsCutout(CreateAlpha(i => i < 40 ? 0 : i < 45 ? 128 : 255)).Should().BeTrue();
        TextureLoader.IsCutout(CreateAlpha(i => i < 60 ? 0 : i < 72 ? 128 : 255)).Should().BeTrue("the leaves of a palm have a wide edge");
        TextureLoader.IsCutout(CreateAlpha(i => i < 92 ? 0 : 255)).Should().BeTrue("the wake of a ship is thin");
    }

    [Fact]
    public void IsCutout_IsFalse_ForAnotherUseOfTheAlpha()
    {
        TextureLoader.IsCutout(CreateAlpha(_ => 255)).Should().BeFalse("nothing is cut");
        TextureLoader.IsCutout(CreateAlpha(_ => 0)).Should().BeFalse("the whole image would vanish");
        TextureLoader.IsCutout(CreateAlpha(i => i < 93 ? 0 : 255)).Should().BeFalse("the paint of a car can be marked in the alpha");
        TextureLoader.IsCutout(CreateAlpha(i => i * 255 / 99)).Should().BeFalse("a gloss takes every value");
        TextureLoader.IsCutout([]).Should().BeFalse();
    }

    [Fact]
    public void Decode_TurnsAGlossIntoARoughness()
    {
        Color[] colors = [new(10, 20, 30, 255), new(10, 20, 30, 0), new(10, 20, 30, 100)];

        var image = TextureLoader.Decode(new ModelImage("gloss", [], colors, 3, 1) { Gloss = 0.5f });

        // is read from the green
        new[] { 1, 5, 9 }.Select(place => image.Pixels[place]).Should().Equal(128, 255, 205);
    }

    [Fact]
    public void Decode_ReadsAWebpImage()
    {
        // is an orange square of 2 x 2 pixels, half clear
        var file = Convert.FromHexString("524946461C000000574542505650384C100000002F014000100750C0FE47FF0211D1FF00");

        var image = TextureLoader.Decode(new ModelImage("color.webp", file));

        (image.Width, image.Height).Should().Be((2, 2));
        image.Pixels.Should().Equal(Enumerable.Repeat(new byte[] { 255, 128, 0, 128 }, 4).SelectMany(pixel => pixel), (a, b) => Math.Abs(a - b) <= 1);
        var cut = () => TextureLoader.Decode(new ModelImage("color.webp", file[..20]));
        cut.Should().Throw<InvalidDataException>();
    }

    private static byte[] CreateAlpha(Func<int, int> getAlpha)
    {
        return [.. Enumerable.Range(0, 100).SelectMany(i => new byte[] { 10, 20, 30, (byte)getAlpha(i) })];
    }
}
