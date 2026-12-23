using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using Xunit;

namespace ModelViewer.UnitTests;

public class ReflectionImageTest
{
    private static readonly Vector3 s_gray = new(0.5f);

    [Fact]
    public void Prepare_KeepsAnEvenRoomAsItIs()
    {
        var image = ReflectionImage.Prepare(new ReflectionImage.Level(64, 32, [.. Enumerable.Repeat(s_gray, 64 * 32)]));

        image.Levels.Should().HaveCount(ReflectionImage.LevelCount).And.OnlyContain(level => level.Width == 64 && level.Height == 32);
        image.Levels.SelectMany(level => level.Pixels).Should().OnlyContain(pixel => Vector3.Distance(pixel, s_gray) < 0.001f);
        Vector3.Distance(image.Ambient[0], s_gray).Should().BeLessThan(0.001f);
        image.Ambient[1..].Should().OnlyContain(value => value.Length() < 0.01f);
    }

    [Fact]
    public void Prepare_LightsTheSideOfTheLamp()
    {
        // is white above and black under
        var image = ReflectionImage.Prepare(new ReflectionImage.Level(512, 256, [.. Enumerable.Range(0, 512 * 256).Select(i => i < 512 * 128 ? Vector3.One : Vector3.Zero)]));

        (image.Ambient[0].X + image.Ambient[1].X).Should().BeApproximately(1, 0.02f, "a surface that looks up gets all the light");
        (image.Ambient[0].X - image.Ambient[1].X).Should().BeApproximately(0, 0.02f);
        image.Levels[4].Pixels[0].X.Should().BeGreaterThan(0.9f);
        image.Levels[4].Pixels[^1].X.Should().BeLessThan(0.1f);
    }

    [Fact]
    public void Load_TurnsTheWindowsToTheLamp()
    {
        var image = ReflectionImage.Load(ReflectionMap.ReadPhoto(), ModelRenderer.KeyLamp);

        Vector3 light = new(Sum(image.Ambient[3]), 0, Sum(image.Ambient[2]));
        var lamp = ModelRenderer.KeyLamp with { Y = 0 };
        Vector3.Dot(Vector3.Normalize(light), Vector3.Normalize(lamp)).Should().BeGreaterThan(0.8f);
        (Sum(image.Ambient[0]) / 3).Should().BeApproximately(0.42f, 0.05f);

        static float Sum(Vector3 value) => value.X + value.Y + value.Z;
    }
}
