using System.Text;
using AwesomeAssertions;
using Microsoft.Xna.Framework;
using Showroom.Loading;
using Xunit;

namespace Showroom.UnitTests;

public class SkyImageTest
{
    [Fact]
    public void A_direction_finds_its_place_and_comes_back()
    {
        var random = new Random(3);
        for (var i = 0; i < 500; i++)
        {
            var direction = Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f));

            var back = SkyImage.Unfold(SkyImage.GetPlace(direction));

            Vector3.Distance(back, direction).Should().BeLessThan(0.01f);
        }
    }

    [Fact]
    public void A_pfm_image_starts_with_its_bottom_row()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("PF\n2 2\n-1.0\n"));
        for (var i = 0; i < 12; i++)
        {
            writer.Write((float)i);
        }

        var (pixels, width, height) = SkyImage.ReadPfm(stream.ToArray());

        (width, height).Should().Be((2, 2));
        pixels[0].Should().Be(new Vector3(6, 7, 8));
        pixels[2].Should().Be(new Vector3(0, 1, 2));
        var act = () => SkyImage.ReadPfm(stream.ToArray()[..^4]);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void An_exr_image_gives_the_colors_of_its_channels()
    {
        var data = MakeExr();

        var (pixels, width, height) = ExrReader.Read(data);

        (width, height).Should().Be((2, 1));
        pixels.Should().Equal(new Vector3(5, 3, 1), new Vector3(6, 4, 2));
        var act = () => ExrReader.Read(data[..^6]);
        act.Should().Throw<InvalidDataException>();
    }

    // writes two pixels without packing, with the channels in the order of the alphabet
    private static byte[] MakeExr()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(20000630);
        writer.Write(2);
        Write("channels", "chlist", 3 * 18 + 1);
        foreach (var name in "BGR")
        {
            writer.Write([(byte)name, 0]);
            writer.Write(1);
            writer.Write(0);
            writer.Write(1);
            writer.Write(1);
        }

        writer.Write((byte)0);
        Write("compression", "compression", 1);
        writer.Write((byte)0);
        Write("dataWindow", "box2i", 16);
        foreach (var side in new[] { 0, 0, 1, 0 })
        {
            writer.Write(side);
        }

        writer.Write((byte)0);
        writer.Write(stream.Position + 8);
        writer.Write(0);
        writer.Write(12);
        for (var i = 1; i <= 6; i++)
        {
            writer.Write((Half)i);
        }

        return stream.ToArray();

        void Write(string name, string type, int size)
        {
            writer.Write(Encoding.ASCII.GetBytes($"{name}\0{type}\0"));
            writer.Write(size);
        }
    }
}
