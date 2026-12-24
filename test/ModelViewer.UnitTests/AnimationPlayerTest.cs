using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class AnimationPlayerTest
{
    private static readonly AnimationClip s_fall = new(
        "fall", 2, [new AnimationChannel(0, [new(0, Vector3.Zero), new(1, Vector3.Zero), new(2, Vector3.Down)], [new(0, Quaternion.Identity)], [])]);

    [Fact]
    public void Apply_ShowsTheLastPose_AtTheEnd()
    {
        var pose = new Matrix[1];

        s_fall.Apply(2, pose);
        pose[0].Translation.Should().Be(Vector3.Down);

        s_fall.Apply(2.5f, pose);
        pose[0].Translation.Should().Be(Vector3.Zero, "it starts again after the end");
    }

    [Fact]
    public void KeyTimes_ListsEachTimeOnce()
    {
        s_fall.KeyTimes.Should().Equal(0, 1, 2);
    }

    [Fact]
    public void Advance_FollowsTheSpeed_AndLoops()
    {
        var player = CreatePlayer();
        player.Advance(1);
        player.Time.Should().Be(0, "nothing moves before it is asked for");

        player.IsPaused = false;
        player.Advance(1.5f);
        player.Time.Should().Be(1.5f);
        player.Advance(1);
        player.Time.Should().Be(0.5f);

        player.Speed = 0.5f;
        player.Advance(1);
        player.Time.Should().Be(1, "the speed is one half");

        player.IsPaused = true;
        player.Advance(1);
        player.Time.Should().Be(1);
    }

    [Fact]
    public void ChangeSpeed_StopsAtBothEnds()
    {
        var player = CreatePlayer();
        player.Speed.Should().Be(1);

        player.ChangeSpeed(-1);
        player.Speed.Should().Be(0.75f);
        player.ChangeSpeed(-10);
        player.Speed.Should().Be(0.1f);
        player.ChangeSpeed(10);
        player.Speed.Should().Be(4);

        player.Speed = 3;
        player.Speed.Should().Be(1, "a value that is not in the list gives the normal speed");
    }

    [Fact]
    public void FindSpeedChange_KnowsTheTwoButtons()
    {
        // goes from the right to the left of the bar: the button to speed up, the speed, the button to slow down, the time
        TimeBar.FindSpeedChange(800 - 20, 800).Should().Be(1);
        TimeBar.FindSpeedChange(800 - 70, 800).Should().Be(0);
        TimeBar.IsOverSpeed(800 - 70, 800).Should().BeTrue();
        Enumerable.Range(600, 200).Select(x => TimeBar.FindSpeedChange(x, 800)).Should().Contain(-1);
        TimeBar.IsOverSpeed(400, 800).Should().BeFalse();
    }

    [Fact]
    public void Step_Pauses_AndGoesRoundAfterTheLastPose()
    {
        var player = CreatePlayer();
        player.IsPaused = false;

        player.Step(1);
        player.IsPaused.Should().BeTrue();
        player.Time.Should().BeApproximately(1 / 30f, 0.0001f);

        player.Seek(0.999f);
        player.Step(1);
        player.Time.Should().Be(2);
        player.Step(1);
        player.Time.Should().Be(0);
        player.Step(-1);
        player.Time.Should().Be(2);
    }

    [Fact]
    public void Player_AcceptsAModelWithoutAnimation()
    {
        var player = new AnimationPlayer();
        player.Play(null);

        player.Advance(1);
        player.Seek(0.5f);
        player.Step(1);

        player.Time.Should().Be(0);
    }

    [Fact]
    public void FindPosition_StaysInTheAnimation()
    {
        var player = CreatePlayer();

        TimeBar.FindPosition(-50, 800, player).Should().Be(0);
        TimeBar.FindPosition(200, 800, player).Should().BeInRange(0.1f, 0.9f);
        TimeBar.FindPosition(900, 800, player).Should().Be(1);
        TimeBar.IsOverButton(20).Should().BeTrue();
        TimeBar.IsOverButton(60).Should().BeFalse();
    }

    private static AnimationPlayer CreatePlayer()
    {
        var player = new AnimationPlayer();
        player.Play(s_fall);
        return player;
    }
}
