namespace ModelViewer.Drawing;

/// <summary>
/// Reads the blocks of UASTC, the form of Basis Universal that keeps the details.
/// Each block of 4 x 4 pixels chooses one of nineteen modes, which share one layout:
/// the way to cut the block in regions, two colors for each region, then for each pixel its place between the two.
/// Is rewritten in C# from the Universal Texture Transcoders: Copyright 2020 The Khronos Group Inc., Apache License 2.0.
/// </summary>
internal static class UastcReader
{
    public const int BlockSize = 16;

    private const int SolidMode = 8;
    private const int LastMode = 18;

    // gives the mode for each value of the 7 first bits, with 8 modes in each number. The first one is the lowest byte.
    private static readonly ulong[] s_modes =
    [
        0x070C0F0B030A000B, 0x090C0E0B050A120B, 0x080C100B040A000B, 0x0D0C020B060A120B, 0x070C110B030A000B, 0x090C0E0B050A120B, 0x080C010B040A000B, 0x0D0C020B060A120B,
        0x070C130B030A000B, 0x090C0E0B050A120B, 0x080C100B040A000B, 0x0D0C020B060A120B, 0x070C110B030A000B, 0x090C0E0B050A120B, 0x080C010B040A000B, 0x0D0C020B060A120B,
    ];

    private static readonly Mode[] s_layouts =
    [
        new(19, 3, 1, 3, 6, 4), new(21, 3, 1, 1, 8, 2), new(20, 3, 2, 1, 4, 3), new(20, 3, 3, 3, 2, 2), new(20, 3, 2, 5, 3, 2),
        new(20, 3, 1, 1, 8, 3), new(20, 3, 1, 5, 5, 2, true), new(20, 3, 2, 5, 3, 2), new(0, 0, 0, 0, 0, 0), new(28, 4, 2, 1, 4, 2),
        new(20, 4, 1, 3, 4, 4), new(19, 4, 1, 3, 4, 2, true), new(20, 4, 1, 3, 6, 3), new(28, 4, 1, 1, 8, 1, true), new(28, 4, 1, 1, 8, 2),
        new(30, 2, 1, 1, 8, 4), new(29, 2, 2, 1, 8, 2), new(29, 2, 1, 1, 8, 2, true), new(19, 3, 1, 1, 5, 5),
    ];

    // tells which pixels are in the second region. The first pixel is the lowest bit.
    private static readonly ushort[] s_twoRegions =
    [
        0xCCCC, 0x8888, 0x1111, 0xECC8, 0x377F, 0xFEEC, 0x0137, 0x137F, 0xC800, 0x0013, 0xFE80, 0x17FF, 0x0017, 0x00FF, 0xFFF0, 0x0FFF,
        0xFF71, 0x8EFF, 0x08CE, 0x008C, 0x7310, 0xCEFF, 0x7331, 0x088C, 0xCEEF, 0x6666, 0xF00F, 0x5555, 0x0F0F, 0x36C9,
    ];

    // is the pixel of the second region whose place has one bit less, because its highest bit is always zero
    private static readonly byte[] s_twoAnchors = [2, 3, 1, 3, 7, 2, 3, 7, 11, 2, 7, 11, 3, 8, 4, 12, 1, 8, 1, 2, 4, 8, 1, 2, 4, 1, 4, 1, 4, 1];

    // are the same for the mode 7, which has its own ways to cut a block
    private static readonly ushort[] s_otherRegions =
    [
        0x00F0, 0x4444, 0x0133, 0xCC80, 0xF0FF, 0x2222, 0xFFC8, 0xCCCE, 0x3C03, 0x00EE, 0x7700, 0x3003, 0x00CE, 0xFF80, 0x6FFF, 0x1333, 0x11FF, 0x136C, 0x00EF,
    ];

    private static readonly byte[] s_otherAnchors = [4, 2, 2, 7, 8, 1, 3, 1, 2, 1, 8, 2, 1, 7, 12, 2, 9, 2, 4];

    // has the second region in the low half, and the third one in the high half
    private static readonly uint[] s_threeRegions =
    [
        0xCC003300, 0xF00000FF, 0xF000000F, 0x00F0000F, 0x44443333, 0x88886666, 0x2222CCCC, 0x1111EE00, 0x99994444, 0x0F00F00F, 0xC00C0CC0,
    ];

    private static readonly (byte Second, byte Third)[] s_threeAnchors = [(8, 10), (8, 12), (4, 12), (4, 8), (2, 3), (1, 3), (1, 2), (1, 9), (1, 2), (4, 8), (2, 6)];

    public static void Read(ReadOnlySpan<byte> blocks, byte[] pixels, int columns, int rows, int width)
    {
        Span<byte> block = stackalloc byte[64];
        for (var i = 0; i < columns * rows; i++)
        {
            ReadBlock(System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(blocks[(i * BlockSize)..]), block);
            Etc1sReader.Write(block, pixels, i % columns, i / columns, width);
        }
    }

    private static void ReadBlock(UInt128 bits, Span<byte> block)
    {
        var first = (int)(uint)bits & 127;
        var number = (int)(s_modes[first / 8] >> (first % 8 * 8)) & 255;
        if (number > LastMode)
        {
            throw new InvalidDataException("the image has a damaged block");
        }

        if (number == SolidMode)
        {
            for (var i = 0; i < block.Length; i++)
            {
                block[i] = (byte)(bits >> (5 + (i % 4 * 8)));
            }

            return;
        }

        var mode = s_layouts[number];
        var place = mode.Start;
        var (second, third, secondAnchor, thirdAnchor) = (0u, 0u, 0, 0);
        if (mode.Regions > 1)
        {
            var cut = Take(bits, ref place, mode.Regions == 3 ? 4 : 5);
            if (mode.Regions == 3)
            {
                second = s_threeRegions[cut] & 0xFFFF;
                third = s_threeRegions[cut] >> 16;
                (secondAnchor, thirdAnchor) = s_threeAnchors[cut];
            }
            else
            {
                second = number == 7 ? s_otherRegions[cut] : s_twoRegions[cut];
                secondAnchor = number == 7 ? s_otherAnchors[cut] : s_twoAnchors[cut];
            }
        }

        // is the channel that has a place of its own for each pixel. It is always the alpha of a gray.
        var alone = !mode.HasAlone ? -1 : mode.Channels == 2 ? 3 : Take(bits, ref place, 2);
        Span<byte> ends = stackalloc byte[18];
        ends = ends[..(mode.Channels * mode.Regions * 2)];
        ReadEnds(bits, ref place, mode, ends);
        for (var i = 0; i < 16; i++)
        {
            var region = (int)((second >> i) & 1) + ((int)((third >> i) & 1) * 2);
            var isShort = i == 0 || (mode.Regions > 1 && i == secondAnchor) || (mode.Regions > 2 && i == thirdAnchor);
            var size = isShort ? mode.PlaceBits - 1 : mode.PlaceBits;
            var main = WidenPlace(Take(bits, ref place, size), mode.PlaceBits);
            var other = mode.HasAlone ? WidenPlace(Take(bits, ref place, size), mode.PlaceBits) : main;
            for (var c = 0; c < 4; c++)
            {
                var channel = mode.Channels == 2 ? c / 3 : c;
                if (channel >= mode.Channels)
                {
                    block[(i * 4) + c] = 255;
                    continue;
                }

                var at = ((region * mode.Channels) + channel) * 2;
                var weight = c == alone ? other : main;
                // goes through 16 bits, as the format asks, so that every decoder gives the same color
                block[(i * 4) + c] = (byte)((((((ends[at] * (64 - weight)) + (ends[at + 1] * weight)) * 257) + 32) >> 6) >> 8);
            }
        }
    }

    /// <summary>
    /// Reads the colors. A number can have a part in base 3 or 5, which shares its bits with the ones of the next numbers.
    /// </summary>
    private static void ReadEnds(UInt128 bits, ref int place, Mode mode, Span<byte> ends)
    {
        Span<int> parts = stackalloc int[18];
        parts.Clear();
        if (mode.Base > 1)
        {
            var group = mode.Base == 3 ? 5 : 3;
            for (var i = 0; i < ends.Length; i += group)
            {
                var count = Math.Min(group, ends.Length - i);
                // needs 8 bits for five digits in base 3, less for the last ones, and 7 bits for three digits in base 5
                var packed = Take(bits, ref place, mode.Base == 5 ? 7 : count switch { 5 => 8, 3 => 5, _ => 2 });
                for (var j = 0; j < count; j++)
                {
                    parts[i + j] = packed % mode.Base;
                    packed /= mode.Base;
                }
            }
        }

        for (var i = 0; i < ends.Length; i++)
        {
            ends[i] = Widen(Take(bits, ref place, mode.EndBits), parts[i], mode.Base, mode.EndBits);
        }
    }

    /// <summary>
    /// Brings a number to the range from 0 to 255, as the format ASTC defines it.
    /// </summary>
    private static byte Widen(int value, int part, int numberBase, int size)
    {
        var rest = value >> 1;
        var (step, spread) = (numberBase, size) switch
        {
            (1, 4) => (0, value * 17),
            (1, 5) => (0, (value << 3) | (value >> 2)),
            (1, _) => (0, value),
            (3, 2) => (93, rest * 0b100010110),
            (3, 4) => (22, (rest << 6) | rest),
            (3, _) => (5, (rest << 4) | (rest >> 4)),
            (_, 3) => (26, (rest << 7) | (rest << 1) | (rest >> 1)),
            _ => (6, (rest << 5) | (rest >> 3))
        };
        if (numberBase == 1)
        {
            return (byte)spread;
        }

        var flip = (value & 1) * 0x1FF;
        return (byte)((flip & 0x80) | (((part * step) + spread) ^ flip) >> 2);
    }

    /// <summary>
    /// Brings the place of a pixel to the range from 0 to 64.
    /// </summary>
    private static int WidenPlace(int value, int size)
    {
        var wide = size switch
        {
            1 => value * 63,
            2 => value * 21,
            3 => value * 9,
            4 => (value << 2) | (value >> 2),
            _ => (value << 1) | (value >> 4)
        };
        return wide + (wide >> 5);
    }

    private static int Take(UInt128 bits, ref int place, int count)
    {
        var value = (int)(uint)(bits >> place) & ((1 << count) - 1);
        place += count;
        return value;
    }

    /// <summary>
    /// Is the layout of a mode.
    /// </summary>
    /// <param name="Start">The first bit after the number of the mode and the hints for the other formats, which are not used here.</param>
    /// <param name="Channels">The number of channels of a color. Two are a gray and its alpha.</param>
    /// <param name="Regions">The number of regions, each with its two colors.</param>
    /// <param name="Base">The base of the part of a color that is not in bits, or 1 when it has none.</param>
    /// <param name="EndBits">The number of bits of each channel of a color.</param>
    /// <param name="PlaceBits">The number of bits of the place of a pixel.</param>
    /// <param name="HasAlone">Tells that one channel has its own places.</param>
    private sealed record Mode(int Start, int Channels, int Regions, int Base, int EndBits, int PlaceBits, bool HasAlone = false);
}
