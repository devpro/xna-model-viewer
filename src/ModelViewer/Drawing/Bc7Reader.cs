using System.Buffers.Binary;

namespace ModelViewer.Drawing;

/// <summary>
/// Reads the blocks of the DDS format BC7, which the recent games use.
/// Each block of 4 x 4 pixels chooses one of eight modes: more colors, or more steps between two of them.
/// A mode can cut the block in two or three regions, each with its own pair of colors, so that an edge stays sharp.
/// </summary>
internal static class Bc7Reader
{
    // gives for each pixel its region, for the 64 ways to cut a block in two. The first pixel is the lowest bit.
    private static readonly ushort[] s_twoRegions =
    [
        0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80, 0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
        0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE, 0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
        0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A, 0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660,
        0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C, 0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22,
    ];

    // gives the same for the 64 ways to cut a block in three, with two bits for each pixel
    private static readonly uint[] s_threeRegions =
    [
        0xAA685050, 0x6A5A5040, 0x5A5A4200, 0x5450A0A8, 0xA5A50000, 0xA0A05050, 0x5555A0A0, 0x5A5A5050,
        0xAA550000, 0xAA555500, 0xAAAA5500, 0x90909090, 0x94949494, 0xA4A4A4A4, 0xA9A59450, 0x2A0A4250,
        0xA5945040, 0x0A425054, 0xA5A5A500, 0x55A0A0A0, 0xA8A85454, 0x6A6A4040, 0xA4A45000, 0x1A1A0500,
        0x0050A4A4, 0xAAA59090, 0x14696914, 0x69691400, 0xA08585A0, 0xAA821414, 0x50A4A450, 0x6A5A0200,
        0xA9A58000, 0x5090A0A8, 0xA8A09050, 0x24242424, 0x00AA5500, 0x24924924, 0x24499224, 0x50A50A50,
        0x500AA550, 0xAAAA4444, 0x66660000, 0xA5A0A5A0, 0x50A050A0, 0x69286928, 0x44AAAA44, 0x66666600,
        0xAA444444, 0x54A854A8, 0x95809580, 0x96969600, 0xA85454A8, 0x80959580, 0xAA141414, 0x96960000,
        0xAAAA1414, 0xA05050A0, 0xA0A5A5A0, 0x96000000, 0x40804080, 0xA9A8A9A8, 0xAAAAAA44, 0x2A4A5254,
    ];

    // are the pixels whose place has one bit less, because the encoder orders the two colors so that this bit is always zero
    // the first pixel of the block is such a pixel too, for the first region
    private static readonly byte[] s_secondAnchorsOfTwo =
    [
        15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
        15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
    ];

    private static readonly byte[] s_secondAnchorsOfThree =
    [
        3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
        8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
    ];

    private static readonly byte[] s_thirdAnchorsOfThree =
    [
        15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
        15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
    ];

    private static readonly Mode[] s_modes =
    [
        new(Regions: 3, RegionBits: 4, ColorBits: 4, AlphaBits: 0, SharedBits: 6, IndexBits: 3),
        new(Regions: 2, RegionBits: 6, ColorBits: 6, AlphaBits: 0, SharedBits: 2, IndexBits: 3),
        new(Regions: 3, RegionBits: 6, ColorBits: 5, AlphaBits: 0, SharedBits: 0, IndexBits: 2),
        new(Regions: 2, RegionBits: 6, ColorBits: 7, AlphaBits: 0, SharedBits: 4, IndexBits: 2),
        new(Regions: 1, RegionBits: 0, ColorBits: 5, AlphaBits: 6, SharedBits: 0, IndexBits: 2, SecondIndexBits: 3, HasSelector: true),
        new(Regions: 1, RegionBits: 0, ColorBits: 7, AlphaBits: 8, SharedBits: 0, IndexBits: 2, SecondIndexBits: 2),
        new(Regions: 1, RegionBits: 0, ColorBits: 7, AlphaBits: 7, SharedBits: 2, IndexBits: 4),
        new(Regions: 2, RegionBits: 6, ColorBits: 5, AlphaBits: 5, SharedBits: 4, IndexBits: 2)
    ];

    public static void ReadBlock(ReadOnlySpan<byte> data, Span<byte> block)
    {
        var bits = new BitReader(BinaryPrimitives.ReadUInt128LittleEndian(data));
        var number = 0;
        while (number < s_modes.Length && bits.Read(1) == 0)
        {
            number++;
        }

        if (number == s_modes.Length)
        {
            // is a reserved mode, which the format asks to show as clear
            block.Clear();
            return;
        }

        var mode = s_modes[number];
        var shape = bits.Read(mode.RegionBits);
        // tells which channel is stored in the place of the alpha, to give more steps to the one that needs them
        var swapped = mode.SecondIndexBits > 0 ? bits.Read(2) : 0;
        var isSelected = mode.HasSelector && bits.Read(1) == 1;
        Span<int> colors = stackalloc int[mode.Regions * 2 * 4];
        ReadColors(ref bits, mode, colors);

        Span<int> places = stackalloc int[16];
        Span<int> secondPlaces = stackalloc int[16];
        for (var i = 0; i < 16; i++)
        {
            places[i] = bits.Read(mode.IndexBits - (IsAnchor(mode.Regions, shape, i) ? 1 : 0));
        }

        for (var i = 0; i < 16 && mode.SecondIndexBits > 0; i++)
        {
            secondPlaces[i] = bits.Read(mode.SecondIndexBits - (i == 0 ? 1 : 0));
        }

        for (var i = 0; i < 16; i++)
        {
            var first = colors.Slice(FindRegion(mode.Regions, shape, i) * 8, 8);
            var place = GetWeight(places[i], mode.IndexBits);
            var secondPlace = mode.SecondIndexBits > 0 ? GetWeight(secondPlaces[i], mode.SecondIndexBits) : place;
            var (colorPlace, alphaPlace) = isSelected ? (secondPlace, place) : (place, secondPlace);
            var pixel = block.Slice(i * 4, 4);
            for (var c = 0; c < 4; c++)
            {
                var weight = c == 3 ? alphaPlace : colorPlace;
                pixel[c] = (byte)((((64 - weight) * first[c]) + (weight * first[4 + c]) + 32) >> 6);
            }

            if (swapped > 0)
            {
                (pixel[swapped - 1], pixel[3]) = (pixel[3], pixel[swapped - 1]);
            }
        }
    }

    /// <summary>
    /// Reads the two colors of each region, and brings them to eight bits.
    /// </summary>
    private static void ReadColors(ref BitReader bits, Mode mode, Span<int> colors)
    {
        var count = mode.Regions * 2;
        for (var c = 0; c < 4; c++)
        {
            for (var i = 0; i < count; i++)
            {
                colors[(i * 4) + c] = bits.Read(c == 3 ? mode.AlphaBits : mode.ColorBits);
            }
        }

        // adds a last bit to all the channels of a color, or of the two colors of a region
        Span<int> shared = stackalloc int[6];
        for (var i = 0; i < mode.SharedBits; i++)
        {
            shared[i] = bits.Read(1);
        }

        for (var i = 0; i < colors.Length; i++)
        {
            var size = i % 4 == 3 ? mode.AlphaBits : mode.ColorBits;
            if (size == 0)
            {
                colors[i] = byte.MaxValue;
                continue;
            }

            if (mode.SharedBits > 0)
            {
                colors[i] = (colors[i] << 1) | shared[i / 4 * mode.SharedBits / count];
                size++;
            }

            // repeats the first bits at the end, so that the largest value is white
            colors[i] = (colors[i] << (8 - size)) | (colors[i] >> ((2 * size) - 8));
        }
    }

    private static int FindRegion(int regions, int shape, int pixel)
    {
        return regions switch
        {
            1 => 0,
            2 => s_twoRegions[shape] >> pixel & 1,
            _ => (int)(s_threeRegions[shape] >> (pixel * 2) & 3)
        };
    }

    private static bool IsAnchor(int regions, int shape, int pixel)
    {
        return pixel == 0
               || (regions == 2 && pixel == s_secondAnchorsOfTwo[shape])
               || (regions == 3 && (pixel == s_secondAnchorsOfThree[shape] || pixel == s_thirdAnchorsOfThree[shape]));
    }

    /// <summary>
    /// Gives how far a pixel is between two colors, from 0 to 64.
    /// </summary>
    private static int GetWeight(int place, int bits)
    {
        var last = (1 << bits) - 1;
        return ((place * 64) + (last / 2)) / last;
    }

    /// <summary>
    /// How one of the modes shares the 128 bits of a block.
    /// </summary>
    private sealed record Mode(
        int Regions, int RegionBits, int ColorBits, int AlphaBits, int SharedBits, int IndexBits, int SecondIndexBits = 0, bool HasSelector = false);

    private struct BitReader(UInt128 bits)
    {
        private UInt128 _bits = bits;

        public int Read(int count)
        {
            var value = (int)(uint)(_bits & (UInt128)((1u << count) - 1));
            _bits >>= count;
            return value;
        }
    }
}
