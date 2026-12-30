using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class PalaceWorldTest
{
    [Fact]
    public void GatherLamps_adds_up_the_candles_that_are_close()
    {
        var lamps = PalaceWorld.GatherLamps([new Vector3(1, 1, 1), new Vector3(2, 1, 1), new Vector3(20, 1, 1)]);

        lamps.Select(lamp => lamp.Place).Should().Equal(new Vector3(1.5f, 1, 1), new Vector3(20, 1, 1));
        lamps[0].Color.X.Should().BeApproximately(lamps[1].Color.X * 2, 0.0001f);
    }

    [Fact]
    public void CreateLamp_stands_in_the_middle_of_the_bulb()
    {
        var bulb = new ModelPart(
            "bulb", 1, [CreateVertex(new Vector3(0, 0, 0)), CreateVertex(new Vector3(2, 0, 0)), CreateVertex(new Vector3(2, 2, 0))], [0, 1, 2], new ModelMaterial("light_bulb"), [], []);
        var model = new ModelScene("lamps", [new ModelNode("root", -1, Matrix.CreateTranslation(10, 0, 0)), new ModelNode("lamp", 0, Matrix.CreateScale(2))], [bulb], [], []);

        PalaceWorld.CreateLamp(model, bulb).Place.Should().Be(new Vector3(12, 2, 0));
    }

    private static ModelVertex CreateVertex(Vector3 position)
    {
        return new ModelVertex(position, Vector3.Up, Color.White, Vector2.Zero);
    }
}
