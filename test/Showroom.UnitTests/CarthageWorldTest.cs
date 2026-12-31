using AwesomeAssertions;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class CarthageWorldTest
{
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(60, 0, true)]
    [InlineData(0, -60, false)]
    [InlineData(0, 120, true)]
    [InlineData(40, 120, false)]
    [InlineData(100, -20, false)]
    public void IsWater_ShouldLeaveTheIslandTheRoadAndTheQuayDry(float x, float z, bool expected)
    {
        CarthageWorld.IsWater(x, z).Should().Be(expected);
    }
}
