using System.Buffers.Binary;

namespace ModelViewer.Drawing;

/// <summary>
/// Reads the blocks of ETC1S, the form of Basis Universal that is the smallest.
/// The whole image shares a list of colors and a list of patterns: each block of 4 x 4 pixels only names one of each.
/// Is rewritten in C# from the transcoder of Basis Universal: Copyright (C) 2019-2026 Binomial LLC, Apache License 2.0.
/// </summary>
internal sealed class Etc1sReader
{
    private const int HeaderSize = 20;
    private const int ImageSize = 20;
    private const int RepeatAbove = 256;
    private const int LongRun = 63;
    private const int ShortestRun = 3;

    // are the four brightness steps of a color, for each of the eight contrasts
    private static readonly short[] s_steps =
    [
        -8, -2, 2, 8, -17, -5, 5, 17, -29, -9, 9, 29, -42, -13, 13, 42, -60, -18, 18, 60, -80, -24, 24, 80, -106, -33, 33, 106, -183, -47, 47, 183,
    ];

    private readonly byte[] _image;
    private readonly (byte Red, byte Green, byte Blue, byte Contrast)[] _colors;
    private readonly uint[] _patterns;
    private readonly HuffmanTable _sources;
    private readonly HuffmanTable _colorSteps;
    private readonly HuffmanTable _patternNumbers;
    private readonly HuffmanTable _runs;
    private readonly int _recentCount;

    public Etc1sReader(ReadOnlySpan<byte> shared, uint imageCount)
    {
        var (colorCount, patternCount) = (BinaryPrimitives.ReadUInt16LittleEndian(shared), BinaryPrimitives.ReadUInt16LittleEndian(shared[2..]));
        var colorSize = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(shared[4..]));
        var patternSize = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(shared[8..]));
        var tableSize = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(shared[12..]));
        _image = shared.Slice(HeaderSize, ImageSize).ToArray();
        var data = shared[checked((int)(HeaderSize + (ImageSize * imageCount)))..];
        _colors = ReadColors(new BitReader(data[..colorSize]), colorCount);
        _patterns = ReadPatterns(new BitReader(data.Slice(colorSize, patternSize)), patternCount);
        var tables = new BitReader(data.Slice(colorSize + patternSize, tableSize));
        _sources = HuffmanTable.Read(ref tables);
        _colorSteps = HuffmanTable.Read(ref tables);
        _patternNumbers = HuffmanTable.Read(ref tables);
        _runs = HuffmanTable.Read(ref tables);
        _recentCount = tables.Take(13);
        if (_recentCount == 0)
        {
            throw new InvalidDataException("the image has damaged tables");
        }
    }

    /// <summary>
    /// Copies a block to its place in the image, without the part that is over the edge.
    /// </summary>
    public static void Write(ReadOnlySpan<byte> block, byte[] pixels, int column, int row, int width)
    {
        var height = pixels.Length / 4 / width;
        var size = Math.Min(4, width - (column * 4)) * 4;
        for (var y = 0; y < 4 && (row * 4) + y < height; y++)
        {
            block.Slice(y * 16, size).CopyTo(pixels.AsSpan(((((row * 4) + y) * width) + (column * 4)) * 4));
        }
    }

    /// <summary>
    /// Reads the pixels of the largest copy.
    /// </summary>
    /// <param name="level">The data of this copy.</param>
    /// <param name="pixels">The image to fill.</param>
    /// <param name="columns">The number of blocks in a row.</param>
    /// <param name="rows">The number of rows of blocks.</param>
    /// <param name="width">The number of pixels in a row.</param>
    /// <param name="secondChannel">The channel that the second part of the data fills, or nothing when the data has one part.</param>
    public void Read(ReadOnlySpan<byte> level, byte[] pixels, int columns, int rows, int width, int? secondChannel)
    {
        ReadPart(GetPart(level, 4), pixels, columns, rows, width, null);
        if (secondChannel is not null)
        {
            ReadPart(GetPart(level, 12), pixels, columns, rows, width, secondChannel);
        }
    }

    private ReadOnlySpan<byte> GetPart(ReadOnlySpan<byte> level, int offset)
    {
        var start = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(_image.AsSpan(offset)));
        return level.Slice(start, checked((int)BinaryPrimitives.ReadUInt32LittleEndian(_image.AsSpan(offset + 4))));
    }

    /// <summary>
    /// Reads a color for each block. A block most often takes the one of a block beside it, which the file tells for four blocks at once.
    /// </summary>
    private void ReadPart(ReadOnlySpan<byte> data, byte[] pixels, int columns, int rows, int width, int? channel)
    {
        var bits = new BitReader(data);
        var above = new int[columns];
        var current = new int[columns];
        var nextSources = new int[(columns + 1) / 2];
        var (sources, lastSources, repeats) = (0, 0, 0);
        var color = 0;
        var patterns = new PatternList(this);
        Span<byte> block = stackalloc byte[64];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                if (column % 2 == 0)
                {
                    if (row % 2 == 0)
                    {
                        ReadSources(ref bits);
                        nextSources[column / 2] = lastSources >> 4;
                        sources = lastSources;
                    }
                    else
                    {
                        sources = nextSources[column / 2];
                    }
                }

                color = (sources & 3) switch
                {
                    0 when column > 0 => color,
                    1 when row > 0 => above[column],
                    2 when row > 0 && column > 0 => above[column - 1],
                    3 => (color + _colorSteps.Decode(ref bits)) % _colors.Length,
                    _ => throw new InvalidDataException("the image names a block outside of it")
                };
                sources >>= 2;
                current[column] = color;
                Fill(block, _colors[color], _patterns[patterns.Next(ref bits)]);
                if (channel is { } target)
                {
                    WriteChannel(block, pixels, column, row, width, target);
                }
                else
                {
                    Write(block, pixels, column, row, width);
                }
            }

            (above, current) = (current, above);
        }

        void ReadSources(ref BitReader reader)
        {
            if (repeats > 0)
            {
                repeats--;
                return;
            }

            var value = _sources.Decode(ref reader);
            if (value == RepeatAbove)
            {
                repeats = reader.TakeLong(4) + ShortestRun - 1;
            }
            else
            {
                lastSources = value;
            }
        }
    }

    /// <summary>
    /// Puts the green of a block in one channel of the image.
    /// </summary>
    private static void WriteChannel(ReadOnlySpan<byte> block, byte[] pixels, int column, int row, int width, int channel)
    {
        var height = pixels.Length / 4 / width;
        for (var i = 0; i < 16; i++)
        {
            var (x, y) = ((column * 4) + (i % 4), (row * 4) + (i / 4));
            if (x < width && y < height)
            {
                pixels[(((y * width) + x) * 4) + channel] = block[(i * 4) + 1];
            }
        }
    }

    private static void Fill(Span<byte> block, (byte Red, byte Green, byte Blue, byte Contrast) color, uint pattern)
    {
        for (var i = 0; i < 16; i++)
        {
            var step = s_steps[(color.Contrast * 4) + (int)((pattern >> (i * 2)) & 3)];
            block[i * 4] = (byte)Math.Clamp(color.Red + step, 0, 255);
            block[(i * 4) + 1] = (byte)Math.Clamp(color.Green + step, 0, 255);
            block[(i * 4) + 2] = (byte)Math.Clamp(color.Blue + step, 0, 255);
            block[(i * 4) + 3] = 255;
        }
    }

    private static (byte Red, byte Green, byte Blue, byte Contrast)[] ReadColors(BitReader bits, int count)
    {
        // has a table for each range of the last value: dark, middle and light
        var tables = new[] { HuffmanTable.Read(ref bits), HuffmanTable.Read(ref bits), HuffmanTable.Read(ref bits) };
        var contrasts = HuffmanTable.Read(ref bits);
        var isGray = bits.Take(1) == 1;
        var result = new (byte Red, byte Green, byte Blue, byte Contrast)[count];
        Span<int> last = [16, 16, 16];
        var contrast = 0;
        for (var i = 0; i < count; i++)
        {
            contrast = (contrast + contrasts.Decode(ref bits)) & 7;
            for (var c = 0; c < (isGray ? 1 : 3); c++)
            {
                var table = last[c] switch
                {
                    <= 9 => 0,
                    <= 21 => 1,
                    _ => 2
                };
                last[c] = (last[c] + tables[table].Decode(ref bits)) & 31;
            }

            result[i] = (Widen(last[0]), Widen(last[isGray ? 0 : 1]), Widen(last[isGray ? 0 : 2]), (byte)contrast);
        }

        return result;

        static byte Widen(int value) => (byte)((value << 3) | (value >> 2));
    }

    private static uint[] ReadPatterns(BitReader bits, int count)
    {
        if (bits.Take(2) != 0)
        {
            throw new NotSupportedException("the image uses the patterns of an old version, which are not read");
        }

        var isPlain = bits.Take(1) == 1;
        var table = isPlain ? null : HuffmanTable.Read(ref bits);
        var result = new uint[count];
        for (var i = 0; i < count; i++)
        {
            for (var row = 0; row < 4; row++)
            {
                // is the change from the last pattern, except in the first one
                var value = table is null || i == 0 ? bits.Take(8) : table.Decode(ref bits) ^ (int)((result[i - 1] >> (row * 8)) & 255);
                result[i] |= (uint)value << (row * 8);
            }
        }

        return result;
    }

    /// <summary>
    /// Follows the patterns of the blocks. A recent pattern has a shorter name: its place in a list that puts the most used ones first.
    /// </summary>
    private sealed class PatternList(Etc1sReader owner)
    {
        private readonly int[] _recent = new int[owner._recentCount];
        private int _place = owner._recentCount / 2;
        private int _run;

        public int Next(ref BitReader bits)
        {
            var count = owner._patterns.Length;
            if (_run > 0)
            {
                _run--;
                return _recent[0];
            }

            var value = owner._patternNumbers.Decode(ref bits);
            if (value < count)
            {
                _recent[_place++] = value;
                if (_place == _recent.Length)
                {
                    _place = _recent.Length / 2;
                }

                return value;
            }

            var index = value - count;
            if (index == _recent.Length)
            {
                var run = owner._runs.Decode(ref bits);
                _run = (run == LongRun ? bits.TakeLong(7) : run) + ShortestRun - 1;
                return _recent[0];
            }

            var result = _recent[index];
            (_recent[index / 2], _recent[index]) = (result, _recent[index / 2]);
            return result;
        }
    }

    /// <summary>
    /// Reads numbers of a few bits, from the lowest bit of each byte. It gives zeros after the end, as the format allows.
    /// </summary>
    private ref struct BitReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private long _place;

        public int Take(int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++, _place++)
            {
                var index = _place >> 3;
                value |= (index < _data.Length ? (_data[(int)index] >> (int)(_place & 7)) & 1 : 0) << i;
            }

            return value;
        }

        /// <summary>
        /// Reads a number in pieces. The highest bit of a piece tells that another one follows.
        /// </summary>
        public int TakeLong(int size)
        {
            var value = 0;
            for (var shift = 0; shift < 28; shift += size)
            {
                var piece = Take(size + 1);
                value |= (piece & ((1 << size) - 1)) << shift;
                if (piece >> size == 0)
                {
                    break;
                }
            }

            return value;
        }
    }

    /// <summary>
    /// Reads numbers whose size in bits depends on how often they are used.
    /// </summary>
    private sealed class HuffmanTable
    {
        private const int LongestCode = 16;

        // is the order in which the file gives the sizes of the sizes
        private static readonly byte[] s_order = [17, 18, 19, 20, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15, 16];

        private readonly int[] _counts = new int[LongestCode + 1];
        private readonly int[] _values;

        private HuffmanTable(byte[] sizes)
        {
            foreach (var size in sizes)
            {
                _counts[size]++;
            }

            _counts[0] = 0;
            // sorts by size, then by value, because the codes follow this order
            _values = [.. Enumerable.Range(0, sizes.Length).Where(i => sizes[i] > 0).OrderBy(i => sizes[i])];
        }

        public static HuffmanTable Read(ref BitReader bits)
        {
            var sizes = new byte[bits.Take(14)];
            if (sizes.Length == 0)
            {
                return new HuffmanTable(sizes);
            }

            var sizesOfSizes = new byte[s_order.Length];
            var given = bits.Take(5);
            for (var i = 0; i < given; i++)
            {
                sizesOfSizes[s_order[i]] = (byte)bits.Take(3);
            }

            var table = new HuffmanTable(sizesOfSizes);
            for (var i = 0; i < sizes.Length;)
            {
                var code = table.Decode(ref bits);
                if (code <= LongestCode)
                {
                    sizes[i++] = (byte)code;
                    continue;
                }

                var count = code switch
                {
                    17 => bits.Take(3) + 3,
                    18 => bits.Take(7) + 11,
                    19 => bits.Take(2) + 3,
                    _ => bits.Take(7) + 7
                };
                // repeats the last size, or leaves zeros
                sizes.AsSpan(i, count).Fill(code >= 19 ? sizes[i - 1] : (byte)0);
                i += count;
            }

            return new HuffmanTable(sizes);
        }

        public int Decode(ref BitReader bits)
        {
            var (code, first, index) = (0, 0, 0);
            for (var size = 1; size <= LongestCode; size++)
            {
                code |= bits.Take(1);
                var count = _counts[size];
                if (code - first < count)
                {
                    return _values[index + code - first];
                }

                index += count;
                first = (first + count) << 1;
                code <<= 1;
            }

            throw new InvalidDataException("the image has a damaged code");
        }
    }
}
