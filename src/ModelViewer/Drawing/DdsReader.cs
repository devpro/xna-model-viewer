using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace ModelViewer.Drawing;

/// <summary>
/// Reads a DDS image, the format of the games for DirectX.
/// The image is most often in blocks of 4 x 4 pixels: two colors, then for each pixel its place between the two.
/// The graphics card reads such blocks by itself, but they are opened here, so that every image goes through the same code.
/// </summary>
public static class DdsReader
{
    private const int HeaderSize = 128;
    private const int LargestSide = 16384;
    private const uint HasAlpha = 0x1;
    private const uint HasFourCc = 0x4;
    private const uint IsLuminance = 0x20000;

    internal enum Format
    {
        Masks,
        Bc1,
        Bc2,
        Bc3,
        Bc4,
        Bc5,
        Bc5Swapped,
        Bc7
    }

    public static bool IsDds(ReadOnlySpan<byte> file)
    {
        return file.StartsWith("DDS "u8);
    }

    /// <summary>
    /// Gives four bytes for each pixel of the largest copy: red, green, blue and alpha.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize || !IsDds(file))
        {
            throw new InvalidDataException("the DDS file is cut");
        }

        var (height, width) = (ReadNumber(file, 12), ReadNumber(file, 16));
        if (width is 0 or > LargestSide || height is 0 or > LargestSide)
        {
            throw new InvalidDataException($"the DDS file has a size of {width} x {height}");
        }

        var (format, layout, start) = ReadFormat(file);
        var pixels = new byte[width * height * 4];
        ReadPixels(file[Math.Min(start, file.Length)..], format, layout, pixels, (int)width, (int)height);
        return (pixels, (int)width, (int)height);
    }

    /// <summary>
    /// Reads the pixels without the header, because a KTX2 file holds the same ones.
    /// </summary>
    internal static void ReadPixels(ReadOnlySpan<byte> data, Format format, Masks layout, byte[] pixels, int width, int height)
    {
        if (format == Format.Masks)
        {
            ReadMasks(data, layout, pixels);
        }
        else
        {
            ReadBlocks(data, format, pixels, width, height);
        }
    }

    /// <summary>
    /// Gives the number of bytes of an image.
    /// </summary>
    internal static int GetSize(Format format, Masks layout, int width, int height)
    {
        return format == Format.Masks ? width * height * (layout.BitCount / 8) : (width + 3) / 4 * ((height + 3) / 4) * GetBlockSize(format);
    }

    private static int GetBlockSize(Format format)
    {
        return format is Format.Bc1 or Format.Bc4 ? 8 : 16;
    }

    private static uint ReadNumber(ReadOnlySpan<byte> file, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(file[offset..]);
    }

    private static (Format Format, Masks Layout, int Start) ReadFormat(ReadOnlySpan<byte> file)
    {
        var flags = ReadNumber(file, 80);
        if ((flags & HasFourCc) == 0)
        {
            var (red, green, blue) = (ReadNumber(file, 92), ReadNumber(file, 96), ReadNumber(file, 100));
            var isGray = (flags & IsLuminance) != 0;
            var alpha = (flags & HasAlpha) != 0 ? ReadNumber(file, 104) : 0;
            return (Format.Masks, new Masks((int)ReadNumber(file, 88), red, isGray ? red : green, isGray ? red : blue, alpha), HeaderSize);
        }

        var name = Encoding.ASCII.GetString(file.Slice(84, 4));
        if (name == "DX10")
        {
            const int longHeaderSize = HeaderSize + 20;
            if (file.Length < longHeaderSize)
            {
                throw new InvalidDataException("the DDS file is cut");
            }

            // are the numbers of DXGI_FORMAT, with the linear and the sRGB variants together
            var number = ReadNumber(file, HeaderSize);
            return number switch
            {
                28 or 29 => (Format.Masks, new Masks(32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000), longHeaderSize),
                87 or 91 => (Format.Masks, new Masks(32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000), longHeaderSize),
                88 or 93 => (Format.Masks, new Masks(32, 0xFF0000, 0xFF00, 0xFF, 0), longHeaderSize),
                71 or 72 => (Format.Bc1, default, longHeaderSize),
                74 or 75 => (Format.Bc2, default, longHeaderSize),
                77 or 78 => (Format.Bc3, default, longHeaderSize),
                80 => (Format.Bc4, default, longHeaderSize),
                83 => (Format.Bc5, default, longHeaderSize),
                95 or 96 => throw new NotSupportedException("the DDS format BC6H is not read"),
                98 or 99 => (Format.Bc7, default, longHeaderSize),
                _ => throw new NotSupportedException($"the DDS format {number} is not read")
            };
        }

        return name switch
        {
            "DXT1" => (Format.Bc1, default, HeaderSize),
            "DXT2" or "DXT3" => (Format.Bc2, default, HeaderSize),
            "DXT4" or "DXT5" => (Format.Bc3, default, HeaderSize),
            "ATI1" or "BC4U" => (Format.Bc4, default, HeaderSize),
            "BC5U" => (Format.Bc5, default, HeaderSize),
            // is the first name of the format, whose files hold green before red
            "ATI2" => (Format.Bc5Swapped, default, HeaderSize),
            _ => throw new NotSupportedException($"the DDS format {name} is not read")
        };
    }

    private static void ReadMasks(ReadOnlySpan<byte> data, Masks layout, byte[] pixels)
    {
        var size = layout.BitCount / 8;
        if (size is < 1 or > 4 || data.Length < pixels.Length / 4 * size)
        {
            throw new InvalidDataException("the image is cut");
        }

        for (var i = 0; i < pixels.Length / 4; i++)
        {
            var value = 0u;
            for (var b = 0; b < size; b++)
            {
                value |= (uint)data[(i * size) + b] << (8 * b);
            }

            pixels[i * 4] = Extract(value, layout.Red, 0);
            pixels[(i * 4) + 1] = Extract(value, layout.Green, 0);
            pixels[(i * 4) + 2] = Extract(value, layout.Blue, 0);
            pixels[(i * 4) + 3] = Extract(value, layout.Alpha, byte.MaxValue);
        }
    }

    private static byte Extract(uint value, uint mask, byte missing)
    {
        if (mask == 0)
        {
            return missing;
        }

        var shift = BitOperations.TrailingZeroCount(mask);
        return (byte)((ulong)((value & mask) >> shift) * 255 / (mask >> shift));
    }

    private static void ReadBlocks(ReadOnlySpan<byte> data, Format format, byte[] pixels, int width, int height)
    {
        var size = GetBlockSize(format);
        var (columns, rows) = ((width + 3) / 4, (height + 3) / 4);
        if (data.Length < (long)columns * rows * size)
        {
            throw new InvalidDataException("the image is cut");
        }

        Span<byte> block = stackalloc byte[64];
        for (var i = 0; i < columns * rows; i++)
        {
            ReadBlock(data.Slice(i * size, size), format, block);
            for (var p = 0; p < 16; p++)
            {
                var (x, y) = ((i % columns * 4) + (p % 4), (i / columns * 4) + (p / 4));
                // leaves out the end of a block that goes over the border
                if (x < width && y < height)
                {
                    block.Slice(p * 4, 4).CopyTo(pixels.AsSpan(((y * width) + x) * 4));
                }
            }
        }
    }

    private static void ReadBlock(ReadOnlySpan<byte> data, Format format, Span<byte> block)
    {
        switch (format)
        {
            case Format.Bc1:
                ReadColors(data, block, hasClearColor: true);
                break;
            case Format.Bc2:
                ReadColors(data[8..], block, hasClearColor: false);
                for (var i = 0; i < 16; i++)
                {
                    block[(i * 4) + 3] = (byte)((data[i / 2] >> (i % 2 * 4) & 15) * 17);
                }

                break;
            case Format.Bc3:
                ReadColors(data[8..], block, hasClearColor: false);
                ReadChannel(data, block, 3);
                break;
            case Format.Bc7:
                Bc7Reader.ReadBlock(data, block);
                break;
            case Format.Bc4:
                ReadChannel(data, block, 0);
                for (var i = 0; i < 16; i++)
                {
                    block[(i * 4) + 1] = block[(i * 4) + 2] = block[i * 4];
                    block[(i * 4) + 3] = byte.MaxValue;
                }

                break;
            default:
                ReadChannel(data, block, format == Format.Bc5 ? 0 : 1);
                ReadChannel(data[8..], block, format == Format.Bc5 ? 1 : 0);
                for (var i = 0; i < 16; i++)
                {
                    // finds the third axis again, which a normal map leaves out because its length is always one
                    var (x, y) = ((block[i * 4] / 127.5f) - 1, (block[(i * 4) + 1] / 127.5f) - 1);
                    block[(i * 4) + 2] = (byte)((MathF.Sqrt(MathF.Max(0, 1 - (x * x) - (y * y))) + 1) * 127.5f);
                    block[(i * 4) + 3] = byte.MaxValue;
                }

                break;
        }
    }

    private static void ReadColors(ReadOnlySpan<byte> data, Span<byte> block, bool hasClearColor)
    {
        var first = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var second = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        // is how the format tells that the last color is clear
        var hasClear = hasClearColor && first <= second;
        Span<byte> colors = stackalloc byte[16];
        for (var c = 0; c < 3; c++)
        {
            var mask = c == 0 ? 0xF800u : c == 1 ? 0x07E0u : 0x001Fu;
            int from = Extract(first, mask, 0);
            int to = Extract(second, mask, 0);
            colors[c] = (byte)from;
            colors[4 + c] = (byte)to;
            colors[8 + c] = (byte)(hasClear ? (from + to) / 2 : ((2 * from) + to) / 3);
            colors[12 + c] = (byte)(hasClear ? 0 : (from + (2 * to)) / 3);
        }

        colors[3] = colors[7] = colors[11] = byte.MaxValue;
        colors[15] = hasClear ? (byte)0 : byte.MaxValue;
        var places = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        for (var i = 0; i < 16; i++)
        {
            colors.Slice((int)(places >> (i * 2) & 3) * 4, 4).CopyTo(block[(i * 4)..]);
        }
    }

    private static void ReadChannel(ReadOnlySpan<byte> data, Span<byte> block, int channel)
    {
        int from = data[0];
        int to = data[1];
        Span<byte> values = stackalloc byte[8];
        values[0] = (byte)from;
        values[1] = (byte)to;
        // has fewer steps when the order is reversed, and gives their place to the two ends
        var steps = from > to ? 7 : 5;
        for (var i = 1; i < steps; i++)
        {
            values[i + 1] = (byte)((((steps - i) * from) + (i * to)) / steps);
        }

        if (steps == 5)
        {
            values[7] = byte.MaxValue;
        }

        var places = BinaryPrimitives.ReadUInt64LittleEndian(data) >> 16;
        for (var i = 0; i < 16; i++)
        {
            block[(i * 4) + channel] = values[(int)(places >> (i * 3) & 7)];
        }
    }

    internal readonly record struct Masks(int BitCount, uint Red, uint Green, uint Blue, uint Alpha);
}
