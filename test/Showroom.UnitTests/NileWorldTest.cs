using AwesomeAssertions;
using Microsoft.Xna.Framework;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class NileWorldTest
{
    [Fact]
    public void GetPath_walks_forward_without_a_jump()
    {
        const float step = 0.05f;
        for (var walked = 0f; walked < 120; walked += step)
        {
            var place = NileWorld.GetPath(walked, 20, 3);
            var move = NileWorld.GetPath(walked + step, 20, 3).Translation - place.Translation;

            move.Length().Should().BeApproximately(step, 0.005f, "the step at {0} is as long as the others", walked);
            // looks along the last axis, as the people of the game do
            Vector3.Dot(Vector3.Normalize(move), Vector3.TransformNormal(Vector3.UnitZ, place)).Should().BeGreaterThan(0.97f, "the walker at {0} looks ahead", walked);
        }
    }
}
