using System.Buffers.Binary;
using ZstdSharp;

namespace ModelViewer.Drawing;

/// <summary>
/// Reads a KTX2 image, the format of glTF for images that stay small on the graphics card.
/// Such an image is in one of the two forms of Basis Universal, which each graphics card would turn into its own blocks.
/// The blocks are opened here instead, so that every image goes through the same code.
/// </summary>
public static class Ktx2Reader
{
    private const int HeaderSize = 80;
    private const int LevelSize = 24;
    private const int LargestSide = 16384;
    private const int Etc1s = 163;
    private const int Uastc = 166;
    private const int BasisPacking = 1;
    private const int ZstdPacking = 2;

    // are the kinds of content that an image tells: two numbers instead of a color
    private const int SecondNumber = 4;
    private const int TwoNumbersAsColor = 5;
    private const int TwoNumbers = 6;

    private static ReadOnlySpan<byte> Mark => [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool IsKtx2(ReadOnlySpan<byte> file)
    {
        return file.StartsWith(Mark);
    }

    /// <summary>
    /// Gives four bytes for each pixel of the largest copy: red, green, blue and alpha.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize + LevelSize || !IsKtx2(file))
        {
            throw new InvalidDataException("the KTX2 file is cut");
        }

        var (width, height) = (ReadNumber(file, 20), ReadNumber(file, 24));
        if (width is 0 or > LargestSide || height is 0 or > LargestSide)
        {
            throw new InvalidDataException($"the KTX2 file has a size of {width} x {height}");
        }

        try
        {
            return (ReadPixels(file, (int)width, (int)height), (int)width, (int)height);
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or OverflowException or ZstdException)
        {
            // names the reason in words, because a damaged block points outside of the tables
            throw new InvalidDataException("the KTX2 file is damaged", exception);
        }
    }

    private static byte[] ReadPixels(ReadOnlySpan<byte> file, int width, int height)
    {
        var packing = ReadNumber(file, 44);
        var description = Slice(file, ReadNumber(file, 48), ReadNumber(file, 52));
        var model = description[12];
        // is the largest copy, because the file lists it first
        var level = Slice(file, ReadLong(file, HeaderSize), ReadLong(file, HeaderSize + 8));
        var (columns, rows) = ((width + 3) / 4, (height + 3) / 4);
        var pixels = new byte[width * height * 4];
        switch (model, packing)
        {
            case (Etc1s, BasisPacking):
                var tables = new Etc1sReader(Slice(file, ReadLong(file, 64), ReadLong(file, 72)), Math.Max(1, ReadNumber(file, 40)));
                // has the second part of the pixels after the first one: the alpha, or the second number
                var hasSecond = BinaryPrimitives.ReadUInt16LittleEndian(description[10..]) >= 56;
                tables.Read(level, pixels, columns, rows, width, hasSecond ? (description[47] & 15) == SecondNumber ? 1 : 3 : null);
                break;
            case (Uastc, 0 or ZstdPacking):
                var blocks = packing == 0 ? level : Unpack(level, columns * rows * UastcReader.BlockSize);
                UastcReader.Read(blocks, pixels, columns, rows, width);
                if ((description[31] & 15) is TwoNumbersAsColor or TwoNumbers)
                {
                    MoveSecondNumber(pixels, (description[31] & 15) == TwoNumbersAsColor);
                }

                break;
            default:
                throw new NotSupportedException($"the KTX2 file has the format {model} with the packing {packing}, which is not read");
        }

        return pixels;
    }

    private static byte[] Unpack(ReadOnlySpan<byte> level, int size)
    {
        // has the size of the image, whatever the file tells, so that a damaged one cannot fill the memory
        var blocks = new byte[size];
        using var decompressor = new Decompressor();
        decompressor.Unwrap(level, blocks);
        return blocks;
    }

    /// <summary>
    /// Puts two numbers in the red and the green, where the materials look for them.
    /// </summary>
    private static void MoveSecondNumber(Span<byte> pixels, bool isInAlpha)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 1] = isInAlpha ? pixels[i + 3] : pixels[i + 1];
            pixels[i + 2] = 0;
            pixels[i + 3] = 255;
        }
    }

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> file, ulong start, ulong length)
    {
        if (start > (ulong)file.Length || length > (ulong)file.Length - start)
        {
            throw new InvalidDataException("the KTX2 file is cut");
        }

        return file.Slice((int)start, (int)length);
    }

    private static uint ReadNumber(ReadOnlySpan<byte> file, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(file[offset..]);
    }

    private static ulong ReadLong(ReadOnlySpan<byte> file, int offset)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(file[offset..]);
    }
}
