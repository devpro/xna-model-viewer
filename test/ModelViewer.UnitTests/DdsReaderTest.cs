using System.Buffers.Binary;
using System.Text;
using AwesomeAssertions;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Xunit;

namespace ModelViewer.UnitTests;

public class DdsReaderTest
{
    // is a block with red then blue, where the first four pixels take each of the four colors
    private static readonly byte[] s_block = [0x00, 0xF8, 0x1F, 0x00, 0b11_10_01_00, 0, 0, 0];

    [Fact]
    public void Read_MixesTheColorsOfABlock()
    {
        var (pixels, width, height) = DdsReader.Read(Create("DXT1", 4, 4, s_block));

        (width, height).Should().Be((4, 4));
        pixels[..16].Should().Equal(255, 0, 0, 255, 0, 0, 255, 255, 170, 0, 85, 255, 85, 0, 170, 255);
    }

    [Fact]
    public void Read_FindsTheClearColor()
    {
        // has its two colors in the other order
        byte[] block = [0x1F, 0x00, 0x00, 0xF8, 0b11_10_01_00, 0, 0, 0];

        DdsReader.Read(Create("DXT1", 4, 4, block)).Pixels[8..16].Should().Equal(127, 0, 127, 255, 0, 0, 0, 0);
    }

    [Fact]
    public void Read_CutsTheBlocksAtTheBorder()
    {
        var pixels = DdsReader.Read(Create("DXT1", 5, 1, [.. s_block, .. s_block])).Pixels;

        pixels.Should().HaveCount(20);
        pixels[16..].Should().Equal(255, 0, 0, 255);
    }

    [Theory]
    [InlineData("BC5U", 255, 127)]
    [InlineData("ATI2", 127, 255)]
    public void Read_KnowsTheOrderOfTheTwoChannels(string format, byte red, byte green)
    {
        // has one value in each half, for all the pixels
        var pixels = DdsReader.Read(Create(format, 4, 4, [255, 0, 0, 0, 0, 0, 0, 0, 127, 0, 0, 0, 0, 0, 0, 0])).Pixels;

        pixels[..2].Should().Equal(red, green);
    }

    [Fact]
    public void Read_FollowsTheMasks()
    {
        var file = Create("", 2, 1, [0x00, 0x7C, 0x1F, 0x80]);
        Write(file, 80, 0x41);
        Write(file, 88, 16);
        Write(file, 92, 0x7C00);
        Write(file, 96, 0x03E0);
        Write(file, 100, 0x001F);
        Write(file, 104, 0x8000);

        DdsReader.Read(file).Pixels.Should().Equal(255, 0, 0, 0, 0, 0, 255, 255);
    }

    [Fact]
    public void Read_RefusesADamagedFile()
    {
        var cut = () => DdsReader.Read(Create("DXT5", 64, 64, new byte[16]));
        cut.Should().Throw<InvalidDataException>();
        var huge = () => DdsReader.Read(Create("DXT1", 4_000_000_000, 4, s_block));
        huge.Should().Throw<InvalidDataException>();
        var unknown = () => DdsReader.Read(Create("DX10", 4, 4, [98, .. new byte[100]]));
        unknown.Should().Throw<NotSupportedException>().WithMessage("*BC7*");
        var empty = () => DdsReader.Read("DDS "u8);
        empty.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Decode_KnowsADdsFile()
    {
        TextureLoader.Decode(new ModelImage("skin.dds", Create("DXT1", 4, 4, s_block))).Width.Should().Be(4);
    }

    private static byte[] Create(string format, uint width, uint height, byte[] data)
    {
        var file = new byte[128 + data.Length];
        "DDS "u8.CopyTo(file);
        Write(file, 4, 124);
        Write(file, 12, height);
        Write(file, 16, width);
        Write(file, 80, 4);
        Encoding.ASCII.GetBytes(format).CopyTo(file, 84);
        data.CopyTo(file, 128);
        return file;
    }

    private static void Write(byte[] file, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);
    }
}
