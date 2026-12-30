using AwesomeAssertions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Showroom.UnitTests;

public class ShowroomOptionsTest
{
    [Fact]
    public void Parse_reads_every_option()
    {
        var options = ShowroomOptions.Parse(["--hall", "3", "--shot", "2", "--size", "1920x1200", "--quality", "Ultra", "--press", "h,Escape", "--hide", "--screenshot", "a.png"]);

        options.Hall.Should().Be(3);
        options.Shot.Should().Be(2);
        options.Size.Should().Be(new Point(1920, 1200));
        options.Quality.Should().Be("Ultra");
        options.Press.Should().Equal(Keys.H, Keys.Escape);
        options.IsHidden.Should().BeTrue();
        options.IsScripted.Should().BeTrue();
    }

    [Fact]
    public void Parse_reads_several_poses()
    {
        var options = ShowroomOptions.Parse(["--pose", "1,2,3,4,5,6.5;0,0,0,0,0,-1"]);

        options.Poses.Should().HaveCount(2);
        options.Poses[0].From.Should().Be(new Vector3(1, 2, 3));
        options.Poses[0].ToTarget.Should().Be(new Vector3(4, 5, 6.5f));
    }

    [Theory]
    [InlineData("--unknown", "1")]
    [InlineData("--pose", "1,2")]
    [InlineData("--size", "1920")]
    public void Parse_refuses_a_wrong_option(string name, string value)
    {
        var parse = () => ShowroomOptions.Parse([name, value]);

        parse.Should().Throw<ArgumentException>();
    }
}
