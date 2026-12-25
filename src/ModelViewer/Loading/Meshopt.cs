using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace ModelViewer.Loading;

/// <summary>
/// Unpacks the data that meshoptimizer made smaller, as <c>KHR_meshopt_compression</c> and <c>EXT_meshopt_compression</c> define it.
/// Is rewritten in C# from the reference decoder of meshoptimizer: Copyright (C) 2016-2026 Arseny Kapoulkine, MIT License.
/// </summary>
public static class Meshopt
{
    private const int Group = 16;

    // are the most bytes that one packed byte can give: 256 rows of 4 bytes, whose changes are all zero
    private const int MostGrowth = 1024;

    // are the numbers of bits of the four kinds of group: in the first version, then in the second one with each of its two controls
    private static readonly int[][] s_bits = [[0, 2, 4, 8], [0, 1, 2, 4], [1, 2, 4, 8]];

    /// <summary>
    /// Gives the unpacked rows of a view of a glTF file, by the words of the file.
    /// </summary>
    public static byte[] Decode(ReadOnlySpan<byte> source, int count, int stride, string mode, string filter)
    {
        // is checked before the memory is taken, because a false count would fill it
        if (count < 0 || stride is < 1 or > 256 || (long)count * stride > ((long)source.Length + 256) * MostGrowth)
        {
            throw new InvalidDataException("packed data has a false size");
        }

        try
        {
            return DecodeMode(source, count, stride, mode, filter);
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException)
        {
            // names the reason in words, because damaged data points outside of itself
            throw new InvalidDataException("packed data is damaged", exception);
        }
    }

    private static byte[] DecodeMode(ReadOnlySpan<byte> source, int count, int stride, string mode, string filter)
    {
        switch (mode)
        {
            case "ATTRIBUTES" when stride % 4 == 0:
                var rows = DecodeRows(source, count, stride);
                Filter(rows, stride, filter);
                return rows;
            case "TRIANGLES" when stride is 2 or 4 && count % 3 == 0:
                return WriteIndices(DecodeTriangles(source, count), stride);
            case "INDICES" when stride is 2 or 4:
                return WriteIndices(DecodeSequence(source, count), stride);
            default:
                throw new NotSupportedException($"packed data has the unknown form {mode} with {stride} bytes");
        }
    }

    /// <summary>
    /// Reads rows of bytes. Each byte of a row is packed with the same byte of the next rows, as the change from one to the next.
    /// </summary>
    private static byte[] DecodeRows(ReadOnlySpan<byte> source, int count, int stride)
    {
        var version = source[0] - 0xA0;
        if (version is not (0 or 1))
        {
            throw new InvalidDataException("packed rows start with a false mark");
        }

        // is at the end: the row before the first one, then how the second version packs each group of four bytes
        var tail = source[^(version == 0 ? stride : stride + (stride / 4))..];
        var last = tail[..stride].ToArray();
        var channels = tail[stride..];
        var most = Math.Min(0x2000 / stride & ~(Group - 1), 256);
        var result = new byte[count * stride];
        var changes = new byte[most * stride];
        var place = 1;
        for (var first = 0; first < count; first += most)
        {
            var size = Math.Min(count - first, most);
            // holds whole groups of the last block too, which can be larger than what is left of it
            var width = (size + Group - 1) & ~(Group - 1);
            var controls = place;
            place += version == 0 ? 0 : stride / 4;
            Array.Clear(changes);
            for (var column = 0; column < stride; column++)
            {
                var control = version == 0 ? 0 : (source[controls + (column / 4)] >> (column % 4 * 2)) & 3;
                var target = changes.AsSpan(column * width, width);
                switch (control)
                {
                    case 2:
                        break;
                    case 3:
                        source.Slice(place, size).CopyTo(target);
                        place += size;
                        break;
                    default:
                        ReadGroups(source, ref place, target, s_bits[version == 0 ? 0 : control + 1]);
                        break;
                }
            }

            for (var row = 0; row < size; row++)
            {
                for (var column = 0; column < stride; column += 4)
                {
                    AddChange(last.AsSpan(column, 4), changes, (column * width) + row, width, version == 0 ? 0 : channels[column / 4]);
                }

                last.CopyTo(result, (first + row) * stride);
            }
        }

        return result;
    }

    private static void ReadGroups(ReadOnlySpan<byte> source, ref int place, Span<byte> target, int[] sizes)
    {
        var header = place;
        var groups = target.Length / Group;
        place += (groups + 3) / 4;
        for (var i = 0; i < groups; i++)
        {
            var bits = sizes[(source[header + (i / 4)] >> (i % 4 * 2)) & 3];
            var values = target.Slice(i * Group, Group);
            if (bits == 0)
            {
                continue;
            }

            if (bits == 8)
            {
                source.Slice(place, Group).CopyTo(values);
                place += Group;
                continue;
            }

            // uses the largest number as a mark: the value is then a whole byte, after the group
            var mark = (1 << bits) - 1;
            var packed = place;
            place += Group * bits / 8;
            for (var j = 0; j < Group; j++)
            {
                var bit = j * bits % 8;
                // starts from the low bit for single bits only
                var value = (source[packed + (j * bits / 8)] >> (bits == 1 ? bit : 8 - bits - bit)) & mark;
                values[j] = value == mark ? source[place++] : (byte)value;
            }
        }
    }

    private static void AddChange(Span<byte> last, byte[] changes, int start, int width, int channel)
    {
        switch (channel & 3)
        {
            case 0:
                for (var i = 0; i < 4; i++)
                {
                    last[i] += (byte)Unfold(changes[start + (i * width)]);
                }

                break;
            case 1:
                for (var i = 0; i < 4; i += 2)
                {
                    var change = Unfold((uint)(changes[start + (i * width)] | (changes[start + ((i + 1) * width)] << 8)));
                    BinaryPrimitives.WriteUInt16LittleEndian(last[i..], (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(last[i..]) + change));
                }

                break;
            case 2:
                var bits = (uint)(changes[start] | (changes[start + width] << 8) | (changes[start + (2 * width)] << 16) | (changes[start + (3 * width)] << 24));
                BinaryPrimitives.WriteUInt32LittleEndian(last, BinaryPrimitives.ReadUInt32LittleEndian(last) ^ BitOperations.RotateRight(bits, channel >> 4));
                break;
            default:
                throw new InvalidDataException("packed rows have an unknown kind of change");
        }
    }

    /// <summary>
    /// Reads triangles. Most of them share a side with a recent one, so that the file only names the third corner.
    /// </summary>
    private static uint[] DecodeTriangles(ReadOnlySpan<byte> source, int count)
    {
        if (source[0] != 0xE1)
        {
            throw new InvalidDataException("packed triangles start with a false mark");
        }

        var result = new uint[count];
        var data = 1 + (count / 3);
        var common = source[^16..];
        Span<uint> sides = stackalloc uint[32];
        Span<uint> corners = stackalloc uint[16];
        var (sidePlace, cornerPlace) = (0, 0);
        var (next, last) = (0u, 0u);
        for (var i = 0; i < count; i += 3)
        {
            var code = source[1 + (i / 3)];
            var (high, low) = (code >> 4, code & 15);
            uint a, b, c;
            if (high < 15)
            {
                a = sides[(sidePlace - 1 - (high * 2)) & 31];
                b = sides[(sidePlace - 2 - (high * 2)) & 31];
                c = low switch
                {
                    0 => next++,
                    13 => --last,
                    14 => ++last,
                    15 => ReadFar(source),
                    _ => corners[(cornerPlace - 1 - low) & 15]
                };
                if (low is 0 or > 12)
                {
                    AddCorner(corners, c);
                }

                AddSide(sides, b, c);
                AddSide(sides, c, a);
            }
            else
            {
                var pair = low < 14 ? common[low] : source[data++];
                // starts again from zero, for a file that puts several shapes together
                if (low >= 14 && pair == 0)
                {
                    next = 0;
                }

                var (second, third) = (pair >> 4, pair & 15);
                // has the value 15 as a corner of the list in the short form only
                var hasFar = low >= 14;
                a = low == 15 ? ReadFar(source) : next++;
                b = second == 0 ? next++ : hasFar && second == 15 ? ReadFar(source) : corners[(cornerPlace - second) & 15];
                c = third == 0 ? next++ : hasFar && third == 15 ? ReadFar(source) : corners[(cornerPlace - third) & 15];
                AddCorner(corners, a);
                if (second == 0 || (hasFar && second == 15))
                {
                    AddCorner(corners, b);
                }

                if (third == 0 || (hasFar && third == 15))
                {
                    AddCorner(corners, c);
                }

                AddSide(sides, a, b);
                AddSide(sides, b, c);
                AddSide(sides, c, a);
            }

            (result[i], result[i + 1], result[i + 2]) = (a, b, c);
        }

        return result;

        uint ReadFar(ReadOnlySpan<byte> bytes)
        {
            return last += Unfold(ReadNumber(bytes, ref data));
        }

        void AddCorner(Span<uint> list, uint corner)
        {
            list[cornerPlace] = corner;
            cornerPlace = (cornerPlace + 1) & 15;
        }

        void AddSide(Span<uint> list, uint from, uint to)
        {
            list[sidePlace] = from;
            list[sidePlace + 1] = to;
            sidePlace = (sidePlace + 2) & 31;
        }
    }

    /// <summary>
    /// Reads indices that are not triangles. Each one is the change from one of the two last ones.
    /// </summary>
    private static uint[] DecodeSequence(ReadOnlySpan<byte> source, int count)
    {
        if (source[0] != 0xD1)
        {
            throw new InvalidDataException("packed indices start with a false mark");
        }

        var result = new uint[count];
        Span<uint> last = stackalloc uint[2];
        var place = 1;
        for (var i = 0; i < count; i++)
        {
            var value = ReadNumber(source, ref place);
            result[i] = last[(int)(value & 1)] += Unfold(value >> 1);
        }

        return result;
    }

    private static uint ReadNumber(ReadOnlySpan<byte> source, ref int place)
    {
        var result = 0u;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var part = source[place++];
            result |= (uint)(part & 127) << shift;
            if (part < 128)
            {
                break;
            }
        }

        return result;
    }

    // brings back the sign, which is in the low bit
    private static uint Unfold(uint value)
    {
        return (value >> 1) ^ (0 - (value & 1));
    }

    private static byte[] WriteIndices(uint[] indices, int size)
    {
        var result = new byte[indices.Length * size];
        for (var i = 0; i < indices.Length; i++)
        {
            if (size == 2)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(i * 2), (ushort)indices[i]);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(i * 4), indices[i]);
            }
        }

        return result;
    }

    private static void Filter(Span<byte> rows, int stride, string filter)
    {
        switch (filter)
        {
            case "NONE":
                break;
            case "OCTAHEDRAL" when stride == 4:
                FilterDirections(MemoryMarshal.Cast<byte, sbyte>(rows));
                break;
            case "OCTAHEDRAL" when stride == 8:
                FilterDirections(MemoryMarshal.Cast<byte, short>(rows));
                break;
            case "QUATERNION" when stride == 8:
                FilterRotations(MemoryMarshal.Cast<byte, short>(rows));
                break;
            case "EXPONENTIAL":
                foreach (ref var value in MemoryMarshal.Cast<byte, int>(rows))
                {
                    // has the exponent in the high byte, and a whole number in the rest
                    value = BitConverter.SingleToInt32Bits(MathF.ScaleB(value << 8 >> 8, value >> 24));
                }

                break;
            case "COLOR" when stride == 4:
                FilterColors(rows, MemoryMarshal.Cast<byte, sbyte>(rows));
                break;
            case "COLOR" when stride == 8:
                FilterColors(MemoryMarshal.Cast<byte, ushort>(rows), MemoryMarshal.Cast<byte, short>(rows));
                break;
            default:
                throw new NotSupportedException($"packed rows have the unknown filter {filter} with {stride} bytes");
        }
    }

    /// <summary>
    /// Folds a flat square back on the sphere. The third number of each row tells which value is one.
    /// </summary>
    private static void FilterDirections<T>(Span<T> rows)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var most = float.CreateChecked(T.MaxValue);
        for (var i = 0; i < rows.Length; i += 4)
        {
            var one = float.CreateChecked(rows[i + 2]);
            var (x, y) = (float.CreateChecked(rows[i]) / one, float.CreateChecked(rows[i + 1]) / one);
            var z = 1 - MathF.Abs(x) - MathF.Abs(y);
            var fold = MathF.Max(-z, 0);
            x -= x >= 0 ? fold : -fold;
            y -= y >= 0 ? fold : -fold;
            var scale = most / MathF.Sqrt((x * x) + (y * y) + (z * z));
            rows[i] = Round<T>(x * scale);
            rows[i + 1] = Round<T>(y * scale);
            rows[i + 2] = Round<T>(z * scale);
        }
    }

    /// <summary>
    /// Finds the largest number of each rotation, which the file leaves out because the three others give it.
    /// </summary>
    private static void FilterRotations(Span<short> rows)
    {
        for (var i = 0; i < rows.Length; i += 4)
        {
            var most = rows[i + 3] & 3;
            var scale = MathF.Sqrt(0.5f) / (rows[i + 3] | 3);
            var (x, y, z) = (rows[i] * scale, rows[i + 1] * scale, rows[i + 2] * scale);
            var w = MathF.Sqrt(MathF.Max(0, 1 - (x * x) - (y * y) - (z * z)));
            rows[i + ((most + 1) & 3)] = Round<short>(x * short.MaxValue);
            rows[i + ((most + 2) & 3)] = Round<short>(y * short.MaxValue);
            rows[i + ((most + 3) & 3)] = Round<short>(z * short.MaxValue);
            rows[i + most] = Round<short>(w * short.MaxValue);
        }
    }

    /// <summary>
    /// Brings back red, green and blue from a brightness and two differences. The highest bit of the alpha tells the scale.
    /// </summary>
    private static void FilterColors<T, TSigned>(Span<T> rows, Span<TSigned> differences)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        where TSigned : struct, IBinaryInteger<TSigned>
    {
        var most = float.CreateChecked(T.MaxValue);
        for (var i = 0; i < rows.Length; i += 4)
        {
            var light = int.CreateChecked(rows[i]);
            var (orange, green) = (int.CreateChecked(differences[i + 1]), int.CreateChecked(differences[i + 2]));
            var packed = int.CreateChecked(rows[i + 3]);
            var full = (2 << BitOperations.Log2((uint)packed)) - 1;
            var alpha = packed & (full >> 1);
            var scale = most / full;
            rows[i] = Round<T>((light + orange - green) * scale);
            rows[i + 1] = Round<T>((light + green) * scale);
            rows[i + 2] = Round<T>((light - orange - green) * scale);
            rows[i + 3] = Round<T>(((alpha << 1) | (alpha & 1)) * scale);
        }
    }

    private static T Round<T>(float value)
        where T : struct, IBinaryInteger<T>
    {
        return T.CreateSaturating(MathF.Round(value, MidpointRounding.AwayFromZero));
    }
}
