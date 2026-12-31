using AwesomeAssertions;
using Showroom.Worlds;
using Xunit;

namespace Showroom.UnitTests;

public class PersiaWorldTest
{
    [Theory]
    [InlineData(20, 0)]
    [InlineData(4, 0)]
    [InlineData(3.9f, 0.25f)]
    [InlineData(-8, 4)]
    [InlineData(-20, 8)]
    [InlineData(-60, 8)]
    public void GetStair_climbs_from_the_town_to_the_terrace(float z, float height)
    {
        PersiaWorld.GetStair(z).Should().BeApproximately(height, 0.001f);
    }
}
