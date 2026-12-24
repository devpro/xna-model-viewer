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

    [Theory]
    // are random blocks, one for each mode, with three of their pixels as a graphics card shows them
    [InlineData("4B6304F69562E168FF4199EA1FB201B0", "6AD862FF", "2E30D4FF", "3382B2FF")]
    [InlineData("62B1380D3CA8FF7782662A0429E93214", "B4D2A9FF", "B4D2A9FF", "C5F1DDFF")]
    [InlineData("8CAF54E41F825B31689C5F65B284C5A6", "BD2118FF", "526BFFFF", "4255E4FF")]
    [InlineData("58E625B467227CA2648D732F37DD3F16", "AE4CA6FF", "688898FF", "F212B2FF")]
    [InlineData("10855F705E1D90DF5506A4A0499AC4FD", "29BD399C", "A93E659C", "29BD3904")]
    [InlineData("A084B143C47DAC6832B17F920E2CFA8B", "084FB91C", "47768629", "47768629")]
    [InlineData("4048552D2555483555455F607EDC59CA", "34CD444D", "20D44848", "8FAF3164")]
    [InlineData("80768FB32BFC5191D8F73DAC9EFDD129", "CC784CE7", "EF45F7B6", "EB5128EB")]
    // has no mode, which is clear
    [InlineData("001842004497D84A3B7CED7E1E4BE956", "00000000", "00000000", "00000000")]
    public void Read_KnowsTheModesOfBc7(string block, string first, string seventh, string last)
    {
        byte[] file = Create("DX10", 4, 4, [98, .. new byte[19], .. Convert.FromHexString(block)]);

        var pixels = DdsReader.Read(file).Pixels;

        new[] { 0, 6, 15 }.Select(pixel => Convert.ToHexString(pixels, pixel * 4, 4)).Should().Equal(first, seventh, last);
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
        var unknown = () => DdsReader.Read(Create("DX10", 4, 4, [95, .. new byte[100]]));
        unknown.Should().Throw<NotSupportedException>().WithMessage("*BC6H*");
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
