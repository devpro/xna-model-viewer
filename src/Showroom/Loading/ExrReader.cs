using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Microsoft.Xna.Framework;

namespace Showroom.Loading;

/// <summary>
/// Reads the colors of an OpenEXR image, which hold how bright a sky really is. Reads the images in rows only, packed with ZIP or not at all.
/// </summary>
public static class ExrReader
{
    private const int Magic = 20000630;
    private const int LargestSide = 16384;

    public static (Vector3[] Pixels, int Width, int Height) Read(byte[] data)
    {
        try
        {
            return ReadImage(data);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The EXR image is cut.", exception);
        }
    }

    private static (Vector3[] Pixels, int Width, int Height) ReadImage(byte[] data)
    {
        // refuses the tiles and the images in several parts, which the upper bits of the version tell
        if (ReadInt(0) != Magic || (ReadInt(4) & ~0xff) != 0)
        {
            throw new InvalidDataException("The file is not an EXR image in rows.");
        }

        var at = 8;
        var channels = new List<(string Name, int Type)>();
        var (packing, left, top, right, bottom) = (0, 0, 0, -1, -1);
        while (data[at] != 0)
        {
            var (name, _) = (ReadText(), ReadText());
            var size = ReadInt(at);
            var value = at += 4;
            if (name == "channels")
            {
                while (data[at] != 0)
                {
                    channels.Add((ReadText(), ReadInt(at)));
                    at += 16;
                }
            }
            else if (name == "compression")
            {
                packing = data[value];
            }
            else if (name == "dataWindow")
            {
                (left, top, right, bottom) = (ReadInt(value), ReadInt(value + 4), ReadInt(value + 8), ReadInt(value + 12));
            }

            at = checked(value + size);
        }

        at++;
        var (width, height) = (checked(right - left + 1), checked(bottom - top + 1));
        var rows = packing switch
        {
            0 or 2 => 1,
            3 => 16,
            _ => throw new InvalidDataException("The EXR image is packed in a way that is not read.")
        };
        if (width is <= 0 or > LargestSide || height is <= 0 or > LargestSide || channels.Any(channel => channel.Type is not (1 or 2)))
        {
            throw new InvalidDataException("The EXR image has a wrong size or a wrong kind of numbers.");
        }

        var rowSize = channels.Sum(channel => channel.Type == 1 ? 2 : 4) * width;
        var pixels = new Vector3[width * height];
        for (var block = 0; block < (height + rows - 1) / rows; block++)
        {
            var from = checked((int)BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(at + (block * 8))));
            var first = ReadInt(from) - top;
            var packed = data.AsSpan(from + 8, ReadInt(from + 4));
            var full = Math.Min(rows, height - first) * rowSize;
            var bytes = packed.Length < full ? Unpack(packed, full) : packed.ToArray();
            for (var (y, place) = (first, 0); place < full; y++)
            {
                // holds all the numbers of a color in a row, then the ones of the next color
                foreach (var (name, type) in channels)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var number = type == 1 ? (float)BinaryPrimitives.ReadHalfLittleEndian(bytes.AsSpan(place)) : BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(place));
                        place += type == 1 ? 2 : 4;
                        ref var pixel = ref pixels[(y * width) + x];
                        pixel = name switch
                        {
                            "R" => pixel with { X = number },
                            "G" => pixel with { Y = number },
                            "B" => pixel with { Z = number },
                            _ => pixel
                        };
                    }
                }
            }
        }

        return (pixels, width, height);

        int ReadInt(int place) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(place));

        string ReadText()
        {
            var end = Array.IndexOf(data, (byte)0, at);
            var text = Encoding.ASCII.GetString(data, at, end - at);
            at = end + 1;
            return text;
        }
    }

    private static byte[] Unpack(ReadOnlySpan<byte> packed, int size)
    {
        var mixed = new byte[size];
        using (var stream = new ZLibStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress))
        {
            stream.ReadExactly(mixed);
        }

        // adds the changes up, then takes the bytes from the two halves in turn
        for (var i = 1; i < size; i++)
        {
            mixed[i] = (byte)(mixed[i - 1] + mixed[i] - 128);
        }

        var bytes = new byte[size];
        for (var i = 0; i < size; i++)
        {
            bytes[i] = mixed[(i % 2 == 0 ? 0 : (size + 1) / 2) + (i / 2)];
        }

        return bytes;
    }
}
