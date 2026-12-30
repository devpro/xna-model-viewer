using AwesomeAssertions;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class CourtyardWorldTest
{
    [Fact]
    public void ReadBumps_keeps_the_directions_and_leaves_the_heights()
    {
        string[] lines = ["# comment", "", "newmtl wall", "Kd 1 1 1", @"map_Bump textures\N_wall.png", "newmtl pot", @"map_Bump textures\pot_bump.png", "newmtl floor", "map_Kd floor.png"];

        CourtyardWorld.ReadBumps(lines).Should().Equal(new Dictionary<string, string> { ["wall"] = "textures/N_wall.png" });
    }
}
