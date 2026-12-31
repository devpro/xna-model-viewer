using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class CloisterWorldTest
{
    [Theory]
    [InlineData(1, 100, 40)]
    [InlineData(0.5f, 150, 120)]
    [InlineData(0, 200, 200)]
    public void Fade_takes_the_color_out_and_keeps_the_brightest_channel(float saturation, int green, int blue)
    {
        var image = new ModelImage("wall", [], [new Color(200, 100, 40, 90)], 1, 1);

        CloisterWorld.Fade(image, saturation).Pixels.Should().Equal(new Color(200, green, blue, 90));
    }
}
